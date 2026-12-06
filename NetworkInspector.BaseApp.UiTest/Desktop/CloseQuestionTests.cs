// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using HttpClientTransport = ModelContextProtocol.Client.HttpClientTransport;
using HttpClientTransportOptions = ModelContextProtocol.Client.HttpClientTransportOptions;
using HttpTransportMode = ModelContextProtocol.Client.HttpTransportMode;
using Implementation = ModelContextProtocol.Protocol.Implementation;
using McpClient = ModelContextProtocol.Client.McpClient;
using McpClientOptions = ModelContextProtocol.Client.McpClientOptions;
using SettingsJourneys = NetworkInspector.BaseApp.UiTest.Settings.SettingsJourneys;

namespace NetworkInspector.BaseApp.UiTest.Desktop;

/// <summary>The close question of the desktop main window names what closing affects: one section per kind with its
/// count in words and
/// its consequence, the unapplied edits per Settings tab with a review button each, and the list of what is kept for
/// the next start;
/// with nothing affected it says so and still lists what is kept.</summary>
/// <remarks>Host effect: contained. The sample runs in this process with the recording desktop shell (no window); the
/// browser is
/// headless; the second window is a page of a second browser context; the agent is an MCP client on loopback.
/// Sync: the hooks of the
/// close question popup (<c>data-popup-type=base.closeQuestion</c>; <c>data-test=close-section</c> with
/// <c>data-kind</c>;
/// <c>close-lost</c> rows with <c>close-review</c>; <c>close-saved</c>; <c>confirm-ok</c>, <c>confirm-cancel</c>), the
/// same state over
/// REST in <c>CloseReportTests</c> of NetworkInspector.BaseApp.Tests, and the hooks of the Settings page
/// (<c>.ni-tab[data-scope]</c>,
/// the setting rows of <see cref="SettingsJourneys"/>).</remarks>
[Category("Slow")] // Slow by design: a browser, a second browser context, and an in-process sample per test.
public sealed class CloseQuestionTests : JourneyTest
{
    #region Hooks

    /// <summary>The User-Agent the agent states; the agents section names it.</summary>
    private const string _AgentName = "close-question-agent/1.0";

    /// <summary>The close question popup.</summary>
    /// <returns>The locator.</returns>
    private ILocator _Question() => Page.Locator("[data-popup-type='base.closeQuestion']");

    /// <summary>The section of one kind in the close question.</summary>
    /// <param name="question">The question.</param>
    /// <param name="kind">The kind, for example <c>jobs</c>.</param>
    /// <returns>The locator.</returns>
    private static ILocator _Section(ILocator question, string kind) => question.Locator(Invariant($"[data-test=close-section][data-kind='{kind}']"));

    /// <summary>A pattern that ignores case, in the browser too.</summary>
    /// <param name="pattern">The pattern.</param>
    /// <returns>The expression.</returns>
    /// <remarks>The pattern is wrapped in a scoped modifier group <c>(?i:…)</c>, which .NET and the browser's matcher
    /// both read: the
    /// browser-side text matcher of Playwright drops the <c>i</c> flag of <see cref="RegexOptions.IgnoreCase"/> when
    /// the assertion sets
    /// no <c>IgnoreCase</c> option of its own.</remarks>
    private static Regex _Words(string pattern) => new(Invariant($"(?i:{pattern})"), RegexOptions.IgnoreCase);

    #endregion

    #region Setup

    /// <summary>Starts the sample in desktop mode with a recording shell, opens the shell's start address, and waits
    /// until the sample's
    /// own plugin finished its start (its warm-up job ended).</summary>
    /// <param name="shell">The shell.</param>
    /// <returns>The sample.</returns>
    private async Task<UiSample> _StartDesktopAsync(RecordingDesktopShell shell)
    {
        UiSample sample = await UiSample.StartDesktopAsync(shell);
        await sample.AcceptLicensesAsync();
        await Shells.WaitSamplePluginStartedAsync(sample);
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, (await shell.Started).AbsoluteUri);
        return sample;
    }

    /// <summary>Connects an MCP client to <c>/mcp</c> of the sample over its own HTTP client, which states
    /// <see cref="_AgentName"/>.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="http">The HTTP client; the caller disposes it after the MCP client.</param>
    /// <returns>The connected client; the caller disposes it.</returns>
    private static async Task<McpClient> _ConnectAgentAsync(UiSample sample, HttpClient http)
    {
        Dictionary<string, string> headers = new(StringComparer.Ordinal);
        if (sample.Token is { } token)
        {
            headers["Authorization"] = "Bearer " + token;
        }

        HttpClientTransportOptions options = new()
        {
            Endpoint = new Uri(sample.Root, "mcp"),
            TransportMode = HttpTransportMode.StreamableHttp,
            Name = "close-question-agent",
            AdditionalHeaders = headers,
        };
        HttpClientTransport transport = new(options, http, loggerFactory: null, ownsHttpClient: false);
        // The initialize call is the agent's first request: from then on the run lists it.
        return await McpClient.CreateAsync(transport,
            new McpClientOptions { ClientInfo = new Implementation { Name = "close-question-agent", Version = "1.0" } });
    }

    /// <summary>An HTTP client with one connection of its own that states <see cref="_AgentName"/>.</summary>
    /// <returns>The client; the caller disposes it.</returns>
    private static HttpClient _AgentHttp()
    {
        HttpClient http = new(new SocketsHttpHandler { MaxConnectionsPerServer = 1 }) { Timeout = TimeSpan.FromSeconds(
            60) };
        _ = http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", _AgentName);
        return http;
    }

    /// <summary>Opens the root of the sample in a new page of <paramref name="context"/>, interactive: a second window
    /// of the run.</summary>
    /// <param name="context">The second browser context; the caller owns it.</param>
    /// <param name="sample">The sample.</param>
    /// <returns>A task.</returns>
    private static async Task _OpenSecondWindowAsync(IBrowserContext context, UiSample sample) =>
        await OpenInteractiveAsync(await context.NewPageAsync(), sample.Root.AbsoluteUri);

    /// <summary>Starts the count job for counter 1 (it counts until it is cancelled).</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>A task.</returns>
    private static async Task _StartCountJobAsync(UiSample sample) =>
        _ = await Shells.RunAsync(sample, "sample.job.count", "{\"to\":0,\"stepMilliseconds\":100,\"counter\":1}");

    #endregion

    [Test, Property("Card", "TEST-APP-CLOSE-QUESTION")]
    public async Task QuestionNamesEachKindWithCountAndConsequenceAndTheSavedList()
    {
        // The count job for counter 1, a second window, and one agent over MCP; the sample's own close line is always
        // there.
        RecordingDesktopShell shell = new();
        await using UiSample sample = await _StartDesktopAsync(shell);
        await _StartCountJobAsync(sample);
        await using IBrowserContext second = await Browser.NewContextAsync();
        await _OpenSecondWindowAsync(second, sample);
        using HttpClient http = _AgentHttp();
        await using McpClient agent = await _ConnectAgentAsync(sample, http);

        // The harness's own REST connection is an agent too: closed, the agent is the MCP client alone. The server
        // drops the closed
        // connection a moment later: the status bar counts the MCP client alone once it did.
        sample.CloseConnections();
        await Assertions.Expect(Page.Locator("[data-status='base.agents']")).ToHaveTextAsync("1 agent");
        Task<bool> asked = shell.AskToCloseAsync().AsTask();
        ILocator question = _Question();
        await Assertions.Expect(question).ToBeVisibleAsync();

        // A section per kind with its count in words (singular here) and its consequence.
        ILocator jobs = _Section(question, "jobs");
        await Assertions.Expect(jobs).ToContainTextAsync(_Words(@"\b1 running job\b"));
        await Assertions.Expect(jobs).ToContainTextAsync("Count to 0");
        await Assertions.Expect(jobs).ToContainTextAsync("Front door");
        await Assertions.Expect(jobs).ToContainTextAsync(_Words("cancel"));
        ILocator agents = _Section(question, "agents");
        await Assertions.Expect(agents).ToContainTextAsync(_Words(@"\b1 agent\b"));
        await Assertions.Expect(agents).ToContainTextAsync(_AgentName);
        await Assertions.Expect(agents).ToContainTextAsync(_Words(@"connection[^.]*clos"));
        await Assertions.Expect(_Section(question, "windows")).ToContainTextAsync(_Words(@"\b1 other window\b"));
        ILocator sampleLine = question.Locator("[data-test=close-section]", new() { HasText = "Sample Application" });
        await Assertions.Expect(sampleLine).ToContainTextAsync(_Words(@"The counter value \d+ is not kept"));

        // What is saved and restored at the next start.
        ILocator saved = question.Locator("[data-test=close-saved]");
        foreach (string kept in (string[])["open page", "dashboard layout", "details panel", "applied settings", "appearance"])
        {
            await Assertions.Expect(saved).ToContainTextAsync(_Words(kept));
        }

        // The user confirms: the run ends with 0.
        await question.Locator("[data-test=confirm-ok]").ClickAsync();
        int code = await sample.WaitForExitAsync(TimeSpan.FromSeconds(30));

        await Assert.That(await asked.WaitAsync(TimeSpan.FromSeconds(10))).IsTrue();
        await Assert.That(code).IsEqualTo(0);
    }

    [Test, Property("Card", "TEST-APP-CLOSE-QUESTION-LOST")]
    public async Task LostEditsShowPerTabAndReviewKeepsTheRunAndOpensTheTab()
    {
        // The state of the full question, plus unapplied edits: one on the tab of counter 1, two on Profile (set
        // without apply).
        RecordingDesktopShell shell = new();
        await using UiSample sample = await _StartDesktopAsync(shell);
        await _StartCountJobAsync(sample);
        await using IBrowserContext second = await Browser.NewContextAsync();
        await _OpenSecondWindowAsync(second, sample);
        using HttpClient http = _AgentHttp();
        await using McpClient agent = await _ConnectAgentAsync(sample, http);
        _ = await Shells.RunAsync(sample, "settings.set", "{\"scope\":\"counter:1\",\"key\":\"sample.counter.step\",\"value\":\"7\"}");
        _ = await Shells.RunAsync(sample, "settings.set", "{\"scope\":\"profile\",\"key\":\"ui.theme\",\"value\":\"light\"}");
        _ = await Shells.RunAsync(sample, "settings.set", "{\"scope\":\"profile\",\"key\":\"ui.scale\",\"value\":\"120\"}");
        sample.CloseConnections();
        Task<bool> asked = shell.AskToCloseAsync().AsTask();
        ILocator question = _Question();
        await Assertions.Expect(question).ToBeVisibleAsync();

        // The section "would be lost": one line per tab with its count (singular and plural) and a review button each.
        await Assertions.Expect(question).ToContainTextAsync(_Words("would be lost"));
        ILocator lost = question.Locator("[data-test=close-lost]");
        await Assertions.Expect(lost).ToHaveCountAsync(2);
        ILocator counterRow = lost.Filter(new() { HasText = "Front door" });
        ILocator profileRow = lost.Filter(new() { HasText = "Profile" });
        await Assertions.Expect(counterRow).ToContainTextAsync(_Words(@"\bedit\b"));
        await Assertions.Expect(profileRow).ToContainTextAsync(_Words(@"\b2\b.*\bedits\b"));
        await Assertions.Expect(counterRow.Locator("[data-test=close-review]")).ToHaveCountAsync(1);
        await Assertions.Expect(profileRow.Locator("[data-test=close-review]")).ToHaveCountAsync(1);

        // The review button of counter 1: the question closes, the run keeps running, Settings opens on that tab with
        // the edit in view.
        await counterRow.Locator("[data-test=close-review]").ClickAsync();
        await Assertions.Expect(question).ToHaveCountAsync(0);
        bool closed = await asked.WaitAsync(TimeSpan.FromSeconds(10));
        await Shells.ExpectShownAsync(Page, "settings");
        await Assertions.Expect(Page.Locator(".ni-tab[data-scope='counter:1']")).ToHaveAttributeAsync("aria-selected", "true");
        ILocator step = SettingsJourneys.Row(Page, "sample.counter.step");
        await Assertions.Expect(step).ToBeInViewportAsync();
        await Assertions.Expect(step.Locator("[data-test=state-chip]")).ToHaveTextAsync("edited");

        await Assert.That(closed).IsFalse();
        await Assert.That(sample.Run.IsCompleted).IsFalse();
    }

    [Test, Property("Card", "TEST-APP-CLOSE-QUESTION-NOTHING")]
    public async Task NothingAffectedSaysSoAndStillListsTheSaved()
    {
        RecordingDesktopShell shell = new();
        await using UiSample sample = await _StartDesktopAsync(shell);

        // No job (the warm-up ended), no agent (the harness's connection closed), no other window, no unapplied edit,
        // and no close line:
        // the sample's own plugin raised the counter during its start, and a counter at 0 loses nothing.
        // The server drops the closed connection a moment later: the status bar shows no agents item once it did.
        _ = await Shells.RunAsync(sample, "sample.counter.reset", "{}");
        sample.CloseConnections();
        await Assertions.Expect(Page.Locator("[data-status='base.agents']")).ToHaveCountAsync(0);
        _ = shell.AskToCloseAsync().AsTask();
        ILocator question = _Question();
        await Assertions.Expect(question).ToBeVisibleAsync();

        await Assertions.Expect(question).ToContainTextAsync("Nothing else is affected.");
        await Assertions.Expect(question.Locator("[data-test=close-section]")).ToHaveCountAsync(0);
        await Assertions.Expect(question.Locator("[data-test=close-lost]")).ToHaveCountAsync(0);
        await Assertions.Expect(question).Not.ToContainTextAsync(_Words("would be lost"));
        ILocator saved = question.Locator("[data-test=close-saved]");
        foreach (string kept in (string[])["open page", "dashboard layout", "details panel", "applied settings", "appearance"])
        {
            await Assertions.Expect(saved).ToContainTextAsync(_Words(kept));
        }
    }
}
