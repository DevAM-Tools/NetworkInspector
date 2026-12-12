// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Agents;

/// <summary>The agent HTTP limits: connections with a wait, body size, receive time, and the listed clients.</summary>
[Category("Slow")] // Slow by design: starts the web host in process; the wait cards need real time.
[NotInParallel]
public sealed class AgentLimitTests
{
    /// <summary>Starts the sample with the agent test plugin, accepted, with settings set as the person (no agent
    /// client).</summary>
    /// <param name="settings">Key and value pairs.</param>
    /// <returns>The sample.</returns>
    private static async Task<InProcessSample> _StartAsync(params (string Key, string Value)[] settings)
    {
        InProcessSample sample = await InProcessSample.StartAsync(arguments: RestArguments.WithAgentPlugin);
        await sample.AcceptLicensesAsync();
        foreach ((string key, string value) in settings)
        {
            await sample.SetSettingAsPersonAsync(key, value);
        }

        return sample;
    }

    /// <summary>Starts a request that holds a slot until its gate opens.</summary>
    /// <param name="client">The client.</param>
    /// <param name="gate">The gate.</param>
    /// <returns>The request.</returns>
    private static Task<(int Status, string Body)> _HoldAsync(HttpClient client, string gate) =>
        AgentHttp.PostAsync(client, "test.counter.slow", Invariant($"{{\"gate\":\"{gate}\"}}"));

    /// <summary>The message of an error body.</summary>
    /// <param name="body">The body.</param>
    /// <returns>The message.</returns>
    private static string _Message(string body)
    {
        using JsonDocument document = JsonDocument.Parse(body);
        return document.RootElement.GetProperty("error").GetProperty("message").GetString()!;
    }

    [Test]
    [Property("Card", "TEST-AGENT-HTTP-LIMITS")]
    public async Task SecondClientWaitsThen503AndBigBodyGets413()
    {
        await using InProcessSample sample = await _StartAsync(("agent.connections", "1"), ("agent.connectionWait", "1 s"));
        using HttpClient a = AgentHttp.Client(sample);
        using HttpClient b = AgentHttp.Client(sample);

        Task<(int Status, string Body)> held = _HoldAsync(a, "a");
        await AgentHttp.UntilSlotsAsync(sample, 1);
        (int status, string body) refused = await AgentHttp.GetAsync(b);
        await AgentHttp.OpenGateAsync(sample, "a");
        (int Status, string Body) done = await held;
        (int Status, string Body) after = await AgentHttp.GetAsync(b);

        await Assert.That(refused.status).IsEqualTo(503);
        await Assert.That(_Message(refused.body)).Contains("agent.connections");
        await Assert.That(done.Status).IsEqualTo(200);
        await Assert.That(after.Status).IsEqualTo(200);

        // A body above agent.requestSize is refused before the pipeline sees it.
        await sample.SetSettingAsPersonAsync("agent.requestSize", "1 KiB");
        (int Status, string Body) big = await AgentHttp.PostAsync(b, "profiles.create", "{\"name\":\"" + new string('a', 2_000) + "\"}");
        await Assert.That(big.Status).IsEqualTo(413);
        await Assert.That(_Message(big.Body)).Contains("agent.requestSize");
    }

    [Test]
    [Property("Card", "TEST-AGENT-LIMIT-CONNECTIONS")]
    public async Task ConnectionsAtOverAndOff()
    {
        await using InProcessSample sample = await _StartAsync(("agent.connections", "2"), ("agent.connectionWait", "1 ms"));
        using HttpClient one = AgentHttp.Client(sample);
        using HttpClient two = AgentHttp.Client(sample);
        using HttpClient three = AgentHttp.Client(sample);

        Task<(int Status, string Body)> first = _HoldAsync(one, "c1");
        Task<(int Status, string Body)> second = _HoldAsync(two, "c2");
        await AgentHttp.UntilSlotsAsync(sample, 2);
        (int Status, string Body) refused = await AgentHttp.GetAsync(three);
        await AgentHttp.OpenGateAsync(sample, "c1");
        await AgentHttp.OpenGateAsync(sample, "c2");

        await Assert.That(refused.Status).IsEqualTo(503);
        await Assert.That(_Message(refused.Body)).Contains("All 2 agent connections (setting agent.connections)");
        await Assert.That((await first).Status).IsEqualTo(200);
        await Assert.That((await second).Status).IsEqualTo(200);

        // Off: 40 held clients are all served.
        await sample.SetSettingAsPersonAsync("agent.connections", "off");
        HttpClient[] clients = [.. Enumerable.Range(0, 40).Select(_ => AgentHttp.Client(sample))];
        try
        {
            Task<(int Status, string Body)>[] holds = [.. clients.Select((client, index) => _HoldAsync(client,
                Invariant($"g{index}")))];
            await AgentHttp.UntilSlotsAsync(sample, 40);
            for (int index = 0; index < 40; index++)
            {
                await AgentHttp.OpenGateAsync(sample, Invariant($"g{index}"));
            }

            (int Status, string Body)[] answers = await Task.WhenAll(holds);
            await Assert.That(answers.All(static answer => answer.Status == 200)).IsTrue();
        }
        finally
        {
            foreach (HttpClient client in clients)
            {
                client.Dispose();
            }
        }
    }

    [Test]
    [Property("Card", "TEST-AGENT-LIMIT-CONNECTION-WAIT")]
    public async Task ConnectionWaitAtOverAndOff()
    {
        await using InProcessSample sample = await _StartAsync(("agent.connections", "1"), ("agent.connectionWait", "1 s"));
        using HttpClient holder = AgentHttp.Client(sample);
        using HttpClient waiter = AgentHttp.Client(sample);

        // The slot frees after 0.5 s: the waiter is served (real time, as the card demands).
        Task<(int Status, string Body)> held = _HoldAsync(holder, "w1");
        await AgentHttp.UntilSlotsAsync(sample, 1);
        Task<(int Status, string Body)> served = AgentHttp.GetAsync(waiter);
        await Task.Delay(TimeSpan.FromMilliseconds(500), TimeProvider.System);
        await AgentHttp.OpenGateAsync(sample, "w1");
        await Assert.That((await served).Status).IsEqualTo(200);
        _ = await held;

        // The slot stays taken: 503 after 1 s naming agent.connectionWait.
        Task<(int Status, string Body)> stays = _HoldAsync(holder, "w2");
        await AgentHttp.UntilSlotsAsync(sample, 1);
        (int Status, string Body) refused = await AgentHttp.GetAsync(waiter);
        await AgentHttp.OpenGateAsync(sample, "w2");
        _ = await stays;
        await Assert.That(refused.Status).IsEqualTo(503);
        await Assert.That(_Message(refused.Body)).Contains("agent.connectionWait");

        // Off: a waiter is served when the slot frees after 3 s.
        await sample.SetSettingAsPersonAsync("agent.connectionWait", "off");
        Task<(int Status, string Body)> third = _HoldAsync(holder, "w3");
        await AgentHttp.UntilSlotsAsync(sample, 1);
        Task<(int Status, string Body)> patient = AgentHttp.GetAsync(waiter);
        await Task.Delay(TimeSpan.FromSeconds(3), TimeProvider.System);
        await AgentHttp.OpenGateAsync(sample, "w3");
        await Assert.That((await patient).Status).IsEqualTo(200);
        _ = await third;
    }

    [Test]
    [Property("Card", "TEST-AGENT-LIMIT-REQUEST-BYTES")]
    public async Task RequestSizeAtOverChunkedAndOff()
    {
        await using InProcessSample sample = await _StartAsync(("agent.requestSize", "1 KiB"));
        int port = sample.App.Address.Port;
        using HttpClient client = AgentHttp.Client(sample);

        // Exactly 1,024 bytes: the pipeline reads and answers it (the profile name rule refuses the name, not the
        // size).
        string exact = "{\"name\":\"" + new string('a', 1_024 - 11) + "\"}";
        (int Status, string Body) atLimit = await AgentHttp.PostAsync(client, "profiles.create", exact);

        // 1,025 bytes with a length, and the same sent chunked.
        string over = "{\"name\":\"" + new string('a', 1_025 - 11) + "\"}";
        (int Status, string Body) withLength = await RawHttp.ExchangeAsync(port, (stream, token) => _WriteAsync(stream,
            _Head(port,
            Invariant($"Content-Length: {over.Length}")) + over, token), TimeSpan.FromSeconds(10));
        (int Status, string Body) chunked = await RawHttp.ExchangeAsync(port, (stream, token) => _WriteAsync(stream,
            _Head(port,
            "Transfer-Encoding: chunked") + Invariant($"{over.Length:x}\r\n{over}\r\n0\r\n\r\n"), token), TimeSpan.FromSeconds(10));

        await Assert.That(exact.Length).IsEqualTo(1_024);
        await Assert.That(atLimit.Status).IsNotEqualTo(413);
        await Assert.That(atLimit.Body).Contains("\"ok\":false");
        foreach ((int status, string body) in ((int, string)[])[withLength, chunked])
        {
            await Assert.That(status).IsEqualTo(413);
            await Assert.That(_Message(body)).Contains("agent.requestSize");
            await Assert.That(_Message(body)).Contains("1 KiB");
        }

        // Off: 5 MiB reach the pipeline, whose own parameter limit answers.
        await sample.SetSettingAsPersonAsync("agent.requestSize", "off");
        (int Status, string Body) large = await AgentHttp.PostAsync(client, "profiles.create", "{\"name\":\"" + new string('a', 5 * 1_048_576)
            + "\"}");
        await Assert.That(large.Status).IsNotEqualTo(413);
        await Assert.That(_Message(large.Body)).Contains("commands.parametersSize");
    }

    [Test]
    [Property("Card", "TEST-AGENT-LIMIT-REQUEST-TIME")]
    public async Task RequestTimeAtStallAndOff()
    {
        await using InProcessSample sample = await _StartAsync(("agent.requestTime", "1 s"));
        int port = sample.App.Address.Port;
        string body = "{}" + new string(' ', 98);
        string head = _Head(port, "Content-Length: 100", "profiles.list");

        (int Status, string Body) quick = await RawHttp.ExchangeAsync(port, (stream, token) => _WriteAsync(stream, head
            + body, token),
            TimeSpan.FromSeconds(10));
        (int Status, string Body) stalled = await RawHttp.ExchangeAsync(port, async (stream, token) =>
        {
            await _WriteAsync(stream, head + "{", token);
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
        }, TimeSpan.FromSeconds(10));

        await Assert.That(body.Length).IsEqualTo(100);
        await Assert.That(quick.Status).IsEqualTo(200);
        await Assert.That(stalled.Status).IsEqualTo(408);
        await Assert.That(_Message(stalled.Body)).Contains("agent.requestTime");

        // Off: a body sent over 3 s is answered (real time, as the card demands).
        await sample.SetSettingAsPersonAsync("agent.requestTime", "off");
        (int Status, string Body) slow = await RawHttp.ExchangeAsync(port, async (stream, token) =>
        {
            await _WriteAsync(stream, head + "{", token);
            await Task.Delay(TimeSpan.FromSeconds(3), TimeProvider.System, token);
            await _WriteAsync(stream, body[1..], token);
        }, TimeSpan.FromSeconds(20));
        await Assert.That(slow.Status).IsEqualTo(200);
    }

    /// <summary>A read command that waits 30 s on its token: only the request time can end it early.</summary>
    private static readonly CommandDefinition<SlowWaitParameters, Done> _SlowWait = new("test.slow.wait", "Waits on its token.", CommandKind.Read);

    [Test]
    public async Task RequestTimeEndsARunningCommandWith408()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync(configure: static builder =>
            builder.Core.Commands.Add(_SlowWait, static async (_, context) =>
            {
                await Task.Delay(TimeSpan.FromSeconds(30), context.Cancellation);
                return CommandResult.Ok<Done>(new());
            }, "Test Owner"), arguments: RestArguments.WithAgentPlugin);
        await sample.AcceptLicensesAsync();
        await sample.SetSettingAsPersonAsync("agent.requestTime", "1 s");
        HttpClient client = AgentHttp.Client(sample);

        Stopwatch watch = Stopwatch.StartNew();
        (int Status, string Body) slow = await AgentHttp.PostAsync(client, "test.slow.wait", "{}");
        TimeSpan took = watch.Elapsed;

        await Assert.That(slow.Status).IsEqualTo(408);
        await Assert.That(_Message(slow.Body)).StartsWith("The request did not finish within 1 s");
        await Assert.That(_Message(slow.Body)).Contains("agent.requestTime");
        await Assert.That(took).IsLessThan(TimeSpan.FromSeconds(10));
    }

    [Test]
    [Property("Card", "TEST-AGENT-LIMIT-CLIENTS")]
    public async Task ClientsListedAtOverReleaseAndOff()
    {
        await using InProcessSample sample = await _StartAsync(("agent.clientsListed", "2"));
        HttpClient a = AgentHttp.Client(sample);
        HttpClient d = AgentHttp.Client(sample);
        using HttpClient b = AgentHttp.Client(sample);
        using HttpClient c = AgentHttp.Client(sample);

        _ = await AgentHttp.GetAsync(a);
        _ = await AgentHttp.GetAsync(b);
        (int Status, string Body) servedC = await AgentHttp.GetAsync(c);
        using (JsonDocument list = await AgentHttp.InProcessAsync(sample, "agents.list"))
        {
            await Assert.That(list.RootElement.GetProperty("entries").GetArrayLength()).IsEqualTo(2);
        }

        await Assert.That(servedC.Status).IsEqualTo(200);
        await Assert.That(await AgentHttp.FieldAsync(sample, "agentClients")).IsEqualTo(2);
        await Assert.That(await AgentHttp.FieldAsync(sample, "agentClientsUnlisted")).IsEqualTo(1);

        // D is the second unlisted client: no second Warning; C's second request does not count twice.
        _ = await AgentHttp.GetAsync(d);
        _ = await AgentHttp.GetAsync(c);
        string[] warnings = [.. sample.Composition.Messages.Read()
            .Where(static entry => entry.Type == MessageType.Warning && entry.Text.Contains("agent.clientsListed", StringComparison
                .Ordinal))
            .Select(static entry => entry.Text)];
        await Assert.That(await AgentHttp.FieldAsync(sample, "agentClientsUnlisted")).IsEqualTo(2);
        await Assert.That(warnings.Length).IsEqualTo(1);
        await Assert.That(warnings[0]).Contains("2");

        // A closes; C's next request moves it into the list; D closes and nothing stays unlisted.
        a.Dispose();
        await AgentHttp.UntilClientsAsync(sample, static clients => clients.Count == 1, "A left the list");
        _ = await AgentHttp.GetAsync(c);
        await Assert.That(await AgentHttp.FieldAsync(sample, "agentClients")).IsEqualTo(2);
        await Assert.That(await AgentHttp.FieldAsync(sample, "agentClientsUnlisted")).IsEqualTo(1);
        d.Dispose();
        await AgentHttp.UntilClientsAsync(sample, static clients => clients.Unlisted == 0, "D left the unlisted count");

        // Off: 40 more clients are all listed.
        await sample.SetSettingAsPersonAsync("agent.clientsListed", "off");
        HttpClient[] many = [.. Enumerable.Range(0, 40).Select(_ => AgentHttp.Client(sample))];
        try
        {
            _ = await Task.WhenAll(many.Select(static client => AgentHttp.GetAsync(client)));
            await Assert.That(await AgentHttp.FieldAsync(sample, "agentClients")).IsEqualTo(42);
            await Assert.That(await AgentHttp.FieldAsync(sample, "agentClientsUnlisted")).IsEqualTo(0);
        }
        finally
        {
            foreach (HttpClient client in many)
            {
                client.Dispose();
            }
        }
    }

    [Test]
    public async Task BoundedBodyBufferReturnsEveryRentedArrayOnceAcrossGrowthAndCancellation()
    {
        TrackingBytePool normalPool = new();
        byte[] payload = [.. Enumerable.Range(0, 100).Select(static i => (byte)(i & 0xFF))];
        using (BoundedBodyBuffer buffer = new(normalPool, initialCapacity: 8))
        {
            using MemoryStream stream = new(payload);
            int read = await buffer.ReadAsync(stream, bound: 256, CancellationToken.None);
            await Assert.That(read).IsEqualTo(payload.Length);
            await Assert.That(buffer.Buffer.AsSpan(0, read).ToArray()).IsEquivalentTo(payload,
                CollectionOrdering.Matching);
        }

        await Assert.That(normalPool.RentCount).IsGreaterThan(1);
        await Assert.That(normalPool.DoubleReturnCount).IsEqualTo(0);
        await Assert.That(normalPool.ActiveLeaseCount).IsEqualTo(0);

        TrackingBytePool cancelPool = new();
        using CancellationTokenSource cts = new();
        await using CancelAfterGrowthStream cancelingStream = new(cts, bytesBeforeCancel: 24);
        using (BoundedBodyBuffer buffer = new(cancelPool, initialCapacity: 8))
        {
            _ = await Assert.That(async () => await buffer.ReadAsync(cancelingStream, bound: 256, cts.Token))
                .Throws<OperationCanceledException>();
        }

        await Assert.That(cancelPool.RentCount).IsGreaterThan(1);
        await Assert.That(cancelPool.DoubleReturnCount).IsEqualTo(0);
        await Assert.That(cancelPool.ActiveLeaseCount).IsEqualTo(0);
    }

    /// <summary>An <see cref="System.Buffers.ArrayPool{T}"/> that tracks every active lease and flags double
    /// returns.</summary>
    private sealed class TrackingBytePool : System.Buffers.ArrayPool<byte>
    {
        private readonly Lock _Lock = new();
        private readonly HashSet<byte[]> _Active = new(ReferenceEqualityComparer.Instance);
        private int _RentCount;
        private int _DoubleReturnCount;

        public int RentCount => Volatile.Read(ref _RentCount);

        public int DoubleReturnCount => Volatile.Read(ref _DoubleReturnCount);

        public int ActiveLeaseCount
        {
            get
            {
                lock (_Lock)
                {
                    return _Active.Count;
                }
            }
        }

        public override byte[] Rent(int minimumLength)
        {
            byte[] array = new byte[Math.Max(1, minimumLength)];
            lock (_Lock)
            {
                _ = _Active.Add(array);
                _RentCount++;
            }

            return array;
        }

        public override void Return(byte[] array, bool clearArray = false)
        {
            lock (_Lock)
            {
                if (!_Active.Remove(array))
                {
                    _DoubleReturnCount++;
                }
            }
        }
    }

    /// <summary>A stream that yields <paramref name="bytesBeforeCancel"/> bytes in small chunks, then
    /// cancels.</summary>
    /// <param name="cts">The cancellation source triggered once enough bytes were delivered.</param>
    /// <param name="bytesBeforeCancel">Total bytes delivered before cancellation.</param>
    private sealed class CancelAfterGrowthStream(CancellationTokenSource cts, int bytesBeforeCancel) : Stream
    {
        private int _Delivered;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer,
            CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            if (_Delivered >= bytesBeforeCancel)
            {
                await cts.CancelAsync();
                cancellationToken.ThrowIfCancellationRequested();
            }

            int take = Math.Min(8, Math.Min(buffer.Length, bytesBeforeCancel - _Delivered));
            buffer.Span[..take].Fill(0x41);
            _Delivered += take;
            return take;
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>A POST head with the loopback host.</summary>
    /// <param name="port">The port.</param>
    /// <param name="lengthHeader">The length or transfer header.</param>
    /// <param name="command">The command.</param>
    /// <returns>The head with the blank line.</returns>
    private static string _Head(int port, string lengthHeader, string command = "profiles.create") =>
        Invariant($"POST /api/commands/{command} HTTP/1.1\r\nHost: 127.0.0.1:{port}\r\nContent-Type: application/json\r\n{lengthHeader}\r\n\r\n");

    /// <summary>Writes ASCII text.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="text">The text.</param>
    /// <param name="token">Cancels the write.</param>
    /// <returns>A task.</returns>
    private static async Task _WriteAsync(Stream stream, string text, CancellationToken token)
    {
        await stream.WriteAsync(Encoding.ASCII.GetBytes(text), token);
        await stream.FlushAsync(token);
    }
}

/// <summary>The parameters of <c>test.slow.wait</c>: none.</summary>
public sealed record SlowWaitParameters;
