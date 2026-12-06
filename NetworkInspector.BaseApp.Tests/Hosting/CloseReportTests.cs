// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Hosting;

/// <summary>What an agent learns from the dry run of <c>app.exit</c> over REST: the sections of what closing affects
/// with counts and
/// consequences, the unapplied edits per Settings tab, and the list of what is kept for the next start; a throwing
/// close line of a
/// plugin is left out with one Error.</summary>
/// <remarks>Host effect: contained. The sample runs in this process on a loopback port with a fresh settings folder;
/// the test plugin
/// folder is a fresh copy; no window, no browser.
/// Sync: the answer members of <c>AppExitResult</c> (<c>sections</c> with <c>kind</c>,
/// <c>count</c>, <c>title</c>, <c>consequence</c>, <c>items</c>; <c>lost</c> with <c>tab</c>, <c>tabName</c>,
/// <c>count</c>,
/// <c>firstKey</c>; <c>saved</c>), the close question journeys of <c>CloseQuestionTests</c> (the same state on the
/// page), and the test
/// plugin <c>testplugins.throwingclose</c> (Throwing Close Plugin) of Sample.Application.TestPlugins.</remarks>
[Category("Slow")] // Slow by design: starts the web host in process with a plugin folder.
public sealed class CloseReportTests
{
    #region Answer reads

    /// <summary>The User-Agent the agent states; the agents section names it.</summary>
    private const string _AgentName = "close-report-agent/1.0";

    /// <summary>The message source of the throwing test plugin (<c>plugin {UiName}</c>).</summary>
    private const string _ThrowingSource = "plugin Throwing Close Plugin";

    /// <summary>The members of an array property of the result, or null when the result has no such array.</summary>
    /// <param name="result">The <c>result</c> element of the answer.</param>
    /// <param name="name">The property name, for example <c>sections</c>.</param>
    /// <returns>The elements, or null.</returns>
    private static JsonElement[]? _Array(JsonElement result, string name) =>
        result.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Array
            ? [.. value.EnumerateArray().Select(static element => element.Clone())]
            : null;

    /// <summary>The text of a string property, or an empty text when it is missing.</summary>
    /// <param name="element">The element.</param>
    /// <param name="name">The property name.</param>
    /// <returns>The text.</returns>
    private static string _Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
                ?? string.Empty
            : string.Empty;

    /// <summary>The number of a property, or -1 when it is missing.</summary>
    /// <param name="element">The element.</param>
    /// <param name="name">The property name.</param>
    /// <returns>The number.</returns>
    private static int _Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number
            ? value.GetInt32()
            : -1;

    /// <summary>The texts of the <c>items</c> of a section.</summary>
    /// <param name="section">The section.</param>
    /// <returns>The texts; empty when the section has none.</returns>
    private static string[] _Items(JsonElement section) => _Array(section, "items") is { } items
        ? [.. items.Select(static item => item.GetString() ?? string.Empty)]
        : [];

    #endregion

    #region State of the lost-edits question

    /// <summary>Starts the sample with the test plugin folder and builds the state of the close question with lost
    /// edits: the count job
    /// for counter 1, two open windows, one unapplied edit on the tab of counter 1 and two on Profile, and the throwing
    /// close line
    /// armed. Every step runs in process as the person, so the harness adds no agent connection.</summary>
    /// <returns>The running sample.</returns>
    private static async Task<InProcessSample> _StartLostStateAsync()
    {
        TestPluginCopy plugins = RunningSample.CopyTestPlugins("AgentTestPlugin");
        InProcessSample sample = await InProcessSample.StartAsync(null, null, null, "--set", plugins.Set);
        await sample.AcceptLicensesAsync();

        // The sample's own plugin runs a warm-up job at its start: it ends first, so the one running job is the count
        // job.
        await sample.WaitJobsEndedAsync();
        (await AgentHttp.InProcessAsync(sample, "sample.job.count", "{\"to\":0,\"stepMilliseconds\":100,\"counter\":1}")).Dispose();

        // Two windows: the main window and a second one (an agent's call counts every window).
        WebRegistrations web = sample.App.Services.GetRequiredService<WebRegistrations>();
        web.Windows.Opened();
        web.Windows.Opened();

        // Unapplied edits: set without apply.
        (await AgentHttp.InProcessAsync(sample, "settings.set", "{\"scope\":\"counter:1\",\"key\":\"sample.counter.step\",\"value\":\"7\"}")).Dispose();
        (await AgentHttp.InProcessAsync(sample, "settings.set", "{\"scope\":\"profile\",\"key\":\"ui.theme\",\"value\":\"light\"}")).Dispose();
        (await AgentHttp.InProcessAsync(sample, "settings.set", "{\"scope\":\"profile\",\"key\":\"ui.scale\",\"value\":\"120\"}")).Dispose();

        // The plugin's close line throws from now on.
        (await AgentHttp.InProcessAsync(sample, "testplugins.throwingclose.arm")).Dispose();
        return sample;
    }

    #endregion

    [Test, Property("Card", "TEST-APP-CLOSE-QUESTION-AGENT")]
    public async Task DryRunOverRestNamesSectionsLostEditsAndSavedAndKeepsRunning()
    {
        await using InProcessSample sample = await _StartLostStateAsync();

        // One agent: an MCP client whose single connection also carries the REST call, so the agent list holds exactly
        // this client.
        using HttpClient agent = AgentHttp.Client(sample, _AgentName);
        await using McpClient mcp = await McpHttp.ConnectAsync(sample, "close-report-agent", agent);
        _ = await mcp.ListToolsAsync();
        using StringContent content = new("{}", Encoding.UTF8, "application/json");
        using HttpResponseMessage response = await agent.PostAsync(new Uri("/api/commands/app.exit?dryRun=true", UriKind.Relative), content);
        using JsonDocument answer = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        JsonElement result = answer.RootElement.GetProperty("result");
        using JsonDocument messages = await AgentHttp.InProcessAsync(sample, "messages.list", "{\"pageSize\":1000}");
        int pluginErrors = messages.RootElement.GetProperty("entries").EnumerateArray()
            .Count(static entry => entry.GetProperty("type").GetString() == "error" && entry.GetProperty("source").GetString()
                == _ThrowingSource);
        JsonElement[]? sectionsOrNull = _Array(result, "sections");
        JsonElement[]? lostOrNull = _Array(result, "lost");
        JsonElement[]? savedOrNull = _Array(result, "saved");
        string raw = result.GetRawText();

        // The answer of a dry run; the run keeps running.
        await Assert.That((int)response.StatusCode).IsEqualTo(200);
        await Assert.That(result.GetProperty("exiting").GetBoolean()).IsFalse();
        await Assert.That(sample.Run.IsCompleted).IsFalse();

        // The sections in the order jobs, agents, windows, then the close-line groups; the throwing plugin's line is
        // left out.
        await Assert.That(sectionsOrNull).IsNotNull().Because(raw);
        JsonElement[] sections = sectionsOrNull ?? [];
        string[] kinds = [.. sections.Select(static section => _Text(section, "kind"))];
        await Assert.That(kinds.Take(3)).IsEquivalentTo(["jobs", "agents", "windows"], CollectionOrdering.Matching).Because(raw);
        await Assert.That(sections.Length).IsEqualTo(4).Because(raw);
        JsonElement jobs = sections[0];
        JsonElement agents = sections[1];
        JsonElement windows = sections[2];
        JsonElement sampleLine = sections[3];
        await Assert.That(_Number(jobs, "count")).IsEqualTo(1);
        await Assert.That(_Text(jobs, "title")).IsEqualTo("1 running job");
        await Assert.That(_Text(jobs, "consequence")).Contains("cancel", StringComparison.OrdinalIgnoreCase);
        await Assert.That(_Items(jobs).Length).IsEqualTo(1);
        await Assert.That(_Items(jobs)[0]).Contains("Count to 0").And.Contains("Front door");
        await Assert.That(_Number(agents, "count")).IsEqualTo(1);
        await Assert.That(_Text(agents, "title")).IsEqualTo("1 agent");
        await Assert.That(_Text(agents, "consequence")).Matches(new Regex("connection[^.]*clos", RegexOptions.IgnoreCase));
        await Assert.That(_Items(agents)).IsEquivalentTo([_AgentName]);
        await Assert.That(_Number(windows, "count")).IsEqualTo(2);
        await Assert.That(_Text(sampleLine, "title")).IsEqualTo("Sample Application");
        await Assert.That(_Number(sampleLine, "count")).IsEqualTo(1);
        await Assert.That(_Text(sampleLine, "consequence")).StartsWith("The counter value").And.EndsWith("is not kept");
        await Assert.That(pluginErrors).IsEqualTo(1);

        // The unapplied edits per tab: counter 1 with one, Profile with two.
        await Assert.That(lostOrNull).IsNotNull().Because(raw);
        JsonElement[] lost = lostOrNull ?? [];
        JsonElement[] counterTab = [.. lost.Where(static entry => _Text(entry, "tab") == "counter:1")];
        JsonElement[] profileTab = [.. lost.Where(static entry => _Text(entry, "tab") == "profile")];
        await Assert.That(lost.Length).IsEqualTo(2).Because(raw);
        await Assert.That(counterTab.Length).IsEqualTo(1).Because(raw);
        await Assert.That(profileTab.Length).IsEqualTo(1).Because(raw);
        await Assert.That(_Number(counterTab[0], "count")).IsEqualTo(1);
        await Assert.That(_Text(counterTab[0], "tabName")).Contains("Front door");
        await Assert.That(_Text(counterTab[0], "firstKey")).IsEqualTo("sample.counter.step");
        await Assert.That(_Number(profileTab[0], "count")).IsEqualTo(2);
        await Assert.That(_Text(profileTab[0], "tabName")).IsEqualTo("Profile");
        await Assert.That((string[])["ui.theme", "ui.scale"]).Contains(_Text(profileTab[0], "firstKey"));

        // What is kept and restored at the next start.
        await Assert.That(savedOrNull).IsNotNull().Because(raw);
        JsonElement[] saved = savedOrNull ?? [];
        string savedText = string.Join(" | ", saved.Select(static item => item.GetString() ?? string.Empty));
        foreach (string kept in (string[])["open page", "dashboard layout", "details panel", "applied settings", "appearance"])
        {
            await Assert.That(savedText).Contains(kept, StringComparison.OrdinalIgnoreCase);
        }
    }
}
