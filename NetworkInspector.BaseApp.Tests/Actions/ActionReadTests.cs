// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Actions;

/// <summary><c>actions.list</c> on every agent surface: REST, MCP, and the command line give the same rows in the same
/// order; an
/// unknown kind is <c>NotFound</c> naming it; without a kind every action is listed, page by page; the command of a row
/// runs.</summary>
/// <remarks>Host effect: contained. The sample and its plugin run in process on a loopback port the system picks; the
/// command line runs
/// as an in-process verb that attaches to it with the printed token.</remarks>
[Category(
    "Slow")] // Slow by design: starts the web host in process, loads a plugin, and runs command-line verbs against it.
public sealed class ActionReadTests
{
    #region Helpers

    /// <summary>One row as the test compares it.</summary>
    /// <param name="Id">The action id.</param>
    /// <param name="Label">The English label.</param>
    /// <param name="Tooltip">The English tooltip.</param>
    /// <param name="Command">The command name.</param>
    /// <param name="Owner">The owner.</param>
    private sealed record Row(string? Id, string? Label, string? Tooltip, string? Command, string? Owner);

    /// <summary>The rows of a result of <c>actions.list</c>.</summary>
    /// <param name="result">The result.</param>
    /// <returns>The rows in their order.</returns>
    private static Row[] _Rows(JsonElement result) => [.. result.GetProperty("entries").EnumerateArray().Select(static row =>
        new Row(
        row.GetProperty("id").GetString(), row.GetProperty("label").GetString(), row.GetProperty("tooltip").GetString(),
        row.GetProperty("command").GetString(), row.GetProperty("owner").GetString()))];

    /// <summary>Starts the sample with the access token on, and accepts the licenses; the sample plugin loads from the
    /// sample's own
    /// plugin folder in the build output.</summary>
    /// <returns>The running sample.</returns>
    private static async Task<InProcessSample> _StartAsync()
    {
        InProcessSample sample = await InProcessSample.StartAsync(arguments: ["--set", "access.requireToken=true"]);
        sample.Token = sample.PrintedToken();
        await sample.AcceptLicensesAsync();
        return sample;
    }

    #endregion

    [Test]
    [Property("Card", "TEST-ACTION-READ")]
    public async Task EverySurfaceListsTheSameCounterActionsAndTheirCommandRuns()
    {
        await using InProcessSample sample = await _StartAsync();
        await using McpClient mcp = await McpHttp.ConnectAsync(sample);
        Row[] expected =
        [
            new("sample.counter.reset", "Reset to 0", "Reset this counter to 0", "sample.counter.reset", "Sample Application"),
            new("sample.plugin.greet", "Say hello to this counter", "Greets this counter in Messages", "sampleplugin.greet", "Sample plugin"),
        ];

        // The same read on REST, MCP, and the command line.
        using JsonDocument rest = (await sample.SendAsync(HttpMethod.Post, "/api/commands/actions.list", "{\"kind\":\"counter\"}")).Json();
        using JsonDocument overMcp = JsonDocument.Parse(McpHttp.Json(await McpHttp.RunAsync(mcp, "actions.list", "{\"kind\":\"counter\"}")));
        ProcessResult onCli = await InProcessVerb.RunAsync(sample.SettingsPath, new StringReader(sample.Token + "\n"), "run",
            "actions.list",
            "--param", "kind=counter", "--json", "--token-stdin");
        using JsonDocument cli = JsonDocument.Parse(onCli.Output);

        // The command named by the first row, run for counter:1 (the plugin's start added 5).
        long before = sample.App.Services.GetRequiredService<SampleCounter>().Read();
        RawAnswer reset = await sample.SendAsync(HttpMethod.Post, "/api/commands/" + expected[0].Command, "{\"counter\":\"1\"}");
        long after = sample.App.Services.GetRequiredService<SampleCounter>().Read();

        await Assert.That(_Rows(rest.RootElement.GetProperty("result"))).IsEquivalentTo(expected, CollectionOrdering
            .Matching);
        await Assert.That(_Rows(overMcp.RootElement)).IsEquivalentTo(expected, CollectionOrdering.Matching);
        await Assert.That(_Rows(cli.RootElement)).IsEquivalentTo(expected, CollectionOrdering.Matching);
        await Assert.That(before).IsNotEqualTo(0);
        await Assert.That(reset.Status).IsEqualTo(200).Because(reset.Body);
        await Assert.That(after).IsEqualTo(0);
    }

    [Test]
    [Property("Card", "TEST-ACTION-READ")]
    public async Task UnknownKindIsNotFoundNamingTheKindOnRestAndMcp()
    {
        await using InProcessSample sample = await _StartAsync();
        await using McpClient mcp = await McpHttp.ConnectAsync(sample);

        using JsonDocument rest = (await sample.SendAsync(HttpMethod.Post, "/api/commands/actions.list", "{\"kind\":\"nosuch\"}")).Json();
        using JsonDocument overMcp = JsonDocument.Parse(McpHttp.Json(await McpHttp.RunAsync(mcp, "actions.list", "{\"kind\":\"nosuch\"}")));

        foreach (JsonElement error in (JsonElement[])[rest.RootElement.GetProperty("error"), overMcp.RootElement.GetProperty(
            "error")])
        {
            await Assert.That(error.GetProperty("code").GetString()).IsEqualTo("NotFound");
            await Assert.That(error.GetProperty("message").GetString()).Contains("nosuch");
        }
    }

    [Test]
    [Property("Card", "TEST-ACTION-READ")]
    public async Task WithoutKindEveryActionIsListedPageByPage()
    {
        await using InProcessSample sample = await _StartAsync();

        // Page size 1: one row per page, the cursor leads on until the last page has none.
        List<string?> ids = [];
        string? cursor = null;
        int pages = 0;
        do
        {
            string parameters = cursor is null
                ? "{\"pageSize\":1}"
                : JsonSerializer.Serialize(new Dictionary<string, object> { ["pageSize"] = 1, ["cursor"] = cursor });
            using JsonDocument page = (await sample.SendAsync(HttpMethod.Post, "/api/commands/actions.list", parameters)).Json();
            JsonElement result = page.RootElement.GetProperty("result");
            ids.AddRange(_Rows(result).Select(static row => row.Id));
            cursor = result.GetProperty("cursor").ValueKind == JsonValueKind.String
                ? result.GetProperty("cursor").GetString()
                : null;
            pages++;
        }
        while (cursor is not null && pages < 10);
        string?[] listed = [.. sample.Composition.Actions.Read(null).Select(static entry => entry.Definition.Id)];

        await Assert.That(ids).IsEquivalentTo(listed, CollectionOrdering.Matching);
        await Assert.That(ids).Contains("sample.counter.reset");
        await Assert.That(ids).Contains("sample.plugin.greet");
        await Assert.That(pages).IsEqualTo(ids.Count);
    }
}
