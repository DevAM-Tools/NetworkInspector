// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using HostSeams = NetworkInspector.BaseApp.Hosting.HostSeams;
using IBrowserLauncher = NetworkInspector.BaseApp.Hosting.IBrowserLauncher;
using JsonNode = System.Text.Json.Nodes.JsonNode;
using JsonObject = System.Text.Json.Nodes.JsonObject;
using LicenseInventory = NetworkInspector.Licensing.LicenseInventory;
using SampleApplication = Sample.Application.SampleApplication;

namespace NetworkInspector.BaseApp.UiTest.Docs;

/// <summary>The commands of the debugging guide, run in the guide's order against the sample with the failing-page test
/// plugin: each
/// answers what the guide says it answers, so a developer who follows the guide finds the cause of each
/// fault.</summary>
/// <remarks>
/// <para>
/// No test reads Markdown (owner rule): the guide and this class hold the same commands, and each pair carries a
/// <c>Sync:</c> line
/// at both ends. Sync: docs/guides/debugging.md (every command block names its test and step here).</para>
/// <para>The commands run as <c>sample run …</c> runs them: a command-line verb with origin cli, in this process, that
/// attaches to the
/// in-process sample through the instance record of its settings folder (the way a verb attaches to a running
/// instance). The headless
/// browser only opens the failing page, because a page fails only when a window renders it. Effect on the host:
/// contained (an
/// in-process host on a loopback port, a headless browser context, the run's own settings folder).</para>
/// </remarks>
// Slow by design: a browser, an in-process sample with test plugins, and a plugin call that waits for its bound.
[Category("Slow")]
public sealed class DebuggingGuideTests : JourneyTest
{
    #region Configuration

    /// <summary>
    /// The plugin call bound of the run: the guide's hang example answers after it.
    /// Sync: docs/guides/debugging.md, the start of
    /// the sample before § Steps (<c>--set "plugins.callTimeout=2 s"</c>) and § Steps, A command is refused or fails
    /// (<c>within 2 s</c>).</summary>
    private const string _CallTimeout = "plugins.callTimeout=2 s";

    /// <summary>The longest wait for a line the log file writes from its queue.</summary>
    private static readonly TimeSpan _LogWait = TimeSpan.FromSeconds(15);

    #endregion

    #region Card test

    [Test, Property("Card", "TEST-DOC-DEBUGGING")]
    public async Task GuideCommandsFindEachFault()
    {
        // The setup of the guide's worked examples: the sample with the test plugins and a short call bound, the
        // failing page open in
        // a window, so its fault card shows. Sync: docs/guides/debugging.md, the start of the sample before § Steps.
        TestPluginCopy plugins = UiSample.CopyTestPlugins("AgentTestPlugin");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set, "--set", _CallTimeout);
        await Shells.WaitSamplePluginStartedAsync(sample);
        await Page.SetViewportSizeAsync(1440, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        await Shells.Entry(Page, "faulty.page").ClickAsync();
        await Assertions.Expect(Shells.Host(Page).Locator("[data-test=page-fault]")).ToBeVisibleAsync();

        // A page fails: the Error of the page, then the log file named by the status and the exception in it.
        // Sync: docs/guides/debugging.md § Steps, A page fails (both commands).
        JsonElement errors = await _RunJsonAsync(sample, "A page fails", "run", "messages.list", "--param", "types=error", "--json");
        JsonElement pageError = errors.GetProperty("entries").EnumerateArray()
            .First(static entry => entry.GetProperty("source").GetString() == "Faulty Parts Plugin");
        JsonElement status = await _RunJsonAsync(sample, "A page fails", "run", "app.status", "--json");
        string logFile = status.GetProperty("fields").EnumerateArray()
            .First(static field => field.GetProperty("name").GetString() == "sampleLogFile").GetProperty("value").GetString() ?? string.Empty;
        string exceptionLine = await _LogLineAsync(logFile, static line => line.Contains("The faulty page failed on purpose.", StringComparison.Ordinal));

        // The diagnostic level: set and apply debug, see Debug lines, then set and apply warning again.
        // Sync: docs/guides/debugging.md § Steps, More detail: the diagnostic log level (all four commands).
        _ = await _RunJsonAsync(sample, "Diagnostic level", "run", "settings.set", "--param", "scope=application", "--param", "key=log.level",
            "--param", "value=debug", "--json");
        JsonElement applied = await _RunJsonAsync(sample, "Diagnostic level", "run", "settings.apply", "--param", "scope=application", "--json");
        string debugLine = await _LogLineAsync(logFile, static line => line.Contains(" Debug ", StringComparison.Ordinal));
        _ = await _RunJsonAsync(sample, "Diagnostic level", "run", "settings.set", "--param", "scope=application", "--param", "key=log.level",
            "--param", "value=warning", "--json");
        _ = await _RunJsonAsync(sample, "Diagnostic level", "run", "settings.apply", "--param", "scope=application", "--json");

        // A command is refused or fails: the hanging plugin command answers Failed at the bound; the command log keeps
        // the entry.
        // Sync: docs/guides/debugging.md § Steps, A command is refused or fails (both commands).
        ProcessResult hang = await _RunAsync(sample, "run", "faulty.hang");
        JsonElement log = await _RunJsonAsync(sample, "Command fails", "run", "commands.log", "--param", "pageSize=20", "--json");
        JsonElement[] entries = [.. log.GetProperty("entries").EnumerateArray()];
        JsonElement hangEntry = entries.First(static entry => entry.GetProperty("name").GetString() == "faulty.hang");

        // Replay: the two newest changing commands that ended ok (the reset of the level) as journal lines, replayed.
        // Sync: docs/guides/debugging.md § Steps, Replay what happened (the journal lines and the command).
        JsonElement[] lastTwo = [.. entries.Where(static entry => entry.GetProperty("outcome").GetString() == "ok"
            && entry.GetProperty("name").GetString() is "settings.set" or "settings.apply").Take(2).Reverse()];
        string journal = Path.Combine(sample.SettingsPath, "replay.jsonl");
        await File.WriteAllLinesAsync(journal, lastTwo.Select(_JournalLine));
        JsonElement replay = await _RunJsonAsync(sample, "Replay", "run", "journal.replay", "--param", "path=" + journal, "--json");

        // A popup waits, and what the window shows: the UI state names the open page.
        // Sync: docs/guides/debugging.md § Steps, A popup waits (ui.state).
        JsonElement state = await _RunJsonAsync(sample, "UI state", "run", "ui.state", "--json");

        // A plugin fails to load, start, or answer: the plugin list with the state, the reason, and the fault count.
        // Sync: docs/guides/debugging.md § Steps, A plugin fails to load, start, or answer.
        JsonElement pluginList = await _RunJsonAsync(sample, "Plugin faults", "run", "plugins.list", "--json");
        JsonElement faulty = pluginList.GetProperty("entries").EnumerateArray()
            .First(static row => row.GetProperty("uiName").GetString() == "Faulty Parts Plugin");

        await Assert.That(pageError.GetProperty("text").GetString()).IsEqualTo("Page faulty.page failed to show: The faulty page failed on purpose.");
        await Assert.That(pageError.GetProperty("exceptionText").GetString()).Contains("InvalidOperationException: The faulty page failed on purpose.");
        await Assert.That(logFile).StartsWith(Path.Combine(sample.SettingsPath, "logs") + Path.DirectorySeparatorChar);
        await Assert.That(exceptionLine).Contains(" Error Faulty Parts Plugin: Page faulty.page failed to show:");
        await Assert.That(exceptionLine).Contains("System.InvalidOperationException");
        await Assert.That(applied.GetProperty("applied").EnumerateArray().Select(static key => key.GetString())).Contains("log.level")
            .Because(applied.GetRawText());
        await Assert.That(debugLine).Contains(" Debug Microsoft.");
        await Assert.That(hang.ExitCode).IsEqualTo(1);
        await Assert.That(hang.Error.Trim()).IsEqualTo("Failed: faulty.hang did not answer within 2 s: Faulty Parts Plugin may be stuck");
        await Assert.That(hangEntry.GetProperty("origin").GetString()).IsEqualTo("cli");
        await Assert.That(hangEntry.GetProperty("outcome").GetString()).IsEqualTo("failed");
        await Assert.That(hangEntry.GetProperty("error").GetString()).IsEqualTo("failed");
        await Assert.That(lastTwo.Select(static entry => entry.GetProperty("name").GetString() ?? string.Empty))
            .IsEquivalentTo(["settings.set", "settings.apply"], CollectionOrdering.Matching);
        await Assert.That(replay.GetProperty("replayed").GetInt32()).IsEqualTo(2).Because(replay.GetRawText());
        await Assert.That(replay.GetProperty("total").GetInt32()).IsEqualTo(2);
        await Assert.That(replay.GetProperty("stoppedAtLine").ValueKind).IsEqualTo(JsonValueKind.Null);
        await Assert.That(state.GetProperty("parts").GetProperty("ui.page").GetProperty("value").GetProperty("id").GetString()).IsEqualTo(
            "faulty.page");
        await Assert.That(faulty.GetProperty("state").GetString()).IsEqualTo("loaded");
        await Assert.That(faulty.GetProperty("faults").GetInt32()).IsEqualTo(1);
    }

    #endregion

    #region Guide commands outside the card

    /// <summary>The second command of the guide's step "A popup waits": a popup that an agent opened on a page nobody
    /// shows is listed by
    /// <c>ui.state</c> with its page and closed by <c>ui.popup.cancel</c>.</summary>
    /// <returns>A task.</returns>
    /// <remarks>The card names <c>ui.state</c> only; the guide also shows the cancel, so this test runs it. Opening the
    /// popup is the
    /// test's setup, not a guide command.</remarks>
    [Test]
    public async Task PopupThatWaitsIsListedAndCancelled()
    {
        // Setup: the popup's untyped parameters object goes in a parameters file (a --param value of an untyped member
        // stays text).
        await using UiSample sample = await Shells.StartAcceptedAsync();
        string open = Path.Combine(sample.SettingsPath, "popup-open.json");
        await File.WriteAllTextAsync(open, "{\"type\":\"sample.rename\",\"parameters\":{\"name\":\"A\"},\"page\":\"counter\"}");
        JsonElement opened = await _RunJsonAsync(sample, "A popup waits", "run", "ui.popup.open", "--params-file", open, "--json");
        long id = opened.GetProperty("id").GetInt64();

        // Sync: docs/guides/debugging.md § Steps, A popup waits (both commands).
        JsonElement waiting = await _RunJsonAsync(sample, "A popup waits", "run", "ui.state", "--json");
        _ = await _RunJsonAsync(sample, "A popup waits", "run", "ui.popup.cancel", "--param", Invariant($"id={id}"), "--json");
        JsonElement after = await _RunJsonAsync(sample, "A popup waits", "run", "ui.state", "--json");

        JsonElement listed = _Stack(waiting).Single();
        await Assert.That(listed.GetProperty("id").GetInt64()).IsEqualTo(id);
        await Assert.That(listed.GetProperty("typeId").GetString()).IsEqualTo("sample.rename");
        await Assert.That(listed.GetProperty("page").GetString()).IsEqualTo("counter");
        await Assert.That(_Stack(after).Length).IsEqualTo(0);
    }

    /// <summary>The popup stack of a <c>ui.state</c> answer.</summary>
    /// <param name="state">The answer.</param>
    /// <returns>The open popups, bottom first.</returns>
    private static JsonElement[] _Stack(JsonElement state) =>
        [.. state.GetProperty("parts").GetProperty("ui.popups").GetProperty("value").GetProperty("stack").EnumerateArray()];

    #endregion

    #region Command line in process

    /// <summary>Runs one command-line verb of the sample in this process, as <c>sample …</c> runs it: on the run's
    /// settings folder, so it
    /// attaches to the in-process sample.</summary>
    /// <param name="sample">The running sample.</param>
    /// <param name="arguments">The verb and its options, without <c>--settings-path</c>.</param>
    /// <returns>The exit code, standard output, and standard error.</returns>
    /// <remarks>Why not the sample's executable: the default run starts no application process where the subject is not
    /// the process; the
    /// verb's attach logic is the same in process.
    /// Sync: NetworkInspector.BaseApp.Tests/Helpers/InProcessVerb.cs (the same composition).
    /// </remarks>
    private static async Task<ProcessResult> _RunAsync(UiSample sample, params string[] arguments)
    {
        BaseApplicationBuilder builder = BaseApplication.CreateBuilder([.. arguments, "--settings-path", sample.SettingsPath],
            SampleApplication.CreateIdentity());
        SampleApplication.Configure(builder);
        builder.Core.ApplicationInventory = static () => typeof(SampleApplication).Assembly.GetManifestResourceStream(
            LicenseInventory.ResourceName);
        BaseApp app = builder.Build();
        StringWriter output = new();
        StringWriter error = new();
        HostSeams seams = new(output, error, TextReader.Null, new NoBrowser(), TimeProvider.System, OwnsProcess: false,
            PortOverride: 0,
            IPAddress.Loopback, Started: null);
        int exit = await app.RunAsync(seams, CancellationToken.None);
        return new ProcessResult(exit, output.ToString(), error.ToString());
    }

    /// <summary>Runs one verb that must succeed and parses its one JSON line (<c>--json</c>).</summary>
    /// <param name="sample">The running sample.</param>
    /// <param name="step">The guide step the command belongs to: a failure names it.</param>
    /// <param name="arguments">The verb and its options.</param>
    /// <returns>The answer, detached from its document.</returns>
    /// <exception cref="InvalidOperationException">The verb did not exit with 0; the message names the step, the
    /// command, and its
    /// standard error.</exception>
    private static async Task<JsonElement> _RunJsonAsync(UiSample sample, string step, params string[] arguments)
    {
        ProcessResult result = await _RunAsync(sample, arguments);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException(Invariant(
                $"Guide step '{step}': '{string.Join(' ', arguments)}' exited {result.ExitCode}: {result.Error}"));
        }

        using JsonDocument answer = JsonDocument.Parse(result.Output);
        return answer.RootElement.Clone();
    }

    /// <summary>A browser launcher that opens nothing: a verb never opens a browser, and a test must not.</summary>
    private sealed class NoBrowser : IBrowserLauncher
    {
        /// <inheritdoc/>
        public bool TryOpen(Uri address, [NotNullWhen(false)] out string? problem)
        {
            problem = "The tests open no browser.";
            return false;
        }
    }

    #endregion

    #region Files

    /// <summary>The first line of the log file that matches, once the log's writer has written it; bounded by
    /// <see cref="_LogWait"/>.</summary>
    /// <param name="path">The log file.</param>
    /// <param name="match">The line test.</param>
    /// <returns>The line.</returns>
    /// <exception cref="TimeoutException">No line matched within the bound; the message names the file.</exception>
    /// <remarks>Polls: the log writes from a queue on its own task and offers no event to a reader of the file. Reads
    /// line by line with
    /// sharing, because the application keeps the file open.</remarks>
    private static async Task<string> _LogLineAsync(string path, Func<string, bool> match)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (true)
        {
            if (File.Exists(path))
            {
                using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare
                    .Delete);
                using StreamReader reader = new(stream, Encoding.UTF8);
                while (await reader.ReadLineAsync() is { } line)
                {
                    if (match(line))
                    {
                        return line;
                    }
                }
            }

            if (watch.Elapsed > _LogWait)
            {
                throw new TimeoutException(Invariant($"No matching line in the log file '{path}' within {_LogWait.TotalSeconds} s."));
            }

            // A short wait for the log's writer task.
            await Task.Delay(50);
        }
    }

    /// <summary>One journal line from one entry of <c>commands.log</c>: its time, origin, target, and name, no
    /// confirmation, and its
    /// logged parameters as the object <c>parameters</c>.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The line, compact JSON.</returns>
    /// <remarks>
    /// Sync: docs/guides/debugging.md § Steps, Replay what happened (the line form); <c>CommandJournal.FormatLine</c>
    /// of
    /// NetworkInspector.BaseApp.Core (the members a replay reads).</remarks>
    private static string _JournalLine(JsonElement entry)
    {
        JsonObject line = new()
        {
            ["time"] = entry.GetProperty("time").GetString(),
            ["origin"] = entry.GetProperty("origin").GetString(),
            ["target"] = entry.GetProperty("target").GetString(),
            ["name"] = entry.GetProperty("name").GetString(),
            ["confirm"] = false,
            ["parameters"] = JsonNode.Parse(entry.GetProperty("parametersJson").GetString() ?? "{}"),
        };
        return line.ToJsonString();
    }

    #endregion
}
