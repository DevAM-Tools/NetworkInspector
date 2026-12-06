// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests;

using StaleStack = FB.Stack<FB.UdpLayer, FB.Stack<FB.IPv4LayerWithAutoIpId, FB.StatelessStack<FB.EthernetLayer,
    FB.StackEnd>>>;

/// <summary>
/// Multi-thread stress test for the lock-free
/// <see cref="Session{TStack,TTrailer,TInterceptor}"/> pool.
/// </summary>
/// <remarks>
/// <para>
/// Verifies that concurrent rent-and-return cycles across more threads than
/// the pool capacity (8) do not corrupt session state or produce invalid wire
/// output. The pool is implemented as a fixed-size slot array reconciled with
/// <see cref="Interlocked.Exchange{T}(ref T, T)"/> /
/// <see cref="Interlocked.CompareExchange{T}(ref T, T, T)"/>; this test is the
/// explicit harness that guards against returns racing with concurrent rents.
/// </para>
/// <para>
/// Strategy: 16 threads (2× pool capacity) each rent a session, build one
/// small UDP frame, validate the IPv4 header bytes, then return the session.
/// They repeat for 200 iterations each, starting simultaneously via a
/// <see cref="CountdownEvent"/> barrier so contention is maximal.  Any frame
/// with wrong header bytes or build failure increments a shared failure counter.
/// </para>
/// </remarks>
[NotInParallel(nameof(SessionPoolStressTests))]
internal sealed class SessionPoolStressTests
{
    #region Endpoints and wire sizes

    /// <summary>Destination MAC address of every frame.</summary>
    private static readonly MacAddress _DstMac = MacAddress.FromBytes([0x00, 0x11, 0x22, 0x33, 0x44, 0x55]);

    /// <summary>Source MAC address of every frame.</summary>
    private static readonly MacAddress _SrcMac = MacAddress.FromBytes([0x66, 0x77, 0x88, 0x99, 0xAA, 0xBB]);

    /// <summary>Source IPv4 address (10.0.0.1) of every frame.</summary>
    private static readonly IPv4Address _SrcIp4 = IPv4Address.FromBytes([10, 0, 0, 1]);

    /// <summary>Destination IPv4 address (10.0.0.2) of every frame.</summary>
    private static readonly IPv4Address _DstIp4 = IPv4Address.FromBytes([10, 0, 0, 2]);

    /// <summary>Ethernet header size without FCS, in bytes.</summary>
    private const int _EthHeaderSize = 14;

    /// <summary>IPv4 header size without options, in bytes.</summary>
    private const int _IPv4HeaderSize = 20;

    /// <summary>UDP header size, in bytes.</summary>
    private const int _UdpHeaderSize = 8;

    #endregion

    #region Rent and return under contention

    /// <summary>
    /// Sixteen threads (twice the pool capacity) released together each open, build and dispose 200 sessions of one
    /// stack: every build succeeds with the expected frame length and an intact IPv4 version/IHL byte, and every
    /// thread finishes within 30 seconds.
    /// </summary>
    [Test]
    public async Task SessionPoolConcurrentRentAndReturnProducesValidFrames()
    {
        EthernetLayer eth = new(_DstMac, _SrcMac);
        IPv4LayerWithAutoIpId ip = new(_SrcIp4, _DstIp4, initialIdentification: 0, dontFragment: true);
        UdpLayer udp = new(srcPort: 1234, dstPort: 5678, checksum: Auto.Explicit((ushort)0));

        StatefulCreatedStack<
            Stack<UdpLayer,
                Stack<IPv4LayerWithAutoIpId,
                    StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer,
            NoInterceptor> stack = StatefulFrameStack.CreateForSession(
                FrameStack.Start(eth).Then(ip).Then(udp));

        const int Threads = 16; // intentionally 2× pool capacity
        const int Iterations = 200;

        int failCount = 0;
        using CountdownEvent barrier = new(Threads);
        Thread[] threads = new Thread[Threads];

        for (int t = 0; t < Threads; t++)
        {
            threads[t] = new Thread(() =>
            {
                // All threads start simultaneously to maximise pool contention.
                barrier.Signal();
                barrier.Wait();

                byte[] payload = [0xDE, 0xAD, 0xBE, 0xEF];
                int expectedFrameLen = _EthHeaderSize + _IPv4HeaderSize + _UdpHeaderSize + payload.Length;
                byte[] buf = new byte[expectedFrameLen];

                for (int i = 0; i < Iterations; i++)
                {
                    using Session<
                        Stack<UdpLayer,
                            Stack<IPv4LayerWithAutoIpId,
                                StatelessStack<EthernetLayer, StackEnd>>>,
                        NoTrailer,
                        NoInterceptor> session = stack.OpenSession();

                    using StatefulFrameSequence<
                        Stack<UdpLayer,
                            Stack<IPv4LayerWithAutoIpId,
                                StatelessStack<EthernetLayer, StackEnd>>>,
                        NoTrailer,
                        NoInterceptor> seq = session.NextPacket(payload);

                    bool wrote = seq.MoveNext(buf, out int written);

                    // Validate: build must succeed and produce the expected frame size.
                    if (!wrote || written != expectedFrameLen || seq.Status != BuildStatus.Success)
                    {
                        Interlocked.Increment(ref failCount);
                        continue;
                    }

                    // Validate IP version + IHL byte (0x45 = version 4, header length 5).
                    if (buf[_EthHeaderSize] != 0x45)
                    {
                        Interlocked.Increment(ref failCount);
                    }
                }
            })
            {
                IsBackground = true,
                Name = Invariant($"SessionPool-Stress-{t}"),
            };
        }

        foreach (Thread t in threads)
        {
            t.Start();
        }

        foreach (Thread t in threads)
        {
            // A 30-second join timeout is generous; the test should complete in < 1 s.
            // Assert the join succeeded — a false return indicates a hung thread.
            bool joined = t.Join(TimeSpan.FromSeconds(30));
            await Assert.That(joined).IsTrue();
        }

        await Assert.That(failCount).IsEqualTo(0);
    }

    #endregion

    #region Stale handles across threads

    /// <summary>Marker interceptor that gives the stale-handle stress test its own session pool.</summary>
    private readonly struct StaleHandleStressMarker : IFrameInterceptor
    {
        /// <inheritdoc />
        public void OnHeaderWritten<TLayer>(in TLayer layer, scoped Span<byte> headerSlice)
            where TLayer : struct, IProtocolLayer
        {
        }

        /// <inheritdoc />
        public void OnFrameComplete(scoped Span<byte> frame)
        {
        }
    }

    /// <summary>
    /// Eight threads open and dispose sessions of one shape while the pooled internals travel between them.  Each
    /// thread publishes its disposed handle and probes the handle another thread published: every probe of a
    /// disposed handle (<c>HeaderSize</c>, <c>TrailerSize</c>, <c>MaxFrameSize</c>) throws
    /// <see cref="ObjectDisposedException"/>, even when another thread has re-rented the internals, and every live
    /// handle reads the right header size.
    /// </summary>
    [Test]
    public async Task DisposedHandlesThrowWhileInternalsAreReRentedOnOtherThreads()
    {
        StatefulCreatedStack<
            Stack<UdpLayer, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer, StackEnd>>>,
            NoTrailer,
            StaleHandleStressMarker> stack = StatefulFrameStack.CreateForSession<
                Stack<UdpLayer, Stack<IPv4LayerWithAutoIpId, StatelessStack<EthernetLayer, StackEnd>>>,
                StaleHandleStressMarker>(
                FrameStack.Start(new EthernetLayer(_DstMac, _SrcMac))
                    .Then(new IPv4LayerWithAutoIpId(_SrcIp4, _DstIp4))
                    .Then(new UdpLayer(1, 2)),
                new());
        const int Threads = 8;
        const int Iterations = 300;
        const int ExpectedHeader = _EthHeaderSize + _IPv4HeaderSize + _UdpHeaderSize;
        Session<StaleStack, NoTrailer, StaleHandleStressMarker>?[] published =
            new Session<StaleStack, NoTrailer, StaleHandleStressMarker>?[Threads];
        int failures = 0;
        int probes = 0;
        using CountdownEvent barrier = new(Threads);
        Thread[] threads = new Thread[Threads];

        for (int t = 0; t < Threads; t++)
        {
            int self = t;
            threads[t] = new Thread(() =>
            {
                barrier.Signal();
                barrier.Wait();
                for (int i = 0; i < Iterations; i++)
                {
                    Session<StaleStack, NoTrailer, StaleHandleStressMarker> session =
                        stack.OpenSession();
                    if (session.HeaderSize != ExpectedHeader)
                    {
                        Interlocked.Increment(ref failures);
                    }

                    session.Dispose();
                    Volatile.Write(ref published[self], session);

                    // Probe a handle another thread disposed; its internals may be live in a third session now.
                    Session<StaleStack, NoTrailer, StaleHandleStressMarker>? other =
                        Volatile.Read(ref published[(self + 1) % Threads]);
                    if (other is not null)
                    {
                        Interlocked.Increment(ref probes);
                        if (!_ThrowsDisposed(() => _ = other.HeaderSize)
                            || !_ThrowsDisposed(() => _ = other.TrailerSize)
                            || !_ThrowsDisposed(() => _ = other.MaxFrameSize))
                        {
                            Interlocked.Increment(ref failures);
                        }
                    }
                }
            })
            {
                IsBackground = true,
                Name = Invariant($"SessionPool-StaleHandle-{t}"),
            };
        }

        foreach (Thread t in threads)
        {
            t.Start();
        }

        foreach (Thread t in threads)
        {
            bool joined = t.Join(TimeSpan.FromSeconds(30));
            await Assert.That(joined).IsTrue();
        }

        await Assert.That(failures).IsEqualTo(0);
        await Assert.That(probes).IsGreaterThan(0);
    }

    /// <summary>
    /// Returns <c>true</c> when <paramref name="read"/> throws <see cref="ObjectDisposedException"/>.
    /// </summary>
    /// <param name="read">The property read to probe.</param>
    /// <returns><c>true</c> when the read throws <see cref="ObjectDisposedException"/>; <c>false</c> when it
    /// returns.</returns>
    private static bool _ThrowsDisposed(Action read)
    {
        try
        {
            read();
            return false;
        }
        catch (ObjectDisposedException)
        {
            return true;
        }
    }

    #endregion

    #region Isolation between stacks

    /// <summary>Marker interceptor that gives the cross-talk stress test its own session pool.</summary>
    private readonly struct CrossTalkStressMarker : IFrameInterceptor
    {
        /// <inheritdoc />
        public void OnHeaderWritten<TLayer>(in TLayer layer, scoped Span<byte> headerSlice)
            where TLayer : struct, IProtocolLayer
        {
        }

        /// <inheritdoc />
        public void OnFrameComplete(scoped Span<byte> frame)
        {
        }
    }

    /// <summary>
    /// Sixteen workers on <see cref="Parallel.For(int, int, ParallelOptions, Action{int})"/> (at most eight at once)
    /// each
    /// own a stack of the same shape with their own IPv4 Identification seed, UDP source port and payload, and
    /// repeatedly rent a session from the shared pool, emit three packets and dispose it.  Every packet carries exactly
    /// its worker's bytes (Identification seed, seed + 1, seed + 2; source port; payload), so a session that started
    /// from another worker's stack, kept another session's counter, or wrote into another worker's frame fails.
    /// </summary>
    [Test]
    public async Task ConcurrentSessionsOfDifferentStacksDoNotCrossTalk()
    {
        const int Workers = 16;
        const int Iterations = 40;
        const int PacketsPerSession = 3;
        const int FrameLength = _EthHeaderSize + _IPv4HeaderSize + _UdpHeaderSize + 3;
        int failures = 0;
        int packets = 0;

        Parallel.For(0, Workers, new ParallelOptions { MaxDegreeOfParallelism = 8 }, worker =>
        {
            ushort seed = (ushort)(worker * 1000);
            ushort srcPort = (ushort)(10_000 + worker);
            StatefulCreatedStack<StaleStack, NoTrailer, CrossTalkStressMarker> stack =
                StatefulFrameStack.CreateForSession<StaleStack, CrossTalkStressMarker>(
                    FrameStack.Start(new EthernetLayer(_DstMac, _SrcMac))
                        .Then(new IPv4LayerWithAutoIpId(_SrcIp4, _DstIp4, initialIdentification: seed))
                        .Then(new UdpLayer(srcPort, 5678)),
                    new());
            byte[] frame = new byte[FrameLength];

            for (int i = 0; i < Iterations; i++)
            {
                using Session<StaleStack, NoTrailer, CrossTalkStressMarker> session = stack.OpenSession();
                for (int k = 0; k < PacketsPerSession; k++)
                {
                    byte[] payload = [(byte)worker, (byte)i, (byte)k];
                    using StatefulFrameSequence<StaleStack, NoTrailer, CrossTalkStressMarker> seq = session.NextPacket(
                        payload);
                    bool wrote = seq.MoveNext(frame, out int written);
                    bool exact = wrote
                        && written == FrameLength
                        && seq.Status == BuildStatus.Success
                        && BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(_EthHeaderSize + 4, 2)) == (ushort)(seed
                            + k)
                        && BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(_EthHeaderSize + _IPv4HeaderSize, 2))
                            == srcPort
                        && frame.AsSpan(_EthHeaderSize + _IPv4HeaderSize + _UdpHeaderSize).SequenceEqual(payload);
                    if (!exact)
                    {
                        Interlocked.Increment(ref failures);
                    }

                    Interlocked.Increment(ref packets);
                }
            }
        });

        await Assert.That(failures).IsEqualTo(0);
        await Assert.That(packets).IsEqualTo(Workers * Iterations * PacketsPerSession);
    }

    #endregion
}
