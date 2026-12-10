// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core.Tests;

/// <summary>
/// Persistent stack-level <see cref="IFieldObserver"/> registration and idempotent removal on <see cref="Stack"/>:
/// delivery without per-parse observers, fault isolation with sibling stack and per-parse observers, display-text
/// gating in tree-free parses, zero per-parse overhead once removed, and thread safety under concurrent updates.
/// </summary>
internal sealed class FieldObserverStackTests
{
    #region Helpers

    /// <summary>Builds a minimal stack with one protocol emitting fields <c>obs.a</c> (with gated custom text) and
    /// <c>obs.b</c>.</summary>
    private static (Stack Stack, ObserverTestProtocol Protocol, ProtocolId ProtocolId) _CreateStack()
    {
        using SettingsManager settings = new();
        StackBuilder builder = new(settings, new FrameInterfaceRegistry());
        ObserverTestProtocol protocol = new();
        ProtocolId protocolId = builder.RegisterProtocol(protocol);
        protocol.RegisterFields(builder, protocolId);
        return (builder.Build(), protocol, protocolId);
    }

    /// <summary>Creates a valid 8-byte frame bound to <paramref name="stack"/>'s interface registry.</summary>
    private static Frame _Frame(Stack stack, int id) =>
        Frame.Create(
            id,
            Timestamp.FromSecs(id + 1),
            new byte[8],
            LinkType.Ethernet,
            FrameInterfaceId.Invalid,
            stack.FrameInterfaceRegistry).Value;

    #endregion

    #region Card tests

    [Test]
    [Property("Card", "TEST-FIELD-OBSERVER-STACK")]
    public async Task PersistentStackObserverLifecycleIsolationRemovalAndZeroAllocAfterRemoval()
    {
        (Stack stack, ObserverTestProtocol protocol, ProtocolId protocolId) = _CreateStack();
        using (stack)
        {
            RecordingObserver persistent = new("p1");
            FieldObserverRegistration firstReg = stack.RegisterFieldObserver(
                persistent, FieldWatch.Only(stack, protocol.FieldA));

            await Assert.That(firstReg.IsValid).IsTrue();
            await Assert.That(stack.FieldObserverCount).IsEqualTo(1);

            ParseOptions plainOptions = new(FieldTreeMode.Build, firstProtocol: protocolId);
            bool parsed0 = Packet.TryParse(0, stack, _Frame(stack, 0), in plainOptions, out Packet? packet0, out _);
            bool parsed1 = Packet.TryParse(1, stack, _Frame(stack, 1), in plainOptions, out Packet? packet1, out _);

            await Assert.That(parsed0).IsTrue();
            await Assert.That(parsed1).IsTrue();
            await Assert.That(packet0!.ErrorCount).IsEqualTo(0);
            await Assert.That(packet1!.ErrorCount).IsEqualTo(0);
            await Assert.That(persistent.Events).IsEquivalentTo(
            [
                "p1:begin:0",
                "p1:field:0",
                "p1:end:0:True",
                "p1:begin:1",
                "p1:field:1",
                "p1:end:1:True",
            ]);
            await Assert.That(persistent.VisitedFields).IsEquivalentTo([protocol.FieldA, protocol.FieldA]);

            // Register a second failing stack observer and parse with an additional per-parse observer.
            RecordingObserver failing = new("bad") { ThrowOnField = true };
            FieldObserverRegistration failingReg = stack.RegisterFieldObserver(
                failing, FieldWatch.Only(stack, protocol.FieldA));
            RecordingObserver perParse = new("per");
            ParseObserver[] perParseArray =
            [
                new() { Observer = perParse, Watch = FieldWatch.Only(stack, protocol.FieldA) },
            ];
            ParseOptions combinedOptions = new(
                FieldTreeMode.Build, observers: perParseArray, firstProtocol: protocolId);

            bool parsed2 = Packet.TryParse(2, stack, _Frame(stack, 2), in combinedOptions, out Packet? packet2, out _);

            await Assert.That(parsed2).IsTrue();
            await Assert.That(packet2!.ErrorCount).IsGreaterThan(0);
            await Assert.That(persistent.Events.Last()).IsEqualTo("p1:end:2:False");
            await Assert.That(perParse.Events.Last()).IsEqualTo("per:end:2:False");
            await Assert.That(failing.Events.Last()).IsEqualTo("bad:end:2:False");

            // Remove both persistent observers; removing an already-removed handle is a safe no-op.
            bool removedFirst = stack.RemoveFieldObserver(firstReg);
            bool removedFirstAgain = stack.RemoveFieldObserver(firstReg);
            failingReg.Dispose();
            bool removedFailingAgain = stack.RemoveFieldObserver(failingReg);

            await Assert.That(removedFirst).IsTrue();
            await Assert.That(removedFirstAgain).IsFalse();
            await Assert.That(removedFailingAgain).IsFalse();
            await Assert.That(stack.FieldObserverCount).IsEqualTo(0);

            int p1CountBefore = persistent.Events.Count;
            int badCountBefore = failing.Events.Count;
            bool parsed3 = Packet.TryParse(
                3, stack, _Frame(stack, 3), in plainOptions, out Packet? recycleTarget, out _);
            await Assert.That(parsed3).IsTrue();
            await Assert.That(persistent.Events.Count).IsEqualTo(p1CountBefore);
            await Assert.That(failing.Events.Count).IsEqualTo(badCountBefore);

            // Verify zero per-parse heap allocations after all persistent observers are removed (recycled Skip parse).
            ParseOptions skipOptions = new(FieldTreeMode.Skip, firstProtocol: protocolId);
            Frame frame = _Frame(stack, 3);
            _ = Packet.TryParse(recycleTarget!, 3, stack, frame, in skipOptions, out _);

            long minBytes = long.MaxValue;
            for (int round = 0; round < 5; round++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 64; i++)
                {
                    _ = Packet.TryParse(recycleTarget!, 3, stack, frame, in skipOptions, out _);
                }

                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                if (allocated < minBytes)
                {
                    minBytes = allocated;
                }
            }

            await Assert.That(minBytes).IsEqualTo(0);
        }
    }

    #endregion

    #region Code tests

    [Test]
    public async Task RegisterNullObserverThrowsOnBothOverloads()
    {
        (Stack stack, _, _) = _CreateStack();
        using (stack)
        {
            await Assert.That(() => stack.RegisterFieldObserver(null!, FieldWatch.All))
                .Throws<ArgumentNullException>();

            ParseObserver nullEntry = new() { Observer = null, Watch = FieldWatch.All };
            await Assert.That(() => stack.RegisterFieldObserver(in nullEntry))
                .Throws<ArgumentNullException>();
        }
    }

    [Test]
    public async Task RegisterOnDisposedStackThrowsObjectDisposed()
    {
        (Stack stack, _, _) = _CreateStack();
        stack.Dispose();

        RecordingObserver observer = new("disposed");
        await Assert.That(() => stack.RegisterFieldObserver(observer, FieldWatch.All))
            .Throws<ObjectDisposedException>();
    }

    [Test]
    public async Task RemoveDefaultAndForeignHandleReturnsFalse()
    {
        (Stack stackA, ObserverTestProtocol protoA, _) = _CreateStack();
        (Stack stackB, _, _) = _CreateStack();
        using (stackA)
        using (stackB)
        {
            FieldObserverRegistration defaultHandle = default;
            await Assert.That(defaultHandle.IsValid).IsFalse();
            await Assert.That(stackA.RemoveFieldObserver(defaultHandle)).IsFalse();
            defaultHandle.Dispose();

            RecordingObserver observer = new("a");
            FieldObserverRegistration handleA = stackA.RegisterFieldObserver(
                observer, FieldWatch.Only(stackA, protoA.FieldA));

            await Assert.That(stackB.RemoveFieldObserver(handleA)).IsFalse();
            await Assert.That(stackA.FieldObserverCount).IsEqualTo(1);
            await Assert.That(stackA.RemoveFieldObserver(handleA)).IsTrue();
            await Assert.That(stackA.FieldObserverCount).IsEqualTo(0);
        }
    }

    [Test]
    public async Task RegistrationHandleEqualityMatchesIdentity()
    {
        (Stack stack, ObserverTestProtocol protocol, _) = _CreateStack();
        using (stack)
        {
            RecordingObserver observer = new("eq");
            FieldObserverRegistration first = stack.RegisterFieldObserver(
                observer, FieldWatch.Only(stack, protocol.FieldA));
            FieldObserverRegistration second = stack.RegisterFieldObserver(
                observer, FieldWatch.Only(stack, protocol.FieldA));
            FieldObserverRegistration copyOfFirst = first;

            await Assert.That(first == copyOfFirst).IsTrue();
            await Assert.That(first != second).IsTrue();
            await Assert.That(first.Equals((object)copyOfFirst)).IsTrue();
            await Assert.That(first.GetHashCode()).IsEqualTo(copyOfFirst.GetHashCode());

            first.Dispose();
            second.Dispose();
        }
    }

    [Test]
    public async Task StackObserverDisplayTextWatchDeliversCustomTextInSkipMode()
    {
        (Stack stack, ObserverTestProtocol protocol, ProtocolId protocolId) = _CreateStack();
        using (stack)
        {
            RecordingObserver observer = new("txt");
            FieldWatch watchA = FieldWatch.Only(stack, protocol.FieldA);
            using FieldObserverRegistration reg = stack.RegisterFieldObserver(observer, watchA, displayText: watchA);

            ParseOptions skipOptions = new(FieldTreeMode.Skip, firstProtocol: protocolId);
            bool parsed = Packet.TryParse(0, stack, _Frame(stack, 0), in skipOptions, out _, out _);

            await Assert.That(parsed).IsTrue();
            await Assert.That(observer.CustomTexts).IsEquivalentTo(["custom-a"]);
        }
    }

    [Test]
    public async Task ConcurrentRegisterRemoveAndReplayParsesAreThreadSafe()
    {
        (Stack stack, ObserverTestProtocol protocol, ProtocolId protocolId) = _CreateStack();
        using (stack)
        {
            // Seed packet 0 so concurrent replay parses are valid across worker threads.
            Frame frame = _Frame(stack, 0);
            ParseOptions options = new(FieldTreeMode.Skip, firstProtocol: protocolId);
            _ = Packet.TryParse(0, stack, frame, in options, out _, out _);

            using Barrier barrier = new(3);
            FieldWatch watchA = FieldWatch.Only(stack, protocol.FieldA);

            Task mutator1 = Task.Run(() =>
            {
                barrier.SignalAndWait();
                for (int i = 0; i < 200; i++)
                {
                    FieldObserverRegistration reg = stack.RegisterFieldObserver(new NoOpObserver(), watchA);
                    _ = stack.RemoveFieldObserver(reg);
                }
            });

            Task mutator2 = Task.Run(() =>
            {
                barrier.SignalAndWait();
                for (int i = 0; i < 200; i++)
                {
                    using FieldObserverRegistration reg = stack.RegisterFieldObserver(new NoOpObserver(), watchA);
                }
            });

            Task reader = Task.Run(() =>
            {
                barrier.SignalAndWait();
                for (int i = 0; i < 200; i++)
                {
                    bool ok = Packet.TryParse(0, stack, frame, in options, out Packet? packet, out _);
                    if (!ok || packet is null || packet.ErrorCount != 0)
                    {
                        throw new InvalidOperationException("Concurrent replay parse failed.");
                    }
                }
            });

            await Task.WhenAll(mutator1, mutator2, reader);
            await Assert.That(stack.FieldObserverCount).IsEqualTo(0);
        }
    }

    [Test]
    public async Task StackObserverReceivesReplayParsesAndRunsAfterPerParseObservers()
    {
        (Stack stack, ObserverTestProtocol protocol, ProtocolId protocolId) = _CreateStack();
        using (stack)
        {
            List<string> sharedLog = [];
            SharedLogObserver stackObs = new("stack", sharedLog);
            SharedLogObserver perParseObs = new("per", sharedLog);

            using FieldObserverRegistration reg = stack.RegisterFieldObserver(
                stackObs, FieldWatch.Only(stack, protocol.FieldA));

            Frame frame = _Frame(stack, 0);
            ParseObserver[] perParseArray =
            [
                new() { Observer = perParseObs, Watch = FieldWatch.Only(stack, protocol.FieldA) },
            ];
            ParseOptions initialOptions = new(FieldTreeMode.Build, observers: perParseArray, firstProtocol: protocolId);
            bool initialOk = Packet.TryParse(0, stack, frame, in initialOptions, out Packet? initialPacket, out _);

            // Replay the same packet ID with no per-parse observers and verify the persistent stack observer fires.
            ParseOptions replayOptions = new(FieldTreeMode.Skip, firstProtocol: protocolId);
            bool replayOk = Packet.TryParse(0, stack, frame, in replayOptions, out Packet? replayPacket, out _);

            await Assert.That(initialOk).IsTrue();
            await Assert.That(replayOk).IsTrue();
            await Assert.That(initialPacket!.ErrorCount).IsEqualTo(0);
            await Assert.That(replayPacket!.ErrorCount).IsEqualTo(0);
            await Assert.That(sharedLog).IsEquivalentTo(
            [
                "per:begin:0",
                "stack:begin:0",
                "per:field:0",
                "stack:field:0",
                "per:end:0:True",
                "stack:end:0:True",
                "stack:begin:0",
                "stack:field:0",
                "stack:end:0:True",
            ], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task ConcurrentRegisterVsDisposeNeverLeavesObserversPinnedOnDisposedStack()
    {
        for (int round = 0; round < 100; round++)
        {
            (Stack stack, ObserverTestProtocol protocol, _) = _CreateStack();
            FieldWatch watchA = FieldWatch.Only(stack, protocol.FieldA);
            using Barrier barrier = new(2);

            Task registrar = Task.Run(() =>
            {
                barrier.SignalAndWait();
                for (int i = 0; i < 64; i++)
                {
                    try
                    {
                        _ = stack.RegisterFieldObserver(new NoOpObserver(), watchA);
                    }
                    catch (ObjectDisposedException)
                    {
                        break;
                    }
                }
            });

            Task disposer = Task.Run(() =>
            {
                barrier.SignalAndWait();
                stack.Dispose();
            });

            await Task.WhenAll(registrar, disposer);
            await Assert.That(stack.FieldObserverCount).IsEqualTo(0);
            await Assert.That(() => stack.RegisterFieldObserver(new NoOpObserver(), watchA))
                .Throws<ObjectDisposedException>();
        }
    }

    #endregion

    #region Test doubles

    /// <summary>Minimal protocol emitting <c>obs.a</c> (with gated custom text) and <c>obs.b</c>.</summary>
    private sealed class ObserverTestProtocol : IProtocol
    {
        public string Name => "obs";
        public string UiName => "Observer Test";
        public FieldId FieldA { get; private set; }
        public FieldId FieldB { get; private set; }

        public void RegisterFields(StackBuilder builder, ProtocolId protocolId)
        {
            FieldA = builder.RegisterField(protocolId, "obs.a", "A", FieldType.U64);
            FieldB = builder.RegisterField(protocolId, "obs.b", "B", FieldType.U64);
        }

        public ParseResult Parse(in MutField parentField, ReadOnlyMemory<byte> data, in ParseContext context)
        {
            if (parentField.WantsCustomText(FieldA))
            {
                _ = parentField.AppendWithCustomText(FieldA, FieldValue.NewU64(42), "custom-a");
            }
            else
            {
                _ = parentField.Append(FieldA, FieldValue.NewU64(42));
            }

            _ = parentField.Append(FieldB, FieldValue.NewU64(99));
            return data.Length;
        }
    }

    /// <summary>Records lifecycle events, visited field IDs, and observed custom texts.</summary>
    private sealed class RecordingObserver(string name) : IFieldObserver
    {
        public List<string> Events { get; } = [];
        public List<FieldId> VisitedFields { get; } = [];
        public List<string> CustomTexts { get; } = [];
        public bool ThrowOnField { get; init; }

        public void BeginPacket(PacketId id, Timestamp timestamp) =>
            Events.Add(Invariant($"{name}:begin:{id.Value}"));

        public void OnField(in FieldVisit visit)
        {
            Events.Add(Invariant($"{name}:field:{visit.PacketId.Value}"));
            VisitedFields.Add(visit.FieldId);
            if (!visit.CustomText.IsNull)
            {
                CustomTexts.Add(visit.CustomText.AsString);
            }

            if (ThrowOnField)
            {
                throw new InvalidOperationException("stack observer boom");
            }
        }

        public void EndPacket(PacketId id, bool complete) =>
            Events.Add(Invariant($"{name}:end:{id.Value}:{complete}"));
    }

    /// <summary>Records events into a caller-owned shared list to verify relative observer dispatch order.</summary>
    private sealed class SharedLogObserver(string name, List<string> sharedLog) : IFieldObserver
    {
        public void BeginPacket(PacketId id, Timestamp timestamp) =>
            sharedLog.Add(Invariant($"{name}:begin:{id.Value}"));

        public void OnField(in FieldVisit visit) =>
            sharedLog.Add(Invariant($"{name}:field:{visit.PacketId.Value}"));

        public void EndPacket(PacketId id, bool complete) =>
            sharedLog.Add(Invariant($"{name}:end:{id.Value}:{complete}"));
    }

    /// <summary>Thread-safe no-op observer used by concurrent registration/parse tests.</summary>
    private sealed class NoOpObserver : IFieldObserver
    {
        public void BeginPacket(PacketId id, Timestamp timestamp) { }
        public void OnField(in FieldVisit visit) { }
        public void EndPacket(PacketId id, bool complete) { }
    }

    #endregion
}
