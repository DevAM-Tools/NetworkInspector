// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Logging;

/// <summary>The diagnostic log of the running host: application loggers, the level and file switches, and no secrets on
/// disk.</summary>
[Category("Slow")] // Slow by design: every test starts the web host in process.
public sealed class DiagnosticLogTests
{
    /// <summary>A Debug line of the counter's logger.</summary>
    private static readonly Action<ILogger, Exception?> _DebugProbe = LoggerMessage.Define(LogLevel.Debug, new EventId(
        99), "Counter debug probe");

    /// <summary>A client of the host that does not follow redirects.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The client.</returns>
    private static HttpClient _NoRedirects(InProcessSample sample)
    {
        HttpClientHandler handler = new() { AllowAutoRedirect = false };
        return new HttpClient(handler) { BaseAddress = sample.App.Address };
    }

    [Test, Property("Card", "TEST-LOG-DIAGNOSTIC")]
    public async Task ApplicationLoggerReachesTheFileAtItsLevel()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync(arguments: ["--set", "log.level=information"]);
        await sample.AcceptLicensesAsync();
        ILogger<SampleCounter> logger = sample.App.Services.GetRequiredService<ILogger<SampleCounter>>();

        // The sample's own plugin raised the counter during its start (the accept waits for it): it starts at 0 again.
        (_, JsonDocument reset) = await sample.PostCommandAsync("sample.counter.reset", "{}");
        reset.Dispose();
        (int status, JsonDocument answer) = await sample.PostCommandAsync("sample.counter.add", "{\"amount\":3}");
        answer.Dispose();
        _DebugProbe(logger, null);
        IReadOnlyList<string> lines = await sample.FlushedLogLinesAsync();

        string[] counter = [.. lines.Where(static line => line.Contains("Counter changed to 3", StringComparison.Ordinal))];
        await Assert.That(status).IsEqualTo(200);
        await Assert.That(counter.Length).IsEqualTo(1);
        await Assert.That(counter[0]).Contains(" Information ").And.Contains("SampleCounter");
        await Assert.That(lines.Any(static line => line.Contains("Counter debug probe", StringComparison.Ordinal))).IsFalse();
    }

    [Test, Property("Card", "TEST-LOG-DIAGNOSTIC-SECRETS")]
    public async Task NoLineHoldsTokenOrStartKey()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync(arguments: ["--set", "log.level=debug", "--set", "access.requireToken=true"]);
        string token = sample.PrintedToken()!;
        string link = sample.Output.ToString().Split('\n', StringSplitOptions.TrimEntries).First(static line => line
            .StartsWith("http://", StringComparison.Ordinal));
        string key = link[(link.IndexOf("key=", StringComparison.Ordinal) + 4)..];
        using HttpClient client = _NoRedirects(sample);

        using HttpRequestMessage bearer = new(HttpMethod.Get, new Uri("/api/status", UriKind.Relative));
        bearer.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        using HttpResponseMessage withBearer = await client.SendAsync(bearer);
        using HttpResponseMessage withQuery = await client.GetAsync(new Uri("/api/status?access_token=" + token, UriKind.Relative));
        using HttpResponseMessage withLink = await client.GetAsync(new Uri("/start?key=" + key, UriKind.Relative));
        IReadOnlyList<string> lines = await sample.FlushedLogLinesAsync();

        await Assert.That((int)withBearer.StatusCode).IsEqualTo(200);
        await Assert.That((int)withLink.StatusCode).IsEqualTo(302);
        await Assert.That(lines.Any(static line => line.Contains("Microsoft.AspNetCore", StringComparison.Ordinal))).IsTrue();
        await Assert.That(lines.Any(line => line.Contains(token, StringComparison.Ordinal))).IsFalse();
        await Assert.That(lines.Any(line => line.Contains(key, StringComparison.Ordinal))).IsFalse();
    }

    [Test, Property("Card", "TEST-LOG-SWITCH")]
    public async Task LevelAndFileSwitchApplyWithoutRestart()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();

        (_, JsonDocument read) = await sample.PostCommandAsync("settings.read", "{\"scope\":\"application\",\"key\":\"log.level\"}");
        string? level;
        using (read)
        {
            level = read.RootElement.GetProperty("result").GetProperty("rows")[0].GetProperty("valueText").GetString();
        }

        await sample.SetSettingAsync("log.level", "debug");
        _ = await sample.Http.GetStringAsync(new Uri("/api/status?probe=debug-on", UriKind.Relative));
        IReadOnlyList<string> debugLines = await sample.FlushedLogLinesAsync();

        // Lines written while the file is off carry a probe text; the file is turned back on directly to flush and
        // read.
        await sample.SetSettingAsync("log.fileEnabled", "false");
        for (int index = 0; index < 5; index++)
        {
            _ = await sample.Http.GetStringAsync(new Uri(Invariant($"/api/status?probe=off-{index}"), UriKind.Relative));
        }

        sample.Composition.Messages.Emit(MessageType.Info, "test", "probe message while off");
        sample.Composition.Log!.Enabled = true;
        IReadOnlyList<string> offLines = await sample.FlushedLogLinesAsync();

        await Assert.That(level).IsEqualTo("warning");
        await Assert.That(debugLines.Any(static line => line.Contains(" Debug Microsoft.AspNetCore", StringComparison.Ordinal))).IsTrue();
        await Assert.That(offLines.Any(static line => line.Contains("probe=off", StringComparison.Ordinal))).IsFalse();
        await Assert.That(offLines.Any(static line => line.Contains("probe message while off", StringComparison.Ordinal))).IsFalse();
    }
}

/// <summary>The logging provider over a real log file in a temporary folder.</summary>
public sealed class BaseLoggerProviderTests
{
    /// <summary>A log file in a folder.</summary>
    /// <param name="folder">The folder.</param>
    /// <returns>The log file.</returns>
    private static LogFile _Open(string folder)
    {
        if (!LogFile.TryOpen(folder, "Test", new LimitWriter(BaseAppLimits.LogFileSize).Limit, new LimitWriter(BaseAppLimits
            .LogFiles).Limit,
            TimeProvider.System, out LogFile? log, out string? problem))
        {
            throw new InvalidOperationException(problem);
        }

        return log;
    }

    /// <summary>Writes one line at each level through a provider at <paramref name="minimum"/> and returns the file
    /// lines.</summary>
    /// <param name="minimum">The provider level.</param>
    /// <param name="enabled">Whether the file writes.</param>
    /// <returns>The lines.</returns>
    private static async Task<IReadOnlyList<string>> _WriteEachLevelAsync(LogLevel minimum, bool enabled)
    {
        using TempFolder temp = new();
        LogFile log = _Open(temp.Path);
        log.Enabled = enabled;
        using (BaseLoggerProvider provider = new(TimeProvider.System, new()))
        {
            provider.Attach(log);
            provider.SetLevel(minimum);
            ILogger logger = provider.CreateLogger("Test.Category");
            foreach (LogLevel level in (LogLevel[])[LogLevel.Debug, LogLevel.Information, LogLevel.Warning, LogLevel
                .Error])
            {
                logger.Log(level, new EventId(1), level, null, static (state, _) => Invariant($"line at {state}"));
            }
        }

        await log.DisposeAsync();
        return InProcessSample.LogLines(temp.Path);
    }

    [Test]
    [Arguments("off", LogLevel.None)]
    [Arguments("error", LogLevel.Error)]
    [Arguments("warning", LogLevel.Warning)]
    [Arguments("information", LogLevel.Information)]
    [Arguments("debug", LogLevel.Debug)]
    [Arguments(null, LogLevel.Warning)]
    public async Task EachSettingNameMapsToItsLevel(string? name, LogLevel level) =>
        await Assert.That(BaseLoggerProvider.LevelOf(name)).IsEqualTo(level);

    [Test]
    public async Task LinesBelowTheLevelAreDropped()
    {
        IReadOnlyList<string> lines = await _WriteEachLevelAsync(LogLevel.Warning, enabled: true);

        await Assert.That(lines.Count).IsEqualTo(2);
        await Assert.That(lines[0]).Contains(" Warning Test.Category").And.Contains("line at Warning");
        await Assert.That(lines[1]).Contains(" Error Test.Category");
    }

    [Test]
    public async Task NoneWritesNothing() => await Assert.That((await _WriteEachLevelAsync(LogLevel.None,
        enabled: true)).Count).IsEqualTo(0);

    [Test]
    public async Task DisabledFileWritesNothing() => await Assert.That((await _WriteEachLevelAsync(LogLevel.Debug,
        enabled: false)).Count).IsEqualTo(0);

    [Test]
    public async Task ExceptionIsSummarizedAndSecretsMasked()
    {
        using TempFolder temp = new();
        LogFile log = _Open(temp.Path);
        SecretRedactor redactor = new();
        redactor.Add("s3cret");
        using (BaseLoggerProvider provider = new(TimeProvider.System, redactor))
        {
            provider.Attach(log);
            ILogger logger = provider.CreateLogger("Test.Category");
            InvalidOperationException failure = new("broken s3cret");
            logger.Log(LogLevel.Error, new EventId(2), "failed", failure, static (state, _) => state);
        }

        await log.DisposeAsync();
        IReadOnlyList<string> lines = InProcessSample.LogLines(temp.Path);

        await Assert.That(lines.Count).IsEqualTo(1);
        await Assert.That(lines[0]).EndsWith("failed (InvalidOperationException: broken ***)");
    }

    [Test]
    public async Task DynamicLoggerCategoryIsRedactedAtWriteTime()
    {
        using TempFolder temp = new();
        LogFile log = _Open(temp.Path);
        SecretRedactor redactor = new();
        using (BaseLoggerProvider provider = new(TimeProvider.System, redactor))
        {
            provider.Attach(log);
            ILogger logger = provider.CreateLogger("Plugin.tok-42-secret.Worker");
            redactor.Add("tok-42-secret");
            logger.Log(LogLevel.Warning, new EventId(3), "saw tok-42-secret", null, static (state, _) => state);
        }

        await log.DisposeAsync();
        IReadOnlyList<string> lines = InProcessSample.LogLines(temp.Path);

        await Assert.That(lines.Count).IsEqualTo(1);
        await Assert.That(lines[0]).DoesNotContain("tok-42-secret");
        await Assert.That(lines[0]).Contains("Plugin.***.Worker: saw ***");
    }
}
