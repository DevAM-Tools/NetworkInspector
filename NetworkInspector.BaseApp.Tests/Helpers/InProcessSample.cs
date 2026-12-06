// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Helpers;

/// <summary>A clock whose time a test sets. Thread-safe: the time is one interlocked value.</summary>
internal sealed class ManualTime : TimeProvider
{
    /// <summary>The ticks of now.</summary>
    private long _Ticks = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero).UtcTicks;

    /// <inheritdoc/>
    public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref _Ticks), TimeSpan.Zero);

    /// <summary>Moves the clock forward.</summary>
    /// <param name="delta">The step.</param>
    public void Advance(TimeSpan delta) => Interlocked.Add(ref _Ticks, delta.Ticks);
}

/// <summary>A browser launcher that records the address and opens nothing.</summary>
internal sealed class NoBrowser : IBrowserLauncher
{
    /// <summary>The last address asked for.</summary>
    public Uri? Opened { get; private set; }

    /// <inheritdoc/>
    public bool TryOpen(Uri address, [System.Diagnostics.CodeAnalysis.NotNullWhen(false)] out string? problem)
    {
        Opened = address;
        problem = null;
        return true;
    }
}

/// <summary>
/// The sample application run inside the test process through <c>BaseApp.RunAsync(seams)</c>: a real host on a
/// system-chosen port,
/// string writers for standard output and error, a fresh settings folder. Disposing ends the run and deletes the
/// folder.
/// </summary>
/// <remarks>Not thread-safe; one per test. The license inventory is the sample's embedded one (the test process has
/// none).</remarks>
internal sealed class InProcessSample : IAsyncDisposable
{
    /// <summary>Ends the run.</summary>
    private readonly CancellationTokenSource _Stop = new();

    /// <summary>The run.</summary>
    private Task<int> _Run = Task.FromResult(0);

    /// <summary>The settings folder.</summary>
    public string SettingsPath { get; } = TestRunTemp.CreateFolder("ni-inproc-").FullName;

    /// <summary>Standard output of the run.</summary>
    public StringWriter Output { get; } = new();

    /// <summary>Standard error of the run.</summary>
    public StringWriter Error { get; } = new();

    /// <summary>The running host.</summary>
    public RunningApp App { get; private set; } = null!;

    /// <summary>A client of the host's root.</summary>
    public HttpClient Http { get; private set; } = null!;

    /// <summary>The composition.</summary>
    public CoreComposition Composition => App.Composition;

    /// <summary>The exit code once the run ended.</summary>
    public Task<int> Run => _Run;

    /// <summary>Builds the sample with extra configuration and arguments.</summary>
    /// <param name="settingsPath">The settings folder.</param>
    /// <param name="configure">More configuration, or null.</param>
    /// <param name="arguments">Extra arguments.</param>
    /// <returns>The built application.</returns>
    internal static BaseApp Build(string settingsPath, Action<BaseApplicationBuilder>? configure,
        params string[] arguments)
    {
        BaseApplicationBuilder builder = BaseApplication.CreateBuilder([.. arguments, "--settings-path", settingsPath, "--no-browser"],
            SampleApplication.CreateIdentity());
        SampleApplication.Configure(builder);
        builder.Core.ApplicationInventory = static () =>
            typeof(SampleApplication).Assembly.GetManifestResourceStream(NetworkInspector.Licensing.LicenseInventory
                .ResourceName);
        configure?.Invoke(builder);
        return builder.Build();
    }

    /// <summary>Starts the sample in process; returns once the host listens.</summary>
    /// <param name="configure">More configuration, or null.</param>
    /// <param name="time">The clock of the seams, or the system clock.</param>
    /// <param name="adjust">Changes the seams (port override, listen address), or null.</param>
    /// <param name="arguments">Extra arguments.</param>
    /// <returns>The running sample.</returns>
    public static async Task<InProcessSample> StartAsync(Action<BaseApplicationBuilder>? configure = null,
        TimeProvider? time = null,
        Func<HostSeams, HostSeams>? adjust = null, params string[] arguments)
    {
        InProcessSample sample = new();
        BaseApp app = Build(sample.SettingsPath, configure, arguments);
        TaskCompletionSource<RunningApp> started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        HostSeams seams = new(TextWriter.Synchronized(sample.Output), TextWriter.Synchronized(sample.Error), TextReader
            .Null, new NoBrowser(),
            time ?? TimeProvider.System, OwnsProcess: false, PortOverride: 0, IPAddress.Loopback, running => started
                .TrySetResult(running));
        sample._Run = app.RunAsync(adjust?.Invoke(seams) ?? seams, sample._Stop.Token);
        Task first = await Task.WhenAny(started.Task, sample._Run).ConfigureAwait(false);
        if (first != started.Task)
        {
            int code = await sample._Run.ConfigureAwait(false);
            throw new InvalidOperationException(Invariant($"The sample ended with {code} before it listened. Error: {sample.Error}"));
        }

        sample.App = await started.Task.ConfigureAwait(false);
        sample.Http = new HttpClient { BaseAddress = sample.App.Address };
        return sample;
    }

    /// <summary>The bearer token the calls send, or null.</summary>
    public string? Token { get; set; }

    /// <summary>The token of the first token line on standard output, or null.</summary>
    /// <returns>The token.</returns>
    public string? PrintedToken()
    {
        const string Prefix = "Access token: ";
        foreach (string line in Output.ToString().Split('\n', StringSplitOptions.TrimEntries))
        {
            if (line.StartsWith(Prefix, StringComparison.Ordinal))
            {
                return line[Prefix.Length..];
            }
        }

        return null;
    }

    /// <summary>POSTs <paramref name="json"/> to <c>/api/commands/{name}?{query}</c> with <see cref="Token"/>; returns
    /// the status and
    /// the answer body.</summary>
    /// <param name="name">The command.</param>
    /// <param name="json">The parameters.</param>
    /// <param name="query">The query, or null.</param>
    /// <returns>The status code and the body.</returns>
    public async Task<(int Status, JsonDocument Body)> PostCommandAsync(string name, string json, string? query = null)
    {
        string path = query is null
            ? Invariant($"/api/commands/{name}")
            : Invariant($"/api/commands/{name}?{query}");
        using HttpRequestMessage request = new(HttpMethod.Post, new Uri(path, UriKind.Relative));
        request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        if (Token is { } token)
        {
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        }

        using HttpResponseMessage response = await Http.SendAsync(request).ConfigureAwait(false);
        string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        return ((int)response.StatusCode, JsonDocument.Parse(body.Length == 0 ? "{}" : body));
    }

    /// <summary>Sends one request with <see cref="Token"/> and returns status, headers, and body text.</summary>
    /// <param name="method">The method.</param>
    /// <param name="path">The path and query.</param>
    /// <param name="json">A JSON body, or null for none.</param>
    /// <param name="adjust">Adds headers, or null.</param>
    /// <returns>The answer.</returns>
    public async Task<RawAnswer> SendAsync(HttpMethod method, string path, string? json = null,
        Action<HttpRequestMessage>? adjust = null)
    {
        using HttpRequestMessage request = new(method, new Uri(path, UriKind.Relative));
        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        if (Token is { } token)
        {
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        }

        adjust?.Invoke(request);
        using HttpResponseMessage response = await Http.SendAsync(request).ConfigureAwait(false);
        string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        Dictionary<string, string> headers = new(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, IEnumerable<string>> header in response.Headers.Concat(response.Content.Headers))
        {
            headers[header.Key] = string.Join(", ", header.Value);
        }

        return new RawAnswer((int)response.StatusCode, headers, body);
    }

    /// <summary>Runs <c>settings.set</c> and <c>settings.apply</c> of one key over REST; throws with the answer when
    /// either is refused.</summary>
    /// <param name="key">The key.</param>
    /// <param name="value">The value text.</param>
    /// <param name="scope"><c>profile</c> or <c>application</c>.</param>
    /// <returns>A task.</returns>
    public async Task SetSettingAsync(string key, string value, string scope = "application")
    {
        (_, JsonDocument set) = await PostCommandAsync("settings.set",
            JsonSerializer.Serialize(new Dictionary<string, string> { ["scope"] = scope, ["key"] = key, ["value"] = value }))
                .ConfigureAwait(false);
        using (set)
        {
            RunningSample.ThrowUnlessOk(set);
        }

        (_, JsonDocument applied) = await PostCommandAsync("settings.apply",
            JsonSerializer.Serialize(new Dictionary<string, string> { ["scope"] = scope })).ConfigureAwait(false);
        using (applied)
        {
            RunningSample.ThrowUnlessOk(applied);
        }
    }

    /// <summary>Runs <c>settings.set</c> and <c>settings.apply</c> of one key as the person (origin <c>Ui</c>), for the
    /// keys agents may
    /// not change; throws with the error when either is refused.</summary>
    /// <param name="key">The key.</param>
    /// <param name="value">The value text.</param>
    /// <param name="scope"><c>profile</c> or <c>application</c>.</param>
    /// <returns>A task.</returns>
    public async Task SetSettingAsPersonAsync(string key, string value, string scope = "application")
    {
        byte[] set = JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, string> { ["scope"] = scope, ["key"] = key, [
            "value"] = value });
        byte[] apply = JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, string> { ["scope"] = scope });
        foreach ((string name, byte[] parameters) in ((string, byte[])[])[("settings.set", set), ("settings.apply", apply)])
        {
            JsonCommandAnswer answer = await Composition.Commands.RunJsonAsync(name, parameters, CommandOrigin.Ui,
                new(), CancellationToken.None)
                .ConfigureAwait(false);
            if (!answer.Ok)
            {
                throw new InvalidOperationException(answer.Error?.Message);
            }
        }
    }

    /// <summary>Writes one marker line through <see cref="LogFile.TryWriteNow"/>, which returns once every earlier line
    /// is on disk,
    /// then reads every line of every log file of the run.</summary>
    /// <param name="marker">The marker text.</param>
    /// <returns>The lines.</returns>
    /// <exception cref="InvalidOperationException">The log file is off or the marker was not written in
    /// time.</exception>
    public async Task<IReadOnlyList<string>> FlushedLogLinesAsync(string marker = "flush marker")
    {
        LogFile log = Composition.Log ?? throw new InvalidOperationException("The run has no log file.");
        bool written = await Task.Run(() => log.TryWriteNow(DateTimeOffset.UtcNow, "Info", "test", marker, TimeSpan.FromSeconds(
            10)))
            .ConfigureAwait(false);
        if (!written)
        {
            throw new InvalidOperationException("The marker line was not written.");
        }

        return LogLines(Path.Combine(SettingsPath, "logs"));
    }

    /// <summary>Every line of every <c>*.log</c> file below a folder, read while the writers may still hold the
    /// files.</summary>
    /// <param name="folder">The log folder.</param>
    /// <returns>The lines.</returns>
    public static IReadOnlyList<string> LogLines(string folder)
    {
        List<string> lines = [];
        if (!Directory.Exists(folder))
        {
            return lines;
        }

        foreach (string file in Directory.EnumerateFiles(folder, "*.log", SearchOption.AllDirectories))
        {
            using FileStream stream = new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using StreamReader reader = new(stream, Encoding.UTF8);
            while (reader.ReadLine() is { } line)
            {
                lines.Add(line);
            }
        }

        return lines;
    }

    /// <summary>Accepts the licenses as the person and waits until the plugins settled.</summary>
    /// <returns>A task.</returns>
    /// <remarks>Runs <c>license.accept</c> through the agent runner of the host, which returns once the plugin start
    /// settled.</remarks>
    public async Task AcceptLicensesAsync()
    {
        AgentCommandRunner runner = App.Services.GetRequiredService<AgentCommandRunner>();
        byte[] parameters = JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, string> { ["hash"] = Composition
            .Licenses.Hash });
        JsonCommandAnswer accepted = await runner.RunAsync("license.accept", parameters, CommandOrigin.Ui, new(), CancellationToken
            .None)
            .ConfigureAwait(false);
        if (!accepted.Ok)
        {
            throw new InvalidOperationException(accepted.Error?.Message);
        }
    }

    /// <summary>Waits until no job of the run is pending or running (bounded, 20 s): after
    /// <see cref="AcceptLicensesAsync"/> the
    /// sample's own plugin may still run its short warm-up job.</summary>
    /// <returns>A task.</returns>
    /// <exception cref="TimeoutException">A job still runs after 20 s.</exception>
    /// <remarks>Polls the job snapshots every 20 ms: the jobs raise a change event, but a poll keeps this helper free
    /// of a subscription
    /// that would outlive a failed wait.</remarks>
    public async Task WaitJobsEndedAsync()
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (watch.Elapsed < TimeSpan.FromSeconds(20))
        {
            if (!Composition.Jobs.Read().Any(static job => job.State is JobState.Pending or JobState.Running))
            {
                return;
            }

            // A short bounded wait for the job's own thread.
            await Task.Delay(20).ConfigureAwait(false);
        }

        throw new TimeoutException("A job of the run still ran after 20 s.");
    }

    /// <summary>Ends the run and waits for it (bounded, 30 s) without deleting the folder, so a test can scan the files
    /// it left.</summary>
    /// <returns>The exit code.</returns>
    public async Task<int> StopAsync()
    {
        await _Stop.CancelAsync().ConfigureAwait(false);
        return await _Run.WaitAsync(TimeSpan.FromSeconds(30)).ConfigureAwait(false);
    }

    /// <summary>Ends the run, waits for it, and deletes the folder.</summary>
    /// <returns>A task.</returns>
    public async ValueTask DisposeAsync()
    {
        await _Stop.CancelAsync().ConfigureAwait(false);
        try
        {
            _ = await _Run.WaitAsync(TimeSpan.FromSeconds(30)).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // A run cancelled before it listened.
        }

        Http?.Dispose();
        _Stop.Dispose();
        try
        {
            Directory.Delete(SettingsPath, recursive: true);
        }
        catch (IOException)
        {
            // A file still held: the temporary folder stays.
        }
    }
}

/// <summary>One HTTP answer as a test reads it.</summary>
/// <param name="Status">The status code.</param>
/// <param name="Headers">Response and content headers, names ignoring case, values joined.</param>
/// <param name="Body">The body text.</param>
internal sealed record RawAnswer(int Status, IReadOnlyDictionary<string, string> Headers, string Body)
{
    /// <summary>The body as JSON; the caller disposes it.</summary>
    /// <returns>The document.</returns>
    public JsonDocument Json() => JsonDocument.Parse(Body);
}
