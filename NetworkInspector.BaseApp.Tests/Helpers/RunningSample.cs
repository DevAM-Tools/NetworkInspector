// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Helpers;

/// <summary>The result of one command-line call.</summary>
/// <param name="ExitCode">The exit code.</param>
/// <param name="Output">Standard output.</param>
/// <param name="Error">Standard error.</param>
internal sealed record ProcessResult(int ExitCode, string Output, string Error);

/// <summary>Fresh copies of test plugin folders.</summary>
/// <param name="Set">The <c>key=value</c> text of <c>--set plugins.paths</c> naming exactly the copies.</param>
/// <param name="Folders">The copy of each named folder.</param>
internal sealed record TestPluginCopy(string Set, IReadOnlyDictionary<string, string> Folders);

/// <summary>One started sample process with its own settings folder; disposing stops it and deletes the
/// folder.</summary>
/// <remarks>Not thread-safe; one per test. Slow (a process): tests that use it carry the slow marker. Names no type of
/// a
/// NetworkInspector assembly: it starts the sample as a process and reads text (it is compiled into the UI test project
/// too).
/// Sync: the token line starts with the constants of WebMessages (<c>Access token: </c>,
/// <c>Access token rotated: </c>).
/// </remarks>
internal sealed class RunningSample : ISampleRun
{
    #region State

    /// <summary>The token line.</summary>
    private const string _TokenLine = "Access token: ";

    /// <summary>The rotated token line.</summary>
    private const string _RotatedLine = "Access token rotated: ";

    /// <summary>The process.</summary>
    private readonly Process _Process;

    /// <summary>The arguments of the start.</summary>
    private readonly string[] _Arguments;

    /// <summary>Guards the collected text and the waiters.</summary>
    private readonly Lock _Lock = new();

    /// <summary>Standard output so far.</summary>
    private readonly StringBuilder _Output = new();

    /// <summary>Standard error so far.</summary>
    private readonly StringBuilder _Error = new();

    /// <summary>Completes with the address line.</summary>
    private readonly TaskCompletionSource<Uri> _Address = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completes with the next token line.</summary>
    private TaskCompletionSource<string> _NextToken = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The last token.</summary>
    private string? _Token;

    /// <summary>Whether this sample deletes its folder.</summary>
    private bool _OwnsFolder = true;

    /// <summary>Creates the wrapper of a started process.</summary>
    /// <param name="process">The process.</param>
    /// <param name="settingsPath">The settings folder.</param>
    /// <param name="arguments">The start arguments.</param>
    private RunningSample(Process process, string settingsPath, string[] arguments)
    {
        _Process = process;
        SettingsPath = settingsPath;
        _Arguments = arguments;
        Http = new HttpClient(new TokenHandler(this));
    }

    /// <summary>The printed address; with the token on it is the start link.</summary>
    public Uri Address { get; private set; } = null!;

    /// <summary><c>http://127.0.0.1:{port}/</c> whatever the printed address is.</summary>
    public Uri Root { get; private set; } = null!;

    /// <summary>The settings folder.</summary>
    public string SettingsPath { get; }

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

    /// <summary>The process id.</summary>
    public int ProcessId => _Process.Id;

    /// <summary>A client with base address <see cref="Root"/> that sends the bearer token once it is known.</summary>
    public HttpClient Http { get; private set; }

    /// <summary>Closes the open connections of <see cref="Http"/> (a fresh client takes its place), so the application
    /// lists no
    /// agent connection of the harness. Not thread-safe: call it while no request of this helper runs.</summary>
    public void CloseConnections()
    {
        HttpClient old = Http;
        Http = new HttpClient(new TokenHandler(this)) { BaseAddress = old.BaseAddress };
        old.Dispose();
    }

    #endregion

    #region Start

    /// <summary>The path of the sample's apphost.</summary>
    /// <returns>The path.</returns>
    internal static string SamplePath() => AppPath("SampleApplicationPath");

    /// <summary>The path of the apphost the test assembly embedded under a key.</summary>
    /// <param name="pathKey">The metadata key, for example <c>ReplacedStyleApplicationPath</c>.</param>
    /// <returns>The path.</returns>
    internal static string AppPath(string pathKey)
    {
        string dll = typeof(RunningSample).Assembly.GetCustomAttributes(
            typeof(System.Reflection.AssemblyMetadataAttribute), false)
            .Cast<System.Reflection.AssemblyMetadataAttribute>().First(attribute => attribute.Key == pathKey).Value!;
        return Path.ChangeExtension(Path.GetFullPath(dll), OperatingSystem.IsWindows() ? ".exe" : null);
    }

    /// <summary>Copies the named plugin folders of the build (<c>TestPlugins/&lt;name&gt;</c>) into one new temporary
    /// folder each, so a
    /// test owns its copy (a plugin may write next to its assembly), and returns the <c>--set</c> text that points
    /// <c>plugins.paths</c> at exactly those folders.</summary>
    /// <param name="names">The folder names, for example <c>Marker</c>, <c>SamplePlugin</c>.</param>
    /// <returns>The copies.</returns>
    internal static TestPluginCopy CopyTestPlugins(params string[] names)
    {
        Dictionary<string, string> folders = new(StringComparer.Ordinal);
        foreach (string name in names)
        {
            string source = Path.Combine(AppContext.BaseDirectory, "TestPlugins", name);
            string target = TestRunTemp.CreateFolder(Invariant($"ni-plugin-{name}-")).FullName;
            foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                string copy = Path.Combine(target, Path.GetRelativePath(source, file));
                _ = Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                if (!file.EndsWith("ctor-ran.txt", StringComparison.Ordinal))
                {
                    File.Copy(file, copy, overwrite: true);
                }
            }

            folders[name] = target;
        }

        return new TestPluginCopy("plugins.paths=" + JsonSerializer.Serialize(folders.Values.ToArray()), folders);
    }

    /// <summary>Starts the sample with <paramref name="arguments"/> plus <c>--settings-path</c> and
    /// <c>--no-browser</c>; returns once the
    /// address line was read (bounded wait, 30 s).</summary>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The running sample.</returns>
    public static Task<RunningSample> StartAsync(params string[] arguments) =>
        _StartAsync(TestRunTemp.CreateFolder("ni-sample-").FullName, arguments);

    /// <summary>Starts the application whose path the test assembly embedded under <paramref name="pathKey"/> like
    /// <see cref="StartAsync"/> does for the sample, with extra environment variables for test hooks.</summary>
    /// <param name="pathKey">The metadata key of the apphost path.</param>
    /// <param name="environment">Extra environment variables.</param>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The running application.</returns>
    public static Task<RunningSample> StartAppAsync(string pathKey, IReadOnlyList<KeyValuePair<string,
        string>> environment,
        params string[] arguments) => _StartAsync(TestRunTemp.CreateFolder("ni-app-").FullName, arguments, pathKey,
            environment);

    /// <summary>As <see cref="StartAppAsync"/>, with the child's working directory set, so a test can prove the
    /// application writes
    /// nothing there.</summary>
    /// <param name="pathKey">The metadata key of the apphost path.</param>
    /// <param name="environment">Extra environment variables.</param>
    /// <param name="workingDirectory">The working directory of the child.</param>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The running application.</returns>
    public static Task<RunningSample> StartAppInAsync(string pathKey, IReadOnlyList<KeyValuePair<string,
        string>> environment,
        string workingDirectory, params string[] arguments) =>
        _StartAsync(TestRunTemp.CreateFolder("ni-app-").FullName, arguments, pathKey, environment, workingDirectory);

    /// <summary>Starts the sample with extra environment variables (the test hooks of the UI steps).</summary>
    /// <param name="environment">Extra environment variables.</param>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The running sample.</returns>
    public static Task<RunningSample> StartSampleAsync(IReadOnlyList<KeyValuePair<string, string>> environment,
        params string[] arguments) =>
        StartAppAsync("SampleApplicationPath", environment, arguments);

    /// <summary>Starts the application of <paramref name="pathKey"/> on a folder the caller owns (the instance never
    /// deletes it); otherwise as <see cref="StartAppAsync"/>.</summary>
    /// <param name="pathKey">The metadata key of the apphost path.</param>
    /// <param name="folder">The settings folder.</param>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The running application.</returns>
    public static async Task<RunningSample> StartAppInFolderAsync(string pathKey, string folder,
        params string[] arguments)
    {
        RunningSample app = await _StartAsync(folder, arguments, pathKey).ConfigureAwait(false);
        app._OwnsFolder = false;
        return app;
    }

    /// <summary>Starts the sample on a folder the caller owns (the sample never deletes it); otherwise as
    /// <see cref="StartAsync"/>.</summary>
    /// <param name="folder">The settings folder.</param>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The running sample.</returns>
    public static async Task<RunningSample> StartInAsync(string folder, params string[] arguments)
    {
        RunningSample sample = await _StartAsync(folder, arguments).ConfigureAwait(false);
        sample._OwnsFolder = false;
        return sample;
    }

    /// <summary>Starts the sample on a given folder.</summary>
    /// <param name="folder">The settings folder.</param>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The running sample.</returns>
    /// <param name="pathKey">The metadata key of the apphost path.</param>
    /// <param name="environment">Extra environment variables, or null.</param>
    /// <param name="workingDirectory">The working directory of the child, or null for this process's.</param>
    private static async Task<RunningSample> _StartAsync(string folder, string[] arguments, string pathKey = "SampleApplicationPath",
        IReadOnlyList<KeyValuePair<string, string>>? environment = null, string? workingDirectory = null)
    {
        // Every instance prefers a free port of its own (kept for its restarts): with the default port, a page of an
        // ended instance
        // reconnects to the next instance on that port and reloads, which aborts the next navigation of another test.
        if (!arguments.Contains("--port") && !arguments.Any(static argument => argument.StartsWith("app.port=", StringComparison
            .Ordinal)))
        {
            arguments = [.. arguments, "--port", _FreePort()];
        }

        ProcessStartInfo start = _StartInfo(folder, arguments, withBrowserOption: true, pathKey);
        if (workingDirectory is not null)
        {
            start.WorkingDirectory = workingDirectory;
        }

        foreach (KeyValuePair<string, string> variable in environment ?? [])
        {
            start.Environment[variable.Key] = variable.Value;
        }

        Process process = new() { StartInfo = start, EnableRaisingEvents = true };
        RunningSample sample = new(process, folder, arguments);
        process.OutputDataReceived += (_, data) => sample._OnOutput(data.Data);
        process.ErrorDataReceived += (_, data) => sample._OnError(data.Data);
        _ = process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        process.StandardInput.Close();
        Task exited = process.WaitForExitAsync();
        Task first = await Task.WhenAny(sample._Address.Task, exited, Task.Delay(TimeSpan.FromSeconds(30)))
            .ConfigureAwait(false);
        if (first != sample._Address.Task)
        {
            string text = Invariant($"The sample did not print its address. Output: {sample.StandardOutput} Error: {sample.StandardError}");
            await sample.DisposeAsync().ConfigureAwait(false);
            throw new InvalidOperationException(text);
        }

        sample.Address = await sample._Address.Task.ConfigureAwait(false);
        sample.Root = new Uri(sample.Address.GetLeftPart(UriPartial.Authority) + "/");
        sample.Http.BaseAddress = sample.Root;
        return sample;
    }

    /// <summary>A port that is free on the loopback address now; the operating system picks it.</summary>
    /// <returns>The port as text.</returns>
    private static string _FreePort()
    {
        System.Net.Sockets.TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Whether a command line starts the application rather than calling a verb (<c>run</c>, <c>help</c>,
    /// <c>license</c>, …): no arguments, or a first argument that is an option.</summary>
    /// <param name="arguments">The arguments before <c>--settings-path</c>.</param>
    /// <returns>True for a start, which takes <c>--no-browser</c>; a verb rejects that option.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="arguments"/> is null.</exception>
    internal static bool IsStart(IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        return arguments.Count == 0 || arguments[0].StartsWith("--", StringComparison.Ordinal);
    }

    /// <summary>The start info of the sample.</summary>
    /// <param name="folder">The settings folder.</param>
    /// <param name="arguments">The arguments.</param>
    /// <param name="withBrowserOption">Whether to add <c>--no-browser</c>.</param>
    /// <param name="pathKey">The metadata key of the apphost path.</param>
    /// <returns>The start info.</returns>
    private static ProcessStartInfo _StartInfo(string folder, string[] arguments, bool withBrowserOption,
        string pathKey = "SampleApplicationPath")
    {
        ProcessStartInfo start = new(AppPath(pathKey))
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,

            // Its own hidden console and process group: the stop signal (Ctrl+Break, StopSignal) can target this
            // child's group alone and
            // reaches no other process of the test run.
            CreateNoWindow = true,
        };
        if (OperatingSystem.IsWindows())
        {
            start.CreateNewProcessGroup = true;
        }

        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        start.ArgumentList.Add("--settings-path");
        start.ArgumentList.Add(folder);
        if (withBrowserOption)
        {
            start.ArgumentList.Add("--no-browser");
        }

        return start;
    }

    /// <summary>Collects one output line; the token and the address lines complete their waits.</summary>
    /// <param name="line">The line, or null at the end.</param>
    private void _OnOutput(string? line)
    {
        if (line is null)
        {
            return;
        }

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

        if (token is not null)
        {
            _ = token.TrySetResult(value!);
        }

        if (line.StartsWith("http://", StringComparison.Ordinal))
        {
            _ = _Address.TrySetResult(new Uri(line));
        }
    }

    /// <summary>Collects one error line.</summary>
    /// <param name="line">The line, or null at the end.</param>
    private void _OnError(string? line)
    {
        if (line is null)
        {
            return;
        }

        lock (_Lock)
        {
            _ = _Error.AppendLine(line);
        }
    }

    #endregion

    #region Calls

    /// <summary>Completes with the token of the next token line; bounded wait, 10 s.</summary>
    /// <returns>The token.</returns>
    public async Task<string> NextTokenAsync()
    {
        Task<string> next;
        lock (_Lock)
        {
            next = _NextToken.Task;
        }

        try
        {
            return await next.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
        }
        catch (TimeoutException exception)
        {
            throw new InvalidOperationException(Invariant($"No token line. Output: {StandardOutput}"), exception);
        }
    }

    /// <summary>A bounded wait for the process to end.</summary>
    /// <param name="timeout">The bound.</param>
    /// <returns>The exit code.</returns>
    /// <exception cref="TimeoutException">The process still runs; the message carries its standard error.</exception>
    public async Task<int> WaitForExitAsync(TimeSpan timeout)
    {
        try
        {
            await _Process.WaitForExitAsync().WaitAsync(timeout).ConfigureAwait(false);
        }
        catch (TimeoutException exception)
        {
            throw new TimeoutException(Invariant($"The sample did not end within {timeout}. Error: {StandardError}"), exception);
        }

        return _Process.ExitCode;
    }

    /// <summary>Ends this process with <c>app.exit?confirm=true</c> and starts a new one on the same folder with the
    /// same arguments.</summary>
    /// <returns>The new sample, which owns the folder.</returns>
    public async Task<RunningSample> RestartAsync()
    {
        _ = await PostCommandAsync("app.exit", "{}", "confirm=true").ConfigureAwait(false);
        _ = await WaitForExitAsync(TimeSpan.FromSeconds(30)).ConfigureAwait(false);
        _OwnsFolder = false;
        return await _StartAsync(SettingsPath, _Arguments).ConfigureAwait(false);
    }

    /// <summary>Runs one command-line call of the same executable to the end, arguments plus <c>--settings-path</c> of
    /// this run.</summary>
    /// <param name="standardInput">Piped to standard input, or null (closed).</param>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The result.</returns>
    public Task<ProcessResult> RunVerbAsync(string? standardInput, params string[] arguments) =>
        RunVerbWithEnvironmentAsync(standardInput, [], arguments);

    /// <summary>As <see cref="RunVerbAsync"/> with extra environment variables on the child.</summary>
    /// <param name="standardInput">Piped to standard input, or null.</param>
    /// <param name="environment">The variables.</param>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The result.</returns>
    public Task<ProcessResult> RunVerbWithEnvironmentAsync(string? standardInput, IReadOnlyList<KeyValuePair<string,
        string>> environment,
        params string[] arguments) => RunToEndAsync(SettingsPath, standardInput, environment, arguments);

    /// <summary>Runs the application of <paramref name="pathKey"/> to the end on a folder (bounded at 60 s, killing
    /// the process tree on overrun).</summary>
    /// <param name="pathKey">The metadata key of the apphost path.</param>
    /// <param name="folder">The settings folder.</param>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The result.</returns>
    internal static async Task<ProcessResult> RunAppToEndAsync(string pathKey, string folder, params string[] arguments)
    {
        ProcessStartInfo start = _StartInfo(folder, arguments, withBrowserOption: IsStart(arguments), pathKey);
        using Process process = Process.Start(start)!;
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        process.StandardInput.Close();
        try
        {
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(60)).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // Process already exited between WaitAsync and Kill.
            }

            throw;
        }

        return new ProcessResult(process.ExitCode, await output.ConfigureAwait(false), await error.ConfigureAwait(
            false));
    }

    /// <summary>Runs the sample to the end on a folder.</summary>
    /// <param name="folder">The settings folder.</param>
    /// <param name="standardInput">Piped to standard input, or null.</param>
    /// <param name="environment">Extra variables.</param>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The result.</returns>
    internal static async Task<ProcessResult> RunToEndAsync(string folder, string? standardInput,
        IReadOnlyList<KeyValuePair<string, string>> environment,
        params string[] arguments)
    {
        // A start that should fail gets --no-browser too: if a regression lets it succeed, the browser would open in
        // the person's
        // own browser, which is no child of the run, so the run guard would not see it.
        ProcessStartInfo start = _StartInfo(folder, arguments, withBrowserOption: IsStart(arguments));
        foreach (KeyValuePair<string, string> variable in environment)
        {
            start.Environment[variable.Key] = variable.Value;
        }

        using Process process = Process.Start(start)!;
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        if (standardInput is not null)
        {
            await process.StandardInput.WriteAsync(standardInput).ConfigureAwait(false);
        }

        process.StandardInput.Close();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(60)).ConfigureAwait(false);
        return new ProcessResult(process.ExitCode, await output.ConfigureAwait(false), await error.ConfigureAwait(
            false));
    }

    /// <summary>Waits until every plugin of this process settled (<c>app.status</c> field <c>plugins.settled</c>);
    /// bounded, 20 s.</summary>
    /// <returns>A task.</returns>
    /// <exception cref="TimeoutException">The plugins did not settle within 20 s.</exception>
    /// <remarks>Polls: a process that starts on accepted licenses loads its plugins after its port answers, and REST
    /// offers no
    /// change event a test could wait on.</remarks>
    public async Task WaitPluginsSettledAsync()
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (watch.Elapsed < TimeSpan.FromSeconds(20))
        {
            using JsonDocument status = await PostCommandAsync("app.status", "{}").ConfigureAwait(false);
            ThrowUnlessOk(status);
            bool settled = status.RootElement.GetProperty("result").GetProperty("fields").EnumerateArray()
                .Any(static field => field.GetProperty("name").GetString() == "plugins.settled" && field.GetProperty("value").ValueKind
                    == JsonValueKind.True);
            if (settled)
            {
                return;
            }

            // A bounded wait for another process's state: no event crosses the process boundary.
            await Task.Delay(50).ConfigureAwait(false);
        }

        throw new TimeoutException("The plugins did not settle within 20 s.");
    }

    /// <summary>Reads the hash with <c>license.read</c> and runs <c>license.accept</c>.</summary>
    /// <returns>A task.</returns>
    public async Task AcceptLicensesAsync()
    {
        using JsonDocument read = await PostCommandAsync("license.read", "{}").ConfigureAwait(false);
        string hash = read.RootElement.GetProperty("result").GetProperty("hash").GetString()!;
        using JsonDocument accepted = await PostCommandAsync("license.accept", JsonSerializer.Serialize(new Dictionary<string,
            string> { ["hash"] = hash }))
            .ConfigureAwait(false);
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
        using HttpResponseMessage response = await Http.PostAsync(new Uri(path, UriKind.Relative), content)
            .ConfigureAwait(false);
        string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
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
            JsonSerializer.Serialize(new Dictionary<string, string> { ["scope"] = scope, ["key"] = key, ["value"] = value }))
                .ConfigureAwait(false);
        ThrowUnlessOk(set);
        using JsonDocument applied = await PostCommandAsync("settings.apply",
            JsonSerializer.Serialize(new Dictionary<string, string> { ["scope"] = scope })).ConfigureAwait(false);
        ThrowUnlessOk(applied);
    }

    /// <summary>The texts of every message in the list (<c>messages.list</c>).</summary>
    /// <returns>The texts, oldest first as the list answers.</returns>
    public async Task<IReadOnlyList<string>> MessageTextsAsync()
    {
        using JsonDocument list = await PostCommandAsync("messages.list", "{}").ConfigureAwait(false);
        ThrowUnlessOk(list);
        return [.. list.RootElement.GetProperty("result").GetProperty("entries").EnumerateArray()
            .Select(static entry => entry.GetProperty("text").GetString() ?? string.Empty)];
    }

    /// <summary>Throws with the whole answer unless it is <c>ok</c>.</summary>
    /// <param name="answer">The answer.</param>
    /// <exception cref="InvalidOperationException">The answer is not ok.</exception>
    public static void ThrowUnlessOk(JsonDocument answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        if (!answer.RootElement.TryGetProperty("ok", out JsonElement ok) || !ok.GetBoolean())
        {
            throw new InvalidOperationException(answer.RootElement.GetRawText());
        }
    }

    #endregion

    #region End

    /// <summary>Stops the process (app.exit; a kill when it is refused or after 10 s) and deletes the folder it
    /// owns.</summary>
    /// <returns>A task.</returns>
    public async ValueTask DisposeAsync()
    {
        if (!_Process.HasExited)
        {
            try
            {
                // app.exit is not reachable before the licenses are accepted: a refusal ends the process at once.
                using JsonDocument answer = await PostCommandAsync("app.exit", "{}", "confirm=true").ConfigureAwait(false);
                if (!answer.RootElement.TryGetProperty("ok", out JsonElement ok) || !ok.GetBoolean())
                {
                    _Process.Kill(entireProcessTree: true);
                }

                _ = await WaitForExitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is HttpRequestException
                or TimeoutException
                or InvalidOperationException
                or JsonException)
            {
                _Process.Kill(entireProcessTree: true);
            }
        }

        Http.Dispose();
        _Process.Dispose();
        if (_OwnsFolder)
        {
            try
            {
                Directory.Delete(SettingsPath, recursive: true);
            }
            catch (IOException)
            {
                // A file still held by an ending process: the temporary folder stays.
            }
        }
    }

    /// <summary>Adds the bearer token once it is known.</summary>
    /// <param name="sample">The sample.</param>
    private sealed class TokenHandler(RunningSample sample) : DelegatingHandler(new HttpClientHandler())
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
