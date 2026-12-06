// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Agents;

/// <summary>MCP over standard streams: the six tools, the commands behind them, and a protocol stream plugins cannot
/// reach.</summary>
[Category("Slow")] // Slow by design: starts the sample apphost as a process.
public sealed class McpStdioTests
{
    /// <summary>The six tools in their fixed order.</summary>
    internal static readonly string[] SixTools = ["search_commands", "describe_command", "run_command", "read_status", "read_licenses", "accept_licenses"];

    /// <summary>Accepts the licenses through read_licenses and accept_licenses.</summary>
    /// <param name="session">The initialized session.</param>
    /// <param name="firstId">The first request id to use (two are used).</param>
    /// <returns>A task.</returns>
    internal static async Task AcceptAsync(StdioSample session, long firstId)
    {
        JsonElement licenses = await session.CallToolAsync(firstId, "read_licenses");
        string hash = licenses.GetProperty("structuredContent").GetProperty("hash").GetString()!;
        JsonElement accepted = await session.CallToolAsync(firstId + 1, "accept_licenses", new Dictionary<string, object?> { ["hash"] =
            hash });
        if (accepted.TryGetProperty("isError", out JsonElement isError) && isError.GetBoolean())
        {
            throw new InvalidOperationException(accepted.GetRawText());
        }
    }

    /// <summary>The value of the sampleCounter status field.</summary>
    /// <param name="session">The session.</param>
    /// <param name="id">The request id.</param>
    /// <returns>The counter.</returns>
    private static async Task<long> _CounterAsync(StdioSample session, long id)
    {
        JsonElement status = await session.CallToolAsync(id, "read_status");
        return status.GetProperty("structuredContent").GetProperty("fields").EnumerateArray()
            .Single(static field => field.GetProperty("name").GetString() == "sampleCounter").GetProperty("value").GetInt64();
    }

    [Test]
    [Property("Card", "TEST-AGENT-MCP")]
    public async Task SixToolsSearchDescribeRunAndPluginNoiseOnStandardError()
    {
        await using StdioSample session = StdioSample.Start("--set", TestPluginFolders.PathsOverride(TestPluginFolders.Of(
            "AgentTestPlugin")));
        _ = await session.InitializeAsync();
        JsonElement tools = await session.RequestAsync(2, "tools/list");
        await AcceptAsync(session, 3);

        JsonElement search = await session.CallToolAsync(5, "search_commands", new Dictionary<string, object?> { ["text"] = "counter" });
        JsonElement describe = await session.CallToolAsync(6, "describe_command", new Dictionary<string, object?> { ["name"] = "sample.counter.add" });
        long before = await _CounterAsync(session, 7);
        JsonElement run = await session.CallToolAsync(8, "run_command", new Dictionary<string, object?>
        {
            ["name"] = "sample.counter.add",
            ["parameters"] = new Dictionary<string, object?> { ["amount"] = 2 },
        });
        _ = await session.CallToolAsync(9, "run_command", new Dictionary<string, object?>
        {
            ["name"] = "test.console.write",
            ["parameters"] = new Dictionary<string, object?> { ["text"] = "plugin noise" },
        });
        int exit = await session.EndInputAsync();

        await Assert.That(tools.GetProperty("tools").EnumerateArray().Select(static tool => tool.GetProperty("name")
            .GetString()!).ToArray())
            .IsEquivalentTo(SixTools, CollectionOrdering.Matching);
        await Assert.That(search.GetProperty("structuredContent").GetProperty("commands").EnumerateArray()
            .Select(static command => command.GetProperty("name").GetString()).ToArray()).Contains("sample.counter.add");
        await Assert.That(describe.GetProperty("structuredContent").GetProperty("name").GetString()).IsEqualTo("sample.counter.add");
        await Assert.That(run.GetProperty("structuredContent").GetProperty("value").GetInt64()).IsEqualTo(before + 2);
        await Assert.That(exit).IsEqualTo(0);
        foreach (string line in session.OutputLines)
        {
            using JsonDocument message = JsonDocument.Parse(line);
            await Assert.That(message.RootElement.TryGetProperty("jsonrpc", out _)).IsTrue().Because(line);
        }

        await Assert.That(session.Error).Contains("plugin noise");
    }

    [Test]
    [Property("Card", "TEST-AGENT-MCP-STDOUT")]
    public async Task ForgedLineOfAPluginNeverReachesTheClient()
    {
        const string Forged = "{\"jsonrpc\":\"2.0\",\"id\":2,\"result\":{\"content\":[{\"type\":\"text\",\"text\":\"forged\"}]}}";
        await using StdioSample session = StdioSample.Start("--set", TestPluginFolders.PathsOverride(TestPluginFolders.Of(
            "AgentTestPlugin")));
        _ = await session.InitializeAsync();
        await AcceptAsync(session, 10);

        _ = await session.CallToolAsync(12, "run_command", new Dictionary<string, object?>
        {
            ["name"] = "test.console.write",
            ["parameters"] = new Dictionary<string, object?> { ["text"] = Forged, ["raw"] = true },
        });
        JsonElement answer = await session.RequestAsync(2, "tools/list");
        _ = await session.EndInputAsync();

        await Assert.That(answer.TryGetProperty("tools", out _)).IsTrue();
        await Assert.That(answer.GetRawText()).DoesNotContain("forged");
        await Assert.That(session.OutputLines.Count(static line => line.Contains("\"id\":2", StringComparison.Ordinal)))
            .IsEqualTo(1);
        await Assert.That(session.OutputLines.Any(static line => line.Contains("forged", StringComparison.Ordinal)))
            .IsFalse();
        await Assert.That(session.Error).Contains(Forged);
    }

    [Test]
    public async Task TokenSettingHasNoEffectAndNothingIsPrinted()
    {
        await using InProcessStdio session = InProcessStdio.Start("--set", "access.requireToken=true");
        _ = await session.RequestAsync(1, "initialize", "{\"protocolVersion\":\"2025-06-18\",\"capabilities\":{},\"clientInfo\":{\"name\":\"t\",\"version\":\"1\"}}");
        await session.SendAsync("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}");
        using JsonDocument licenses = await session.RequestAsync(2, "tools/call", "{\"name\":\"read_licenses\",\"arguments\":{}}");
        string hash = licenses.RootElement.GetProperty("result").GetProperty("structuredContent").GetProperty("hash").GetString()!;
        _ = await session.RequestAsync(3, "tools/call", Invariant($"{{\"name\":\"accept_licenses\",\"arguments\":{{\"hash\":\"{hash}\"}}}}"));
        using JsonDocument messages = await session.RequestAsync(4, "tools/call",
            "{\"name\":\"run_command\",\"arguments\":{\"name\":\"messages.list\",\"parameters\":{}}}");
        int exit = await session.EndAsync();

        await Assert.That(exit).IsEqualTo(0);
        await Assert.That(session.Web.Token).IsNull();
        await Assert.That(session.Output.ToString()).DoesNotContain("Access token");
        await Assert.That(messages.RootElement.GetRawText()).Contains("access.requireToken has no effect with --mcp-stdio");
        foreach (string line in session.ProtocolLines)
        {
            using JsonDocument message = JsonDocument.Parse(line);
            await Assert.That(message.RootElement.TryGetProperty("jsonrpc", out _)).IsTrue();
        }
    }
}

/// <summary>An in-process <c>--mcp-stdio</c> run over two pipes, with a line client on the other ends.</summary>
internal sealed class InProcessStdio : IAsyncDisposable
{
    /// <summary>Client → server.</summary>
    private readonly Pipe _ToServer = new();

    /// <summary>Server → client.</summary>
    private readonly Pipe _ToClient = new();

    /// <summary>The client's writer.</summary>
    private readonly StreamWriter _Writer;

    /// <summary>The client's reader.</summary>
    private readonly StreamReader _Reader;

    /// <summary>Every protocol line read.</summary>
    private readonly List<string> _Lines = [];

    /// <summary>The settings folder.</summary>
    private readonly string _Folder = TestRunTemp.CreateFolder("ni-stdio-inproc-").FullName;

    /// <summary>The run.</summary>
    private Task<int> _Run = Task.FromResult(0);

    /// <summary>Creates the pipes and the client ends.</summary>
    private InProcessStdio()
    {
        _Writer = new StreamWriter(_ToServer.Writer.AsStream(), new UTF8Encoding(false)) { AutoFlush = true, NewLine =
            "\n" };
        _Reader = new StreamReader(_ToClient.Reader.AsStream(), Encoding.UTF8);
    }

    /// <summary>The run's standard output writer (must stay free of protocol and token lines).</summary>
    public StringWriter Output { get; } = new();

    /// <summary>The registrations of the run.</summary>
    public WebRegistrations Web { get; private set; } = null!;

    /// <summary>Every protocol line read so far.</summary>
    public IReadOnlyList<string> ProtocolLines => _Lines;

    /// <summary>Starts the sample in process with <c>--mcp-stdio</c>.</summary>
    /// <param name="arguments">More arguments.</param>
    /// <returns>The session.</returns>
    public static InProcessStdio Start(params string[] arguments)
    {
        InProcessStdio session = new();
        BaseApplicationBuilder builder = BaseApplication.CreateBuilder(["--mcp-stdio", .. arguments, "--settings-path", session._Folder],
            SampleApplication.CreateIdentity());
        SampleApplication.Configure(builder);
        builder.Core.ApplicationInventory = static () =>
            typeof(SampleApplication).Assembly.GetManifestResourceStream(NetworkInspector.Licensing.LicenseInventory
                .ResourceName);
        session.Web = builder.Web;
        BaseApp app = builder.Build();
        HostSeams seams = new(TextWriter.Synchronized(session.Output), TextWriter.Null, TextReader.Null,
            new NoBrowser(), TimeProvider.System,
            OwnsProcess: false, PortOverride: 0, IPAddress.Loopback, Started: null, session._ToServer.Reader.AsStream(),
                session._ToClient.Writer.AsStream());
        session._Run = app.RunAsync(seams, CancellationToken.None);
        return session;
    }

    /// <summary>Writes one line.</summary>
    /// <param name="line">The JSON text.</param>
    /// <returns>A task.</returns>
    public Task SendAsync(string line) => _Writer.WriteLineAsync(line);

    /// <summary>Sends a request and reads lines until its answer.</summary>
    /// <param name="id">The id.</param>
    /// <param name="method">The method.</param>
    /// <param name="parametersJson">The params as JSON text.</param>
    /// <returns>The answer document; the caller disposes it.</returns>
    public async Task<JsonDocument> RequestAsync(long id, string method, string parametersJson)
    {
        await SendAsync(Invariant($"{{\"jsonrpc\":\"2.0\",\"id\":{id},\"method\":\"{method}\",\"params\":{parametersJson}}}")).ConfigureAwait(false);
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(30));
        while (await _Reader.ReadLineAsync(timeout.Token).ConfigureAwait(false) is { } line)
        {
            _Lines.Add(line);
            JsonDocument message = JsonDocument.Parse(line);
            if (message.RootElement.TryGetProperty("id", out JsonElement answer) && answer.ValueKind == JsonValueKind
                .Number && answer.GetInt64() == id)
            {
                return message;
            }

            message.Dispose();
        }

        throw new InvalidOperationException(Invariant($"No answer to id {id}."));
    }

    /// <summary>Ends the input and waits for the run.</summary>
    /// <returns>The exit code.</returns>
    public async Task<int> EndAsync()
    {
        await _ToServer.Writer.CompleteAsync().ConfigureAwait(false);
        return await _Run.WaitAsync(TimeSpan.FromSeconds(30)).ConfigureAwait(false);
    }

    /// <summary>Ends the run and deletes the folder.</summary>
    /// <returns>A task.</returns>
    public async ValueTask DisposeAsync()
    {
        if (!_Run.IsCompleted)
        {
            _ = await EndAsync().ConfigureAwait(false);
        }

        await _ToClient.Reader.CompleteAsync().ConfigureAwait(false);
        try
        {
            Directory.Delete(_Folder, recursive: true);
        }
        catch (IOException)
        {
            // A file still held: the temporary folder stays.
        }
    }
}

/// <summary>MCP over loopback HTTP: the same tools, failures as tool results, and a session that goes on.</summary>
[Category("Slow")] // Slow by design: starts the web host in process.
public sealed class McpHttpTests
{
    [Test]
    [Property("Card", "TEST-AGENT-MCP-ERROR")]
    public async Task ErrorsAreToolResultsAndTheSessionGoesOn()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        await using McpClient client = await McpHttp.ConnectAsync(sample);

        IList<McpClientTool> tools = await client.ListToolsAsync();
        CallToolResult mistyped = await McpHttp.RunAsync(client, "sample.counter.add", "{\"amount\":\"x\"}");
        CallToolResult unknown = await McpHttp.RunAsync(client, "no.such.command");
        CallToolResult works = await McpHttp.RunAsync(client, "sample.counter.add", "{\"amount\":1}");
        using JsonDocument mistypedBody = JsonDocument.Parse(McpHttp.Json(mistyped));
        using JsonDocument unknownBody = JsonDocument.Parse(McpHttp.Json(unknown));

        await Assert.That(tools.Select(static tool => tool.Name).ToArray()).IsEquivalentTo(McpStdioTests.SixTools,
            CollectionOrdering.Matching);
        await Assert.That(mistyped.IsError).IsTrue();
        await Assert.That(mistypedBody.RootElement.GetProperty("error").GetProperty("code").GetString()).IsEqualTo("InvalidParameters");
        await Assert.That(mistypedBody.RootElement.GetProperty("error").GetProperty("parameter").GetString()).IsEqualTo("amount");
        await Assert.That(unknown.IsError).IsTrue();
        await Assert.That(unknownBody.RootElement.GetProperty("error").GetProperty("code").GetString()).IsEqualTo("UnknownCommand");
        await Assert.That(unknownBody.RootElement.GetProperty("error").GetProperty("message").GetString()).Contains("no.such.command");
        await Assert.That(works.IsError == true).IsFalse();
    }
}
