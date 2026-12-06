// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Agents;

/// <summary>Live limit holders for the unit tests of the agent parts.</summary>
internal static class TestLimits
{
    /// <summary>A live holder set to a value text.</summary>
    /// <param name="definition">The limit.</param>
    /// <param name="text">The value text, for example <c>1 s</c> or <c>off</c>.</param>
    /// <returns>The writer (its Limit is the live holder).</returns>
    /// <exception cref="InvalidOperationException">The text is refused.</exception>
    public static LimitWriter Set(LimitDefinition definition, string text)
    {
        LimitWriter writer = new(definition);
        if (!definition.TryParse(text, out LimitValue value, out string? problem) || !writer.TrySet(value, out problem))
        {
            throw new InvalidOperationException(problem);
        }

        return writer;
    }

    /// <summary>Changes a live holder.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="text">The value text.</param>
    /// <exception cref="InvalidOperationException">The text is refused.</exception>
    public static void Change(LimitWriter writer, string text)
    {
        if (!writer.Limit.Definition.TryParse(text, out LimitValue value, out string? problem) || !writer.TrySet(value,
            out problem))
        {
            throw new InvalidOperationException(problem);
        }
    }
}

/// <summary>The request slots: counts, hand-off order, timeouts, cancellation, live limits, and many threads.</summary>
public sealed class AgentSlotsTests
{
    /// <summary>Slots with given limits.</summary>
    /// <param name="connections">agent.connections.</param>
    /// <param name="wait">agent.connectionWait.</param>
    /// <returns>The slots and the connections writer.</returns>
    private static (AgentSlots Slots, LimitWriter Connections) _Slots(string connections, string wait)
    {
        LimitWriter limit = TestLimits.Set(BaseAppLimits.AgentConnections, connections);
        return (new AgentSlots(limit.Limit, TestLimits.Set(BaseAppLimits.AgentConnectionWait, wait).Limit, TimeProvider
            .System), limit);
    }

    [Test]
    public async Task EnterAndLeaveCount()
    {
        (AgentSlots slots, _) = _Slots("2", "off");

        SlotResult first = await slots.EnterAsync(CancellationToken.None);
        SlotResult second = await slots.EnterAsync(CancellationToken.None);
        int held = slots.InUse;
        slots.Leave();
        slots.Leave();

        await Assert.That(first.Entered && second.Entered).IsTrue();
        await Assert.That(held).IsEqualTo(2);
        await Assert.That(slots.InUse).IsEqualTo(0);
    }

    [Test]
    public async Task ThreeWaitersAreServedInArrivalOrder()
    {
        (AgentSlots slots, _) = _Slots("1", "off");
        _ = await slots.EnterAsync(CancellationToken.None);
        List<int> order = [];
        Task[] waiters = new Task[3];
        for (int index = 0; index < 3; index++)
        {
            int number = index;
            waiters[index] = Task.Run(async () =>
            {
                _ = await slots.EnterAsync(CancellationToken.None);
                lock (order)
                {
                    order.Add(number);
                }

                slots.Leave();
            });
            await Task.Run(() => SpinWait.SpinUntil(() => slots.Waiting == number + 1, TimeSpan.FromSeconds(5)));
        }

        slots.Leave();
        await Task.WhenAll(waiters);

        await Assert.That(order).IsEquivalentTo([0, 1, 2], CollectionOrdering.Matching);
        await Assert.That(slots.InUse).IsEqualTo(0);
    }

    [Test]
    public async Task TimeoutRacingAHandOffLosesNoSlot()
    {
        (AgentSlots slots, _) = _Slots("1", "1 ms");
        for (int round = 0; round < 200; round++)
        {
            _ = await slots.EnterAsync(CancellationToken.None);
            Task<SlotResult> waiter = slots.EnterAsync(CancellationToken.None).AsTask();
            slots.Leave();
            SlotResult result = await waiter;
            if (result.Entered)
            {
                slots.Leave();
            }
        }

        await Assert.That(slots.InUse).IsEqualTo(0);
        await Assert.That(slots.Waiting).IsEqualTo(0);
    }

    [Test]
    public async Task RefusalNamesBothKeys()
    {
        (AgentSlots slots, _) = _Slots("1", "1 ms");
        _ = await slots.EnterAsync(CancellationToken.None);

        SlotResult refused = await slots.EnterAsync(CancellationToken.None);

        await Assert.That(refused.Entered).IsFalse();
        await Assert.That(refused.Refusal).Contains("agent.connections");
        await Assert.That(refused.Refusal).Contains("agent.connectionWait");
    }

    [Test]
    public async Task CancellationRemovesTheWaiter()
    {
        (AgentSlots slots, _) = _Slots("1", "off");
        _ = await slots.EnterAsync(CancellationToken.None);
        using CancellationTokenSource cancel = new();

        Task<SlotResult> waiter = slots.EnterAsync(cancel.Token).AsTask();
        await Task.Run(() => SpinWait.SpinUntil(() => slots.Waiting == 1, TimeSpan.FromSeconds(5)));
        await cancel.CancelAsync();

        await Assert.That(async () => await waiter).Throws<OperationCanceledException>();
        await Assert.That(slots.Waiting).IsEqualTo(0);
        slots.Leave();
        await Assert.That(slots.InUse).IsEqualTo(0);
    }

    [Test]
    public async Task LiveLimitChangeAppliesToTheNextEnter()
    {
        (AgentSlots slots, LimitWriter connections) = _Slots("1", "1 ms");
        _ = await slots.EnterAsync(CancellationToken.None);

        SlotResult refused = await slots.EnterAsync(CancellationToken.None);
        TestLimits.Change(connections, "2");
        SlotResult entered = await slots.EnterAsync(CancellationToken.None);

        await Assert.That(refused.Entered).IsFalse();
        await Assert.That(entered.Entered).IsTrue();
    }

    [Test]
    public async Task EightThreadsEnterAndLeaveAThousandTimes()
    {
        (AgentSlots slots, _) = _Slots("4", "off");

        await Task.WhenAll(Enumerable.Range(0, 8).Select(worker => Task.Run(async () =>
        {
            for (int index = 0; index < 1_000; index++)
            {
                _ = await slots.EnterAsync(CancellationToken.None);
                slots.Leave();
            }
        })));

        await Assert.That(slots.InUse).IsEqualTo(0);
        await Assert.That(slots.Waiting).IsEqualTo(0);
    }
}

/// <summary>The client list: rows, counts, sessions, the listed limit, names, and the CLI label.</summary>
public sealed class AgentClientsTests
{
    /// <summary>A list with a listed limit.</summary>
    /// <param name="listed">agent.clientsListed.</param>
    /// <returns>The list, its sink, and the limit writer.</returns>
    private static (AgentClients Clients, RecordingSink Sink, LimitWriter Listed) _List(string listed = "1000")
    {
        RecordingSink sink = new();
        LimitWriter limit = TestLimits.Set(BaseAppLimits.AgentClientsListed, listed);
        return (new AgentClients(TimeProvider.System, sink, limit.Limit), sink, limit);
    }

    [Test]
    public async Task FirstTouchAddsAndRaisesOnceAndLaterTouchesCountExactly()
    {
        (AgentClients clients, _, _) = _List();
        int changes = 0;
        clients.Changed += (_, _) => Interlocked.Increment(ref changes);
        Dictionary<object, object?> items = [];
        clients.Touch("c1", items, AgentSurface.Rest, "x");

        await Task.WhenAll(Enumerable.Range(0, 8).Select(worker => Task.Run(() =>
        {
            for (int index = 0; index < 1_000; index++)
            {
                clients.Touch("c1", items, AgentSurface.Rest, "x");
            }
        })));

        await Assert.That(changes).IsEqualTo(1);
        await Assert.That(clients.Read().Single().Requests).IsEqualTo(8_001);
    }

    [Test]
    public async Task ClosedOfAnUnknownIdIsANoOpAndASessionListsUntilDisposed()
    {
        (AgentClients clients, _, _) = _List();
        clients.Closed("nobody", new Dictionary<object, object?>());
        string? name = null;

        IDisposable session = clients.AddSession(AgentSurface.Mcp, () => name);
        name = "gamma";
        clients.TouchSession(session);
        AgentClientItem row = clients.Read().Single();
        session.Dispose();

        await Assert.That(row.Name).IsEqualTo("gamma");
        await Assert.That(row.Requests).IsEqualTo(1);
        await Assert.That(clients.Count).IsEqualTo(0);
    }

    [Test]
    public async Task LimitOfOneWithEightThreadsLeavesOneRowSevenUnlistedAndOneWarning()
    {
        (AgentClients clients, RecordingSink sink, LimitWriter listed) = _List("1");
        Dictionary<object, object?>[] items = [.. Enumerable.Range(0, 8).Select(static _ => new Dictionary<object,
            object?>())];

        await Task.WhenAll(Enumerable.Range(0, 8).Select(index => Task.Run(() =>
        {
            lock (items[index])
            {
                clients.Touch(Invariant($"c{index}"), items[index], AgentSurface.Rest, null);
            }
        })));
        int listedIndex = Enumerable.Range(0, 8).Single(index => items[index].Count == 0);
        int unlistedIndex = Enumerable.Range(0, 8).First(index => index != listedIndex);
        clients.Touch(Invariant($"c{unlistedIndex}"), items[unlistedIndex], AgentSurface.Rest, null);
        int afterSecondTouch = clients.Unlisted;

        // The listed connection closes; the next touch of an unlisted one moves it into the list.
        clients.Closed(Invariant($"c{listedIndex}"), items[listedIndex]);
        clients.Touch(Invariant($"c{unlistedIndex}"), items[unlistedIndex], AgentSurface.Rest, null);

        await Assert.That(afterSecondTouch).IsEqualTo(7);
        await Assert.That(sink.Entries.Count(static entry => entry.Type == MessageType.Warning)).IsEqualTo(1);
        await Assert.That(clients.Count).IsEqualTo(1);
        await Assert.That(clients.Unlisted).IsEqualTo(6);

        // A lowered limit removes no row; a stdio session is listed at the limit.
        TestLimits.Change(listed, "1");
        using IDisposable session = clients.AddSession(AgentSurface.Mcp, static () => "s");
        await Assert.That(clients.Count).IsEqualTo(2);
    }

    [Test]
    [Arguments(null, "(not stated)")]
    [Arguments("", "(not stated)")]
    [Arguments("a\tb", "a�b")]
    [Arguments("x‮y", "x�y")]
    public async Task CleanNameReplacesControlAndFormatCharacters(string? stated, string expected) =>
        await Assert.That(AgentClients.CleanName(stated)).IsEqualTo(expected);

    [Test]
    public async Task CleanNameCutsAtOneHundredWithoutSplittingAPair()
    {
        string long_ = new('a', 101);
        string pair = new string('a', 99) + "\U0001F600";

        await Assert.That(AgentClients.CleanName(long_).Length).IsEqualTo(100);
        await Assert.That(AgentClients.CleanName(pair)).IsEqualTo(new string('a', 99));
    }

    [Test]
    public async Task CliLabelIsExactlyOneLowerCaseValue()
    {
        static bool Label(params string[] values)
        {
            DefaultHttpContext context = new();
            foreach (string value in values)
            {
                context.Request.Headers.Append("X-Ni-Client", value);
            }

            return AgentClients.IsCliLabel(context.Request);
        }

        await Assert.That(Label("cli")).IsTrue();
        await Assert.That(Label("CLI")).IsFalse();
        await Assert.That(Label("cli", "cli")).IsFalse();
        await Assert.That(Label()).IsFalse();
    }
}

/// <summary>The line limit of the stdio input.</summary>
public sealed class LineLimitedStreamTests
{
    /// <summary>Reads everything a stream passes.</summary>
    /// <param name="input">The input text.</param>
    /// <param name="limit">agent.requestSize.</param>
    /// <returns>The passed text and the long-line count, or null.</returns>
    private static (string Passed, long? TooLong) _Read(string input, string limit)
    {
        long? tooLong = null;
        using LineLimitedStream stream = new(new MemoryStream(Encoding.ASCII.GetBytes(input)),
            TestLimits.Set(BaseAppLimits.AgentRequestSize, limit).Limit, length => tooLong = length);
        using StreamReader reader = new(stream, Encoding.ASCII);
        return (reader.ReadToEnd(), tooLong);
    }

    [Test]
    public async Task LineAtTheLimitPassesOneByteOverEndsTheInput()
    {
        string atLimit = new('a', 1_024);
        (string passed, long? none) = _Read(atLimit + "\n" + atLimit + "\n", "1 KiB");
        (string cut, long? over) = _Read("ok\n" + new string('b', 1_025) + "\nlater\n", "1 KiB");

        await Assert.That(passed.Length).IsEqualTo(2_050);
        await Assert.That(none).IsNull();
        await Assert.That(cut).StartsWith("ok\n");
        await Assert.That(cut).DoesNotContain("later");
        await Assert.That(over).IsEqualTo(1_025);
    }

    [Test]
    public async Task OffCountsNothing()
    {
        (string passed, long? none) = _Read(new string('c', 5_000) + "\n", "off");

        await Assert.That(passed.Length).IsEqualTo(5_001);
        await Assert.That(none).IsNull();
    }
}

/// <summary>The agent limits middleware on its own: other paths untouched, size by header, buffered body, returned
/// buffer.</summary>
public sealed class AgentLimitsMiddlewareTests
{
    /// <summary>Registrations with agent parts of given limits.</summary>
    /// <param name="requestSize">agent.requestSize.</param>
    /// <returns>The registrations.</returns>
    private static WebRegistrations _Web(string requestSize)
    {
        LimitWriter connections = TestLimits.Set(BaseAppLimits.AgentConnections, "4");
        LimitWriter wait = TestLimits.Set(BaseAppLimits.AgentConnectionWait, "1 s");
        AgentLimits limits = new(TestLimits.Set(BaseAppLimits.AgentRequestSize, requestSize).Limit,
            TestLimits.Set(BaseAppLimits.AgentRequestTime, "5 s").Limit, connections.Limit, wait.Limit);
        WebRegistrations web = new()
        {
            Agents = new AgentParts(new AgentClients(TimeProvider.System, new RecordingSink(), TestLimits.Set(
                BaseAppLimits.AgentClientsListed, "10").Limit),
                new AgentSlots(connections.Limit, wait.Limit, TimeProvider.System), limits, TimeProvider.System),
        };
        return web;
    }

    /// <summary>A request context with a body.</summary>
    /// <param name="path">The path.</param>
    /// <param name="body">The body.</param>
    /// <returns>The context.</returns>
    private static DefaultHttpContext _Context(string path, string body)
    {
        DefaultHttpContext context = new();
        context.Request.Path = path;
        context.Request.Method = "POST";
        byte[] bytes = Encoding.UTF8.GetBytes(body);
        context.Request.Body = new MemoryStream(bytes);
        context.Request.ContentLength = bytes.Length;
        context.Response.Body = new MemoryStream();
        return context;
    }

    [Test]
    public async Task OtherPathsAreUntouched()
    {
        Stream? seen = null;
        DefaultHttpContext context = _Context("/page", "{}");
        Stream original = context.Request.Body;
        AgentLimitsMiddleware middleware = new(next => { seen = next.Request.Body; return Task.CompletedTask; });

        await middleware.InvokeAsync(context, _Web("1 KiB"));

        await Assert.That(ReferenceEquals(seen, original)).IsTrue();
    }

    [Test]
    public async Task ContentLengthOverIsRefusedWithoutReading()
    {
        bool called = false;
        DefaultHttpContext context = _Context("/api/commands/x", new string('a', 2_000));
        AgentLimitsMiddleware middleware = new(_ => { called = true; return Task.CompletedTask; });

        await middleware.InvokeAsync(context, _Web("1 KiB"));

        await Assert.That(called).IsFalse();
        await Assert.That(context.Response.StatusCode).IsEqualTo(413);
        await Assert.That(context.Request.Body.Position).IsEqualTo(0);
    }

    [Test]
    public async Task BufferedBodyIsReadableByTheNextMiddleware()
    {
        string? read = null;
        DefaultHttpContext context = _Context("/api/commands/x", "{\"a\":1}");
        AgentLimitsMiddleware middleware = new(async next =>
        {
            using StreamReader reader = new(next.Request.Body, leaveOpen: true);
            read = await reader.ReadToEndAsync();
        });

        await middleware.InvokeAsync(context, _Web("1 KiB"));

        await Assert.That(read).IsEqualTo("{\"a\":1}");
        await Assert.That(context.Request.Body.CanWrite).IsFalse();
    }
}

/// <summary>The MCP tools on their own: argument refusals, defaults, error shape, and the protocol error of an unknown
/// tool.</summary>
[Category("Slow")] // Slow by design: starts the web host in process.
public sealed class AgentToolsTests
{
    /// <summary>One tool call.</summary>
    /// <param name="tools">The tools.</param>
    /// <param name="name">The tool.</param>
    /// <param name="arguments">The arguments as JSON object text.</param>
    /// <returns>The structured content and isError.</returns>
    private static async Task<(JsonElement Content, bool IsError)> _CallAsync(AgentTools tools, string name,
        string arguments = "{}")
    {
        using JsonDocument document = JsonDocument.Parse(arguments);
        Dictionary<string, JsonElement> values = document.RootElement.EnumerateObject().ToDictionary(static member =>
            member.Name,
            static member => member.Value.Clone(), StringComparer.Ordinal);
        CallToolResult result = await tools.CallAsync(new CallToolRequestParams { Name = name, Arguments = values },
            CancellationToken.None);
        return (result.StructuredContent!.Value, result.IsError == true);
    }

    [Test]
    public async Task ArgumentRefusalsDefaultsAndTheRestErrorShape()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        AgentTools tools = new(sample.App.Services.GetRequiredService<AgentCommandRunner>(),
            TestLimits.Set(BaseAppLimits.AgentPageRows, "50").Limit);

        (JsonElement unknownArgument, bool e1) = await _CallAsync(tools, "read_status", "{\"x\":1}");
        (JsonElement wrongKind, bool e2) = await _CallAsync(tools, "describe_command", "{\"name\":3}");
        (JsonElement missing, bool e3) = await _CallAsync(tools, "describe_command");
        (JsonElement notObject, bool e4) = await _CallAsync(tools, "run_command", "{\"name\":\"app.status\",\"parameters\":[1]}");
        (JsonElement zeroMax, bool e5) = await _CallAsync(tools, "search_commands", "{\"text\":\"a\",\"max\":0}");
        (_, bool noParameters) = await _CallAsync(tools, "run_command", "{\"name\":\"app.status\"}");
        (JsonElement unknownCommand, _) = await _CallAsync(tools, "run_command", "{\"name\":\"no.such.command\"}");
        using JsonDocument rest = (await sample.SendAsync(HttpMethod.Post, "/api/commands/no.such.command", "{}")).Json();

        await Assert.That(e1 && e2 && e3 && e4 && e5).IsTrue();
        await Assert.That(unknownArgument.GetProperty("error").GetProperty("parameter").GetString()).IsEqualTo("x");
        await Assert.That(wrongKind.GetProperty("error").GetProperty("message").GetString()).IsEqualTo("name must be a string.");
        await Assert.That(missing.GetProperty("error").GetProperty("parameter").GetString()).IsEqualTo("name");
        await Assert.That(notObject.GetProperty("error").GetProperty("parameter").GetString()).IsEqualTo("parameters");
        await Assert.That(zeroMax.GetProperty("error").GetProperty("parameter").GetString()).IsEqualTo("max");
        await Assert.That(noParameters).IsFalse();
        await Assert.That(unknownCommand.GetProperty("error").GetRawText()).IsEqualTo(rest.RootElement.GetProperty("error")
            .GetRawText());
        await Assert.That(async () => await tools.CallAsync(new CallToolRequestParams { Name = "no_tool" }, CancellationToken
            .None))
            .Throws<McpProtocolException>();
    }

    [Test]
    public async Task SixToolsInOrderWithTheirAnnotations()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await using McpClient client = await McpHttp.ConnectAsync(sample);

        IList<McpClientTool> tools = await client.ListToolsAsync();
        Dictionary<string, ToolAnnotations> annotations = tools.ToDictionary(static tool => tool.Name, static tool =>
            tool.ProtocolTool.Annotations!);

        await Assert.That(tools.Select(static tool => tool.Name).ToArray()).IsEquivalentTo(McpStdioTests.SixTools,
            CollectionOrdering.Matching);
        await Assert.That(annotations["read_status"].ReadOnlyHint == true).IsTrue();
        await Assert.That(annotations["run_command"].DestructiveHint == true).IsTrue();
        await Assert.That(annotations.Values.All(static annotation => annotation.OpenWorldHint == false)).IsTrue();
    }
}
