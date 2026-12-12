// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using HostSeams = NetworkInspector.BaseApp.Hosting.HostSeams;
using IBrowserLauncher = NetworkInspector.BaseApp.Hosting.IBrowserLauncher;
using IDesktopShell = NetworkInspector.BaseApp.Hosting.IDesktopShell;
using LicenseInventory = NetworkInspector.Licensing.LicenseInventory;
using SampleApplication = Sample.Application.SampleApplication;

namespace NetworkInspector.BaseApp.UiTest.Infrastructure;

/// <summary>The sample hosted in the UI test process: a real web host on a loopback port of its own (kept for
/// restarts), the
/// sample's static web assets, a fresh settings folder, and a browser launcher that records instead of opening.
/// Disposing ends the
/// run and deletes the folder.</summary>
/// <remarks>
/// <para>Why in process: a journey then costs a browser context instead of a process with its own runtime, JIT, and
/// memory (the
/// test-isolation decision D3). Only tests whose subject is the process boundary start the executable
/// (<see cref="RunningSample"/>).</para>
/// <para>Members mirror the ones the journeys use on <see cref="RunningSample"/>, so a journey changes only its start
/// line. Output
/// lines are parsed as <see cref="RunningSample"/> parses the child's output. Not thread-safe as a whole; one per test.
/// The collected
/// output and the token are guarded by one lock because the host writes from its own threads.</para>
/// <para>Sync: RunningSample._OnOutput (the token and address line prefixes); the UI test project file
/// (<c>_CopySampleAssetManifests</c>, <see cref="ApplicationName"/>).</para>
/// </remarks>
internal sealed class UiSample : ISampleRun
{
    #region State

    /// <summary>The sample's assembly name: its static web assets manifests carry it.</summary>
    internal const string ApplicationName = "sample";

    /// <summary>The token line.</summary>
    private const string _TokenLine = "Access token: ";

    /// <summary>The rotated token line.</summary>
    private const string _RotatedLine = "Access token rotated: ";

    /// <summary>The longest wait for the start of a run.</summary>
    private static readonly TimeSpan _RunWait = TimeSpan.FromSeconds(30);

    /// <summary>The longest wait for the end of a run: the host's stop waits up to <c>agent.requestTime</c> (30 s by
    /// default) for a
    /// request still in flight, for example of a page the journey just closed, and the core shuts down after
    /// it.</summary>
    private static readonly TimeSpan _EndWait = TimeSpan.FromSeconds(60);

    /// <summary>Guards the collected text, the token, and the token waiter.</summary>
    private readonly Lock _Lock = new();

    /// <summary>Standard output so far.</summary>
    private readonly StringBuilder _Output = new();

    /// <summary>Standard error so far.</summary>
    private readonly StringBuilder _Error = new();

    /// <summary>Completes with the address line.</summary>
    private readonly TaskCompletionSource<Uri> _Address = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Ends the run when nothing else does.</summary>
    private readonly CancellationTokenSource _Stop = new();

    /// <summary>The arguments of the start, including the port.</summary>
    private readonly string[] _Arguments;

    /// <summary>The extra configuration of the start, or null.</summary>
    private readonly Action<BaseApplicationBuilder>? _Configure;

    /// <summary>Records what the run asks the browser to open.</summary>
    private readonly RecordingBrowser _Browser = new();

    /// <summary>Completes with the next token line.</summary>
    private TaskCompletionSource<string> _NextToken = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The last token.</summary>
    private string? _Token;

    /// <summary>Whether this sample deletes its folder.</summary>
    private bool _OwnsFolder;

    /// <summary>The run; its result is the exit code.</summary>
    private Task<int> _Run = Task.FromResult(0);

    /// <summary>Creates the wrapper of one run (not started yet).</summary>
    /// <param name="folder">The settings folder.</param>
    /// <param name="arguments">The arguments, including <c>--port</c>.</param>
    /// <param name="configure">The extra configuration, or null.</param>
    /// <param name="ownsFolder">Whether disposing deletes the folder.</param>
    private UiSample(string folder, string[] arguments, Action<BaseApplicationBuilder>? configure, bool ownsFolder)
    {
        SettingsPath = folder;
        _Arguments = arguments;
        _Configure = configure;
        _OwnsFolder = ownsFolder;
        Http = new HttpClient(new TokenHandler(this));
    }

    /// <summary>The printed address; with the token on it is the start link.</summary>
    public Uri Address { get; private set; } = null!;

    /// <summary><c>http://127.0.0.1:{port}/</c> whatever the printed address is.</summary>
    public Uri Root { get; private set; } = null!;

    /// <summary>The settings folder.</summary>
    public string SettingsPath { get; }

    /// <summary>A client with base address <see cref="Root"/> that sends the bearer token once it is known.</summary>
    public HttpClient Http { get; private set; }

    /// <summary>The run; its result is the exit code.</summary>
    public Task<int> Run => _Run;

    /// <summary>The address the run asked the default browser to open, or null.</summary>
    public Uri? BrowserAddress => _Browser.Opened;

    /// <summary>The token of the last token line, or null.</summary>
    public string? Token
    {
        get
        {
            lock (_Lock)
            {
                return _Token;
            }
        }
    }

    /// <summary>Standard output so far.</summary>
    public string StandardOutput
    {
        get
        {
            lock (_Lock)
            {
                return _Output.ToString();
            }
        }
    }

    /// <summary>Standard error so far.</summary>
    public string StandardError
    {
        get
        {
            lock (_Lock)
            {
                return _Error.ToString();
            }
        }
    }

    #endregion

    #region Start

    /// <summary>Copies the named test plugin folders of the build into fresh folders
    /// (<see cref="RunningSample.CopyTestPlugins"/>).</summary>
    /// <param name="names">The folder names.</param>
    /// <returns>The copies and the <c>--set</c> text.</returns>
    internal static TestPluginCopy CopyTestPlugins(params string[] names) => RunningSample.CopyTestPlugins(names);

    /// <summary>Throws with the whole answer unless it is <c>ok</c>
    /// (<see cref="RunningSample.ThrowUnlessOk"/>).</summary>
    /// <param name="answer">The answer.</param>
    internal static void ThrowUnlessOk(JsonDocument answer) => RunningSample.ThrowUnlessOk(answer);

    /// <summary>The process that hosts the run: the test process (attach records are named after it).</summary>
    public int ProcessId { get; } = Environment.ProcessId;

    /// <summary>Starts the sample with <paramref name="arguments"/> on a new folder; returns once the address line was
    /// written.</summary>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The running sample.</returns>
    public static Task<UiSample> StartAsync(params string[] arguments) => StartAsync(null, arguments);

    /// <summary>Starts the sample with extra configuration after <see cref="SampleApplication.Configure"/> (a later
    /// registration
    /// replaces the sample's own).</summary>
    /// <param name="configure">The extra configuration, or null.</param>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The running sample.</returns>
    public static Task<UiSample> StartAsync(Action<BaseApplicationBuilder>? configure, params string[] arguments) =>
        _StartAsync(TestRunTemp.CreateFolder("ni-uisample-").FullName, _WithPort(arguments), configure, ownsFolder: true);

    /// <summary>Starts the sample as a normal run does it: without the list probes that every other in-process start
    /// turns on.</summary>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The running sample; a restart keeps the probes off.</returns>
    public static Task<UiSample> StartWithoutListProbesAsync(params string[] arguments) =>
        StartAsync(static builder => builder.Web.ListProbes = false, arguments);

    /// <summary>Starts the sample on a folder the caller owns (never deleted here).</summary>
    /// <param name="folder">The settings folder.</param>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The running sample.</returns>
    public static Task<UiSample> StartInAsync(string folder, params string[] arguments) =>
        _StartAsync(folder, _WithPort(arguments), null, ownsFolder: false);

    /// <summary>Starts the sample on a caller-owned folder with extra builder configuration.</summary>
    /// <param name="folder">The settings folder.</param>
    /// <param name="configure">The extra configuration, or null.</param>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The running sample.</returns>
    public static Task<UiSample> StartInAsync(string folder, Action<BaseApplicationBuilder>? configure,
        params string[] arguments) =>
        _StartAsync(folder, _WithPort(arguments), configure, ownsFolder: false);

    /// <summary>Starts the sample with <c>--desktop</c> and <paramref name="shell"/> as its desktop shell; returns once
    /// the run handed
    /// the shell its start address.</summary>
    /// <param name="shell">The recording shell.</param>
    /// <param name="arguments">More arguments.</param>
    /// <returns>The running sample.</returns>
    public static async Task<UiSample> StartDesktopAsync(RecordingDesktopShell shell, params string[] arguments)
    {
        ArgumentNullException.ThrowIfNull(shell);
        UiSample sample = await StartAsync(builder => builder.Services.AddSingleton<IDesktopShell>(shell), ["--desktop",
            .. arguments]);
        _ = await shell.Started.WaitAsync(_RunWait);
        return sample;
    }

    /// <summary>The arguments with a free port of their own unless they name one (a page of an ended run would
    /// otherwise reconnect to
    /// the next run on a shared port and reload, which aborts the next navigation of another test).</summary>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The arguments with <c>--port</c>.</returns>
    private static string[] _WithPort(string[] arguments)
    {
        if (arguments.Contains("--port") || arguments.Any(static argument => argument.StartsWith("app.port=", StringComparison
            .Ordinal)))
        {
            return arguments;
        }

        System.Net.Sockets.TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return [.. arguments, "--port", port.ToString(CultureInfo.InvariantCulture)];
    }

    /// <summary>Builds the sample as its <c>Program</c> does and runs it on a dedicated thread.</summary>
    /// <param name="folder">The settings folder.</param>
    /// <param name="arguments">The arguments, including the port.</param>
    /// <param name="configure">The extra configuration, or null.</param>
    /// <param name="ownsFolder">Whether disposing deletes the folder.</param>
    /// <returns>The running sample.</returns>
    /// <exception cref="InvalidOperationException">The run ended or did not write its address within 30 s.</exception>
    private static async Task<UiSample> _StartAsync(string folder, string[] arguments,
        Action<BaseApplicationBuilder>? configure, bool ownsFolder)
    {
        UiSample sample = new(folder, arguments, configure, ownsFolder);
        BaseApplicationBuilder builder = BaseApplication.CreateBuilder([.. arguments, "--settings-path", folder], SampleApplication
            .CreateIdentity());
        SampleApplication.Configure(builder);

        // The test process has no inventory of its own: the sample's embedded one, as in the sample's process.
        builder.Core.ApplicationInventory = static () => typeof(SampleApplication).Assembly.GetManifestResourceStream(
            LicenseInventory.ResourceName);

        // The list probes (data-pending, ni-list-ack) carry the load-robust waits of the journeys; they are off in a
        // normal run, so
        // every in-process run turns them on before the extra configuration (StartWithoutListProbesAsync turns them off
        // again).
        builder.Web.ListProbes = true;
        configure?.Invoke(builder);
        BaseApp app = builder.Build();
        HostSeams seams = new(new LineWriter(sample._OnOutput), new LineWriter(sample._OnError), TextReader.Null, sample
            ._Browser,
            TimeProvider.System, OwnsProcess: false, PortOverride: null, IPAddress.Loopback, Started: null,
                ApplicationName: ApplicationName);

        // A dedicated thread: with --desktop the run blocks its calling thread until it ends, as the desktop loop does
        // in a process.
        sample._Run = Task.Factory.StartNew(() => app.RunAsync(seams, sample._Stop.Token), CancellationToken.None,
            TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap();
        Task first = await Task.WhenAny(sample._Address.Task, sample._Run, Task.Delay(_RunWait));
        if (first != sample._Address.Task)
        {
            string text = Invariant($"The sample did not write its address. Output: {sample.StandardOutput} Error: {sample.StandardError}");
            await sample.DisposeAsync();
            throw new InvalidOperationException(text);
        }

        sample.Address = await sample._Address.Task;
        sample.Root = new Uri(sample.Address.GetLeftPart(UriPartial.Authority) + "/");
        sample.Http.BaseAddress = sample.Root;
        return sample;
    }

    /// <summary>Collects one output line; the token and the address lines complete their waits.</summary>
    /// <param name="line">The line.</param>
    private void _OnOutput(string line)
    {
        TaskCompletionSource<string>? token = null;
        string? value = null;
        lock (_Lock)
        {
            _ = _Output.AppendLine(line);
            if (line.StartsWith(_TokenLine, StringComparison.Ordinal) || line.StartsWith(_RotatedLine, StringComparison
                .Ordinal))
            {
                value = line[(line.IndexOf(':', StringComparison.Ordinal) + 2)..];
                _Token = value;
                token = _NextToken;
                _NextToken = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            }
        }

        _ = token?.TrySetResult(value!);
        if (line.StartsWith("http://", StringComparison.Ordinal))
        {
            _ = _Address.TrySetResult(new Uri(line));
        }
    }

    /// <summary>Collects one error line.</summary>
    /// <param name="line">The line.</param>
    private void _OnError(string line)
    {
        lock (_Lock)
        {
            _ = _Error.AppendLine(line);
        }
    }

    #endregion

    #region Calls

    /// <summary>Closes the open connections of <see cref="Http"/> (a fresh client takes its place), so the application
    /// lists no agent
    /// connection of the harness. Call it while no request of this helper runs.</summary>
    public void CloseConnections()
    {
        HttpClient old = Http;
        Http = new HttpClient(new TokenHandler(this)) { BaseAddress = old.BaseAddress };
        old.Dispose();
    }

    /// <summary>Completes with the token of the next token line; bounded wait, 10 s.</summary>
    /// <returns>The token.</returns>
    /// <exception cref="InvalidOperationException">No token line came.</exception>
    public async Task<string> NextTokenAsync()
    {
        Task<string> next;
        lock (_Lock)
        {
            next = _NextToken.Task;
        }

        try
        {
            return await next.WaitAsync(TimeSpan.FromSeconds(10));
        }
        catch (TimeoutException exception)
        {
            throw new InvalidOperationException(Invariant($"No token line. Output: {StandardOutput}"), exception);
        }
    }

    /// <summary>A bounded wait for the run to end.</summary>
    /// <param name="timeout">The bound.</param>
    /// <returns>The exit code of the run.</returns>
    /// <exception cref="TimeoutException">The run still runs; the message carries its standard error.</exception>
    public async Task<int> WaitForExitAsync(TimeSpan timeout)
    {
        try
        {
            return await _Run.WaitAsync(timeout);
        }
        catch (TimeoutException exception)
        {
            throw new TimeoutException(Invariant($"The sample did not end within {timeout}. Error: {StandardError}"), exception);
        }
    }

    /// <summary>Runs one command-line call of the sample executable to the end against this run's settings folder (a
    /// verb process
    /// attaches to this in-process run like to a process).</summary>
    /// <param name="standardInput">Piped to standard input, or null (closed).</param>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The result.</returns>
    public Task<ProcessResult> RunVerbAsync(string? standardInput, params string[] arguments) =>
        RunningSample.RunToEndAsync(SettingsPath, standardInput, [], arguments);

    /// <summary>Ends this run with <c>app.exit?confirm=true</c> and starts a new one on the same folder, arguments
    /// (port included), and
    /// configuration.</summary>
    /// <returns>The new sample, which owns the folder when this one did.</returns>
    public async Task<UiSample> RestartAsync()
    {
        using (await PostCommandAsync("app.exit", "{}", "confirm=true"))
        {
            _ = await _Run.WaitAsync(_EndWait);
        }

        bool owns = _OwnsFolder;
        _OwnsFolder = false;
        return await _StartAsync(SettingsPath, _Arguments, _Configure, owns);
    }

    /// <summary>Reads the hash with <c>license.read</c> and runs <c>license.accept</c>.</summary>
    /// <returns>A task.</returns>
    /// <exception cref="InvalidOperationException">The acceptance was refused.</exception>
    public async Task AcceptLicensesAsync()
    {
        using JsonDocument read = await PostCommandAsync("license.read", "{}");
        string hash = read.RootElement.GetProperty("result").GetProperty("hash")
            .GetString()!; // license.read always answers a hash
        using JsonDocument accepted = await PostCommandAsync("license.accept", JsonSerializer.Serialize(new Dictionary<string,
            string> { ["hash"] = hash }));
        if (!accepted.RootElement.GetProperty("ok").GetBoolean())
        {
            throw new InvalidOperationException(accepted.RootElement.GetRawText());
        }
    }

    /// <summary>POSTs <paramref name="json"/> to <c>/api/commands/{name}?{query}</c>; returns the answer
    /// body.</summary>
    /// <param name="name">The command.</param>
    /// <param name="json">The parameters.</param>
    /// <param name="query">The query, or null.</param>
    /// <returns>The answer.</returns>
    public async Task<JsonDocument> PostCommandAsync(string name, string json, string? query = null)
    {
        string path = query is null
            ? Invariant($"api/commands/{name}")
            : Invariant($"api/commands/{name}?{query}");
        using StringContent content = new(json, Encoding.UTF8, "application/json");
        using HttpResponseMessage response = await Http.PostAsync(new Uri(path, UriKind.Relative), content);
        string body = await response.Content.ReadAsStringAsync();
        return JsonDocument.Parse(body.Length == 0 ? "{}" : body);
    }

    /// <summary>Runs <c>settings.set</c> and <c>settings.apply</c> of one key; throws with the answer when either is
    /// refused.</summary>
    /// <param name="key">The key.</param>
    /// <param name="value">The value text.</param>
    /// <param name="scope"><c>profile</c> or <c>application</c>.</param>
    /// <returns>A task.</returns>
    public async Task SetSettingAsync(string key, string value, string scope = "profile")
    {
        using JsonDocument set = await PostCommandAsync("settings.set",
            JsonSerializer.Serialize(new Dictionary<string, string> { ["scope"] = scope, ["key"] = key, ["value"] = value }));
        RunningSample.ThrowUnlessOk(set);
        using JsonDocument applied = await PostCommandAsync("settings.apply", JsonSerializer.Serialize(new Dictionary<string,
            string> { ["scope"] = scope }));
        RunningSample.ThrowUnlessOk(applied);
    }

    /// <summary>The texts of every message in the list (<c>messages.list</c>).</summary>
    /// <returns>The texts, oldest first as the list answers.</returns>
    public async Task<IReadOnlyList<string>> MessageTextsAsync()
    {
        using JsonDocument list = await PostCommandAsync("messages.list", "{}");
        RunningSample.ThrowUnlessOk(list);
        return [.. list.RootElement.GetProperty("result").GetProperty("entries").EnumerateArray()
            .Select(static entry => entry.GetProperty("text").GetString() ?? string.Empty)];
    }

    #endregion

    #region End

    /// <summary>Ends the run (the stop of the run, as Ctrl+C does) and waits for it, bounded 60 s, without deleting the
    /// folder.</summary>
    /// <returns>The exit code.</returns>
    public async Task<int> StopAsync()
    {
        await _Stop.CancelAsync();
        return await _Run.WaitAsync(_EndWait);
    }

    /// <summary>Ends the run (<c>app.exit</c>; the stop when it is refused) and deletes the folder it owns.</summary>
    /// <returns>A task.</returns>
    /// <exception cref="TimeoutException">The run did not end within 60 s (a hang of the application).</exception>
    public async ValueTask DisposeAsync()
    {
        if (!_Run.IsCompleted)
        {
            try
            {
                // app.exit is not reachable before the licenses are accepted: a refusal ends the run through its stop.
                using JsonDocument answer = await PostCommandAsync("app.exit", "{}", "confirm=true");
                if (!answer.RootElement.TryGetProperty("ok", out JsonElement ok) || !ok.GetBoolean())
                {
                    await _Stop.CancelAsync();
                }
            }
            catch (Exception exception) when (exception is HttpRequestException
                or InvalidOperationException
                or JsonException)
            {
                await _Stop.CancelAsync();
            }

            try
            {
                _ = await _Run.WaitAsync(_EndWait);
            }
            catch (OperationCanceledException)
            {
                // A run cancelled before it listened.
            }
        }

        Http.Dispose();
        _Stop.Dispose();
        if (_OwnsFolder)
        {
            try
            {
                Directory.Delete(SettingsPath, recursive: true);
            }
            catch (IOException)
            {
                // A file still held by an ending writer: the temporary folder stays.
            }
        }
    }

    /// <summary>Records the address the run asks the default browser to open; opens nothing.</summary>
    /// <remarks>Thread-safe: one volatile reference.</remarks>
    private sealed class RecordingBrowser : IBrowserLauncher
    {
        /// <summary>The last address asked for.</summary>
        private volatile Uri? _Opened;

        /// <summary>The last address asked for, or null.</summary>
        public Uri? Opened => _Opened;

        /// <inheritdoc/>
        public bool TryOpen(Uri address, [NotNullWhen(false)] out string? problem)
        {
            _Opened = address;
            problem = null;
            return true;
        }
    }

    /// <summary>Adds the bearer token once it is known.</summary>
    /// <param name="sample">The sample.</param>
    private sealed class TokenHandler(UiSample sample) : DelegatingHandler(new HttpClientHandler())
    {
        /// <inheritdoc/>
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            if (sample.Token is { } token)
            {
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            }

            return base.SendAsync(request, cancellationToken);
        }
    }

    #endregion
}
