// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Agents;

/// <summary>The list of connected agent clients: surfaces, names, counts, closing, hostile names, and UI
/// traffic.</summary>
[Category("Slow")] // Slow by design: starts the web host in process and the apphost for the stdio part.
[NotInParallel]
public sealed class AgentClientTests
{
    /// <summary>The rows of agents.list read in process (no agent request of its own).</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The rows.</returns>
    private static async Task<JsonElement[]> _RowsAsync(InProcessSample sample)
    {
        using JsonDocument list = await AgentHttp.InProcessAsync(sample, "agents.list");
        return [.. list.RootElement.GetProperty("entries").EnumerateArray().Select(static row => row.Clone())];
    }

    [Test]
    [Property("Card", "TEST-AGENT-CLIENTS")]
    public async Task RestCliAndMcpClientsAreListedAndLeaveWhenClosed()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync(arguments: ["--no-ui"]);
        await sample.AcceptLicensesAsync();
        using HttpClient alpha = AgentHttp.Client(sample, "alpha/1.0");
        HttpClient beta = AgentHttp.Client(sample, "beta/2.0");
        beta.DefaultRequestHeaders.Add("X-Ni-Client", "cli");
        using HttpClient gammaHttp = AgentHttp.Client(sample, "gamma/1.0");

        _ = await AgentHttp.GetAsync(alpha);
        _ = await AgentHttp.GetAsync(alpha);
        _ = await AgentHttp.GetAsync(beta);
        await using McpClient gamma = await McpHttp.ConnectAsync(sample, "gamma", gammaHttp);
        _ = await gamma.ListToolsAsync();
        (int Status, string Body) listed = await AgentHttp.PostAsync(alpha, "agents.list");
        using JsonDocument list = JsonDocument.Parse(listed.Body);
        JsonElement[] rows = [.. list.RootElement.GetProperty("result").GetProperty("entries").EnumerateArray()];
        JsonElement rest = rows.Single(static row => row.GetProperty("surface").GetString() == "rest");
        JsonElement cli = rows.Single(static row => row.GetProperty("surface").GetString() == "cli");
        JsonElement mcp = rows.Single(static row => row.GetProperty("surface").GetString() == "mcp");

        await Assert.That(rows.Length).IsEqualTo(3);
        await Assert.That(rest.GetProperty("name").GetString()).IsEqualTo("alpha/1.0");
        await Assert.That(rest.GetProperty("requests").GetInt64()).IsEqualTo(3);
        await Assert.That(cli.GetProperty("name").GetString()).IsEqualTo("beta/2.0");
        await Assert.That(cli.GetProperty("requests").GetInt64()).IsEqualTo(1);
        await Assert.That(mcp.GetProperty("name").GetString()).IsEqualTo("gamma/1.0");
        foreach (JsonElement row in rows)
        {
            await Assert.That(row.GetProperty("connectedSince").GetDateTimeOffset()).IsLessThanOrEqualTo(row.GetProperty("lastRequest")
                .GetDateTimeOffset());
        }

        await Assert.That(await AgentHttp.FieldAsync(sample, "agentClients")).IsEqualTo(3);

        // B closes its connection: its row leaves.
        beta.Dispose();
        await AgentHttp.UntilClientsAsync(sample, static clients => clients.Count == 2, "beta left the list");
        await Assert.That((await _RowsAsync(sample)).Length).IsEqualTo(2);
        await Assert.That(await AgentHttp.FieldAsync(sample, "agentClients")).IsEqualTo(2);

        // A stdio session lists itself with the name of its MCP client.
        await using StdioSample stdio = StdioSample.Start();
        _ = await stdio.InitializeAsync("gamma");
        await McpStdioTests.AcceptAsync(stdio, 2);
        JsonElement own = await stdio.CallToolAsync(4, "run_command", new Dictionary<string, object?> { ["name"] = "agents.list" });
        JsonElement ownRow = own.GetProperty("structuredContent").GetProperty("entries").EnumerateArray().Single();
        await Assert.That(ownRow.GetProperty("surface").GetString()).IsEqualTo("mcp");
        await Assert.That(ownRow.GetProperty("name").GetString()).IsEqualTo("gamma");
    }

    [Test]
    [Property("Card", "TEST-AGENT-CLIENTS-UNTRUSTED")]
    public async Task HostileNamesAreCleanedAndUiTrafficIsNotListed()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        string hostile = "a\tb\u0007c‮d" + new string('x', 10_000 - 7);

        // A hostile name, sent as UTF-8.
        SocketsHttpHandler handler = new() { MaxConnectionsPerServer = 1, RequestHeaderEncodingSelector = static (_,
            _) => Encoding.UTF8 };
        using HttpClient hostileClient = new(handler) { BaseAddress = sample.App.Address };
        _ = hostileClient.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", hostile);
        (int Status, string Body) hostileAnswer = await AgentHttp.GetAsync(hostileClient);
        using HttpClient anonymous = AgentHttp.Client(sample);
        anonymous.DefaultRequestHeaders.UserAgent.Clear();
        _ = await AgentHttp.GetAsync(anonymous);
        await using McpClient mcp = await McpHttp.ConnectAsync(sample);
        using JsonDocument overMcp = JsonDocument.Parse(McpHttp.Json(await McpHttp.RunAsync(mcp, "agents.list")));
        JsonElement[] rows = await _RowsAsync(sample);
        JsonElement hostileRow = rows.Single(static row => row.GetProperty("name").GetString()!.StartsWith('a'));

        await Assert.That(hostileAnswer.Status).IsEqualTo(200);
        await Assert.That(hostileRow.GetProperty("name").GetString()!.Length).IsLessThanOrEqualTo(100);
        await Assert.That(hostileRow.GetProperty("name").GetString()!).StartsWith("a�b�c�d");
        await Assert.That(rows.Any(static row => row.GetProperty("name").GetString() == "(not stated)")).IsTrue();
        await Assert.That(overMcp.RootElement.GetProperty("entries")[0].GetProperty("untrusted").EnumerateArray()
            .Select(static mark => mark.GetString()).ToArray()).Contains("name");

        // UI traffic is not listed; a connection that only read the OpenAPI document is.
        int before = AgentHttp.Agents(sample).Clients.Count;
        using HttpClient ui = AgentHttp.Client(sample, "browser");
        _ = await AgentHttp.GetAsync(ui, "/");
        _ = await AgentHttp.GetAsync(ui, "/_framework/blazor.web.js");
        await Assert.That(AgentHttp.Agents(sample).Clients.Count).IsEqualTo(before);
        using HttpClient document = AgentHttp.Client(sample, "reader/1.0");
        _ = await AgentHttp.GetAsync(document, "/api/openapi.json");
        await Assert.That((await _RowsAsync(sample)).Any(static row => row.GetProperty("name").GetString() == "reader/1.0"
            && row.GetProperty("surface").GetString() == "rest")).IsTrue();

        // 200 connections are all listed and all leave when they close.
        int baseline = AgentHttp.Agents(sample).Clients.Count;
        HttpClient[] many = [.. Enumerable.Range(0, 200).Select(index => AgentHttp.Client(sample, Invariant(
            $"many/{index}")))];
        _ = await Task.WhenAll(many.Select(static client => AgentHttp.GetAsync(client)));
        await Assert.That(AgentHttp.Agents(sample).Clients.Count).IsEqualTo(baseline + 200);
        foreach (HttpClient client in many)
        {
            client.Dispose();
        }

        await AgentHttp.UntilClientsAsync(sample, clients => clients.Count == baseline, "the 200 clients left the list");
    }
}

/// <summary>Start option syntax: exit 2 with one sentence and nothing started; the help lists every option.</summary>
[Category("Slow")] // Slow by design: composes the core in process for the profile case.
public sealed class StartUsageTests
{
    /// <summary>Runs the sample in process with arguments; returns exit code, output, error, and whether a host
    /// listened.</summary>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The run.</returns>
    private static async Task<(int Exit, string Output, string Error, bool Listened)> _RunAsync(
        params string[] arguments)
    {
        string folder = TestRunTemp.CreateFolder("ni-usage-").FullName;
        try
        {
            BaseApp app = InProcessSample.Build(folder, null, arguments);
            StringWriter output = new();
            StringWriter error = new();
            bool listened = false;
            HostSeams seams = new(output, error, TextReader.Null, new NoBrowser(), TimeProvider.System,
                OwnsProcess: false, PortOverride: 0,
                IPAddress.Loopback, running =>
                {
                    listened = true;
                    running.Stop.Request();
                });
            int exit = await app.RunAsync(seams, CancellationToken.None);
            return (exit, output.ToString(), error.ToString(), listened);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test]
    [Property("Card", "TEST-APP-START-OPTIONS-USAGE")]
    public async Task SyntaxErrorsExitTwoAndHelpListsEveryOption()
    {
        (string[] Arguments, string Names)[] wrong =
        [
            (["--port"], "--port"),
            (["--port", "80"], "--port"),
            (["--bogus"], "--bogus"),
            (["--set", "ui.theme"], "--set"),
            (["--desktop", "--no-ui"], "--desktop"),
            (["--profile", "Nope"], "Nope"),
        ];
        foreach ((string[] arguments, string names) in wrong)
        {
            (int exit, _, string error, bool listened) = await _RunAsync(arguments);
            string because = string.Join(' ', arguments);
            await Assert.That(exit).IsEqualTo(2).Because(because);
            await Assert.That(error).Contains(names).Because(because);
            await Assert.That(error.Trim().Split('\n').Length).IsEqualTo(1).Because(because);
            await Assert.That(listened).IsFalse().Because(because);
        }

        (int helpExit, string help, _, _) = await _RunAsync("--help");
        await Assert.That(helpExit).IsEqualTo(0);
        foreach (string option in (string[])["--desktop", "--no-ui", "--no-browser", "--port", "--settings-path", "--profile", "--set",
            "--accept-licenses", "--mcp-stdio", "--help"])
        {
            await Assert.That(help).Contains(option);
        }
    }
}
