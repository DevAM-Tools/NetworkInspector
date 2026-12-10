// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core.Tests;

/// <summary>
/// Tests for <see cref="Packet"/> buffer management, info strings, field access helpers,
/// and prepare-for-reuse behavior beyond recycle integration tests.
/// </summary>
internal sealed class PacketBufferTests
{
    private static Stack _BuildStack()
    {
        using SettingsManager settingsManager = new();
        StackBuilder builder = new(settingsManager, new FrameInterfaceRegistry());
        ProtocolRegistration.RegisterStandardProtocols(builder);
        return builder.Build();
    }

    private static Frame _MakeFrame(Stack stack, byte[] data, int frameId = 1) =>
        Frame.Create(
            frameId,
            Timestamp.FromSecs(frameId),
            data,
            LinkType.Ethernet,
            FrameInterfaceId.Invalid,
            stack.FrameInterfaceRegistry).Value;

    [Test]
    public async Task Buffer_AdditionalBuffers_AreIndexed()
    {
        using Stack stack = _BuildStack();
        byte[] frameData = FrameBuilders.GenerateStaticUdpFrame(128);
        Frame frame = _MakeFrame(stack, frameData);
        Packet packet = new(0, stack, frame, FieldTreeMode.Build);

        byte[] extra1 = [0x01, 0x02];
        byte[] extra2 = [0x03, 0x04, 0x05];
        bool bound1 = packet.TryBindBuffer(extra1, out _, out _);
        int idx1 = packet.BufferCount - 1;
        bool bound2 = packet.TryBindBuffer(extra2, out _, out _);
        int idx2 = packet.BufferCount - 1;
        packet.Seal();
        ReadOnlyMemory<byte>? buf1 = packet.Buffer(1);
        ReadOnlyMemory<byte>? buf2 = packet.Buffer(2);

        await Assert.That(bound1).IsTrue();
        await Assert.That(bound2).IsTrue();
        await Assert.That(idx1).IsEqualTo(1);
        await Assert.That(idx2).IsEqualTo(2);
        await Assert.That(packet.BufferCount).IsEqualTo(3);
        await Assert.That(packet.Buffer(0)!.Value.Length).IsEqualTo(frameData.Length);
        await Assert.That(buf1).IsNotNull();
        await Assert.That(buf2).IsNotNull();
        await Assert.That(buf1!.Value.ToArray()).IsEquivalentTo(extra1);
        await Assert.That(buf2!.Value.ToArray()).IsEquivalentTo(extra2);
        await Assert.That(packet.Buffer(99)).IsNull();
        await Assert.That(packet.Buffer(-1)).IsNull();
        await Assert.That(packet.Buffer(int.MinValue)).IsNull();
    }

    [Test]
    public async Task TryBindBuffer_AfterSeal_DoesNotStore()
    {
        using Stack stack = _BuildStack();
        Frame frame = _MakeFrame(stack, FrameBuilders.GenerateStaticUdpFrame(64));
        Packet packet;
        {
            ParseOptions options = new();
            if (!Packet.TryParse(
                0,
                stack,
                frame,
                in options,
                out Packet? parsed,
                out ParseFailure failure) || parsed is null)
            {
                throw new InvalidOperationException(failure.ToString());
            }

            packet = parsed;
        }

        bool bound = packet.TryBindBuffer(new byte[] { 0x02 }, out _, out BufferBindFailure bindFailure);

        await Assert.That(bound).IsFalse();
        await Assert.That(bindFailure).IsEqualTo(BufferBindFailure.Sealed);
        await Assert.That(packet.BufferCount).IsEqualTo(1);
    }

    [Test]
    public async Task TryBindBuffer_StopsAt255Additional()
    {
        using Stack stack = _BuildStack();
        Frame frame = _MakeFrame(stack, FrameBuilders.GenerateStaticUdpFrame(64));
        Packet packet = new(0, stack, frame);

        bool lastBound = false;
        for (int i = 0; i < 256; i++)
        {
            lastBound = packet.TryBindBuffer(new byte[] { (byte)(i & 0xFF) }, out _, out _);
        }

        await Assert.That(lastBound).IsFalse();
        await Assert.That(packet.BufferCount).IsEqualTo(256);
    }

    [Test]
    public async Task TryBindBufferAtCapIsRefused()
    {
        using Stack stack = _BuildStack();
        Frame frame = _MakeFrame(stack, FrameBuilders.GenerateStaticUdpFrame(64));
        Packet packet = new(0, stack, frame);

        for (int i = 0; i < 255; i++)
        {
            _ = packet.TryBindBuffer(new byte[] { (byte)i }, out _, out _);
        }

        await Assert.That(packet.BufferCount).IsEqualTo(256);

        bool bindOk = packet.TryBindBuffer(new byte[] { 0xAB }, out ReadOnlyMemory<byte> bound,
            out BufferBindFailure bindFailure);
        bool found = packet.TryGetEffectLayerKey(new byte[] { 0xAB }, out _);

        await Assert.That(bindOk).IsFalse();
        await Assert.That(bindFailure).IsEqualTo(BufferBindFailure.TableFull);
        await Assert.That(bound.IsEmpty).IsTrue();
        await Assert.That(packet.BufferCount).IsEqualTo(256);
        await Assert.That(found).IsFalse();
    }

    [Test]
    public async Task TryGetEffectLayerKey_SliceLongerThanOwner_ReturnsFalse()
    {
        using Stack stack = _BuildStack();
        Packet packet;
        {
            ParseOptions options = new();
            if (!Packet.TryParse(
                0,
                stack,
                _MakeFrame(stack, FrameBuilders.GenerateStaticUdpFrame(64)),
                in options,
                out Packet? parsed,
                out ParseFailure failure) || parsed is null)
            {
                throw new InvalidOperationException(failure.ToString());
            }

            packet = parsed;
        }
        byte[] longer = new byte[packet.Frame.Data.Length + 8];
        packet.Frame.Data.CopyTo(longer);

        bool ok = packet.TryGetEffectLayerKey(longer, out ulong key);

        await Assert.That(ok).IsFalse();
        await Assert.That(key).IsEqualTo(0UL);
    }

    [Test]
    [NotInParallel("recycle-gate")]
    public async Task PrepareForReuse_ConcurrentSecondCaller_ReturnsMaterializerActive()
    {
        using Stack stack = _BuildStack();
        Frame frame = _MakeFrame(stack, FrameBuilders.GenerateStaticUdpFrame(64));
        Packet packet;
        {
            ParseOptions options = new();
            if (!Packet.TryParse(
                0,
                stack,
                frame,
                in options,
                out Packet? parsed,
                out ParseFailure failure) || parsed is null)
            {
                throw new InvalidOperationException(failure.ToString());
            }

            packet = parsed;
        }
        RecycleError? first = RecycleError.StackMismatch;
        RecycleError? second = RecycleError.StackMismatch;

        using Barrier start = new(2);
        Task a = Task.Run(() =>
        {
            start.SignalAndWait();
            first = packet.PrepareForReuse(1, stack, frame, FieldTreeMode.Build);
        });
        Task b = Task.Run(() =>
        {
            start.SignalAndWait();
            second = packet.PrepareForReuse(1, stack, frame, FieldTreeMode.Build);
        });
        await Task.WhenAll(a, b);

        int successes = (first is null ? 1 : 0) + (second is null ? 1 : 0);
        await Assert.That(successes).IsEqualTo(1);
        await Assert.That(first == RecycleError.MaterializerActive || second == RecycleError.MaterializerActive)
            .IsTrue();
    }

    [Test]
    public async Task Info_AppendAndPrependDuringParseArePublishedAtSeal()
    {
        using Stack stack = _BuildStack();
        Frame frame = _MakeFrame(stack, FrameBuilders.GenerateStaticUdpFrame(64));
        Packet packet = new(0, stack, frame);
        MutField cursor = packet.RootFieldMut();
        cursor.SetPacketInfo("middle");
        cursor.PrependToPacketInfo("prefix: ");
        cursor.AppendToPacketInfo(" suffix");
        packet.Seal();

        await Assert.That(packet.Info).IsEqualTo("prefix: middle suffix");
        await Assert.That(() => packet.SetInfo("replaced")).Throws<InvalidOperationException>();
        await Assert.That(() => packet.PrependToInfo("later ")).Throws<InvalidOperationException>();
        await Assert.That(() => packet.AppendToInfo(" later")).Throws<InvalidOperationException>();
        await Assert.That(packet.Info).IsEqualTo("prefix: middle suffix");
    }

    [Test]
    public async Task FieldCount_WithAndWithoutMaterialize()
    {
        using Stack stack = _BuildStack();
        Frame frame = _MakeFrame(stack, FrameBuilders.GenerateStaticUdpFrame(128));
        Packet packet;
        {
            ParseOptions options = new(
                firstProtocol: stack.GetProtocolId("eth")!.Value);
            if (!Packet.TryParse(
                0,
                stack,
                frame,
                in options,
                out Packet? parsed,
                out ParseFailure failure) || parsed is null)
            {
                throw new InvalidOperationException(failure.ToString());
            }

            packet = parsed;
        }

        int eager = packet.FieldCount(materialize: false); // materialize: false — current materialized count only
        int materialized = packet.FieldCount(materialize: true); // materialize: true — count after full materialization
        await Assert.That(eager).IsGreaterThan(0);
        await Assert.That(materialized).IsGreaterThanOrEqualTo(eager);
    }

    [Test]
    public async Task TryGetFieldMutAt_ReturnsFieldOrFalse()
    {
        using Stack stack = _BuildStack();
        Frame frame = _MakeFrame(stack, FrameBuilders.GenerateStaticUdpFrame(64));
        Packet packet;
        {
            ParseOptions options = new(
                firstProtocol: stack.GetProtocolId("eth")!.Value);
            if (!Packet.TryParse(
                0,
                stack,
                frame,
                in options,
                out Packet? parsed,
                out ParseFailure failure) || parsed is null)
            {
                throw new InvalidOperationException(failure.ToString());
            }

            packet = parsed;
        }

        bool foundRoot = packet.TryGetFieldMutAt(0, out MutField root);
        FieldId rootFieldId = root.FieldId;
        bool missing = packet.TryGetFieldMutAt(9999, out _);

        await Assert.That(foundRoot).IsTrue();
        await Assert.That(rootFieldId).IsEqualTo(packet.RootField().FieldId);
        await Assert.That(missing).IsFalse();
    }

    [Test]
    public async Task PrepareForReuse_ResetsIdAndBuffers()
    {
        using Stack stack = _BuildStack();
        byte[] data = FrameBuilders.GenerateStaticUdpFrame(64);
        Frame frame1 = _MakeFrame(stack, data, 1);
        Packet packet = new(0, stack, frame1, FieldTreeMode.Build);
        _ = packet.TryBindBuffer(new byte[] { 0xFF }, out _, out _);
        packet.Seal();

        Frame frame2 = _MakeFrame(stack, data, 2);
        RecycleError? err = packet.PrepareForReuse(99, stack, frame2, FieldTreeMode.Build);
        await Assert.That(err).IsNull();

        await Assert.That(packet.Id.Value).IsEqualTo(99);
        await Assert.That(packet.BufferCount).IsEqualTo(1);
        await Assert.That(packet.Buffer(1)).IsNull();
    }

    [Test]
    public async Task TryGetFieldValue_FindsEthTypeField()
    {
        using Stack stack = _BuildStack();
        Frame frame = _MakeFrame(stack, FrameBuilders.GenerateStaticUdpFrame(128));
        Packet packet;
        {
            ParseOptions options = new(
                firstProtocol: stack.GetProtocolId("eth")!.Value);
            if (!Packet.TryParse(
                0,
                stack,
                frame,
                in options,
                out Packet? parsed,
                out ParseFailure failure) || parsed is null)
            {
                throw new InvalidOperationException(failure.ToString());
            }

            packet = parsed;
        }

        FieldId ethType = stack.GetFieldId("eth.type")!.Value;
        bool found = packet.TryGetFieldValue(ethType, out FieldValue value,
            materialize: true); // materialize: true — need complete field tree for assertion
        await Assert.That(found).IsTrue();
        await Assert.That(value.Type).IsNotEqualTo(FieldType.None);
    }

    [Test]
    public async Task SetError_OnPacket_AddsErrorField()
    {
        using Stack stack = _BuildStack();
        Frame frame = _MakeFrame(stack, FrameBuilders.GenerateStaticUdpFrame(64));
        // An unsealed packet, like every production caller of SetError (parse boundaries run before Seal); after Seal
        // an append
        // under the root is refused (see PostSealAppendUnderSealedParentThrows).
        Packet packet = new(0, stack, frame, FieldTreeMode.Build);
        packet.SetError("parse failed");
        packet.Seal();

        bool found = packet.TryGetFieldValue(
            stack.PacketErrorFieldId, out FieldValue err,
                materialize: true); // materialize: true — need complete field tree for assertion
        await Assert.That(found).IsTrue();
        err.Data.TryGetAsString(out string msg);
        await Assert.That(msg.Contains("parse failed", StringComparison.Ordinal)).IsTrue();
    }

    [Test]
    public async Task TryParseFrame_Success_ReturnsNull()
    {
        using Stack stack = _BuildStack();
        byte[] data = FrameBuilders.GenerateStaticUdpFrame(128);
        Frame frame1 = _MakeFrame(stack, data, 1);
        Packet seed;
        {
            ParseOptions options = new(
                firstProtocol: stack.GetProtocolId("eth")!.Value);
            if (!Packet.TryParse(
                0,
                stack,
                frame1,
                in options,
                out Packet? parsed,
                out ParseFailure failure) || parsed is null)
            {
                throw new InvalidOperationException(failure.ToString());
            }

            seed = parsed;
        }
        Frame frame2 = _MakeFrame(stack, data, 2);
        bool errParsed;
        {
            ParseOptions options = new();
            errParsed = Packet.TryParse(
                seed,
                1,
                stack,
                frame2,
                in options,
                out ParseFailure _);
        }
        await Assert.That(errParsed).IsTrue();
        await Assert.That(seed.Id).IsEqualTo(1);
    }

    [Test]
    public async Task TryParseFrameIndexed_WithProtocolOverride_Succeeds()
    {
        using Stack stack = _BuildStack();
        byte[] data = FrameBuilders.GenerateStaticUdpFrame(128);
        Frame frame1 = _MakeFrame(stack, data, 1);
        Packet seed;
        {
            ParseOptions options = new(
                firstProtocol: stack.GetProtocolId("eth")!.Value);
            if (!Packet.TryParse(
                0,
                stack,
                frame1,
                in options,
                out Packet? parsed,
                out ParseFailure failure) || parsed is null)
            {
                throw new InvalidOperationException(failure.ToString());
            }

            seed = parsed;
        }
        PacketIndex index = new(stack);
        Frame frame2 = _MakeFrame(stack, data, 2);
        ProtocolId eth = stack.GetProtocolId("eth")!.Value;
        bool errParsed;
        {
            ParseOptions options = new(index: index, firstProtocol: eth);
            errParsed = Packet.TryParse(
                seed,
                1,
                stack,
                frame2,
                in options,
                out ParseFailure _);
        }
        await Assert.That(errParsed).IsTrue();
    }

    [Test]
    public async Task ParseFrameIndexed_StaticOverload_ReturnsPacket()
    {
        using Stack stack = _BuildStack();
        byte[] data = FrameBuilders.GenerateStaticUdpFrame(128);
        Frame frame = _MakeFrame(stack, data);
        PacketIndex index = new(stack);
        ProtocolId eth = stack.GetProtocolId("eth")!.Value;
        Packet packet;
        {
            ParseOptions options = new(index: index, firstProtocol: eth);
            if (!Packet.TryParse(
                0,
                stack,
                frame,
                in options,
                out Packet? parsed,
                out ParseFailure failure) || parsed is null)
            {
                throw new InvalidOperationException(failure.ToString());
            }

            packet = parsed;
        }
        await Assert.That(packet.Id).IsEqualTo(0);
        await Assert.That(packet.IsFinalized).IsTrue();
    }

    [Test]
    public async Task SetFieldError_AttachesErrorUnderParent()
    {
        using Stack stack = _BuildStack();
        Frame frame = _MakeFrame(stack, FrameBuilders.GenerateStaticUdpFrame(64));
        // An unsealed packet (see SetError_OnPacket_AddsErrorField).
        Packet packet = new(0, stack, frame, FieldTreeMode.Build);
        packet.SetFieldError(0, "field error");
        packet.Seal();

        await Assert.That(packet.FieldCount(materialize: true)).IsEqualTo(
            2); // materialize: true — count after full materialization
        await Assert.That(packet.RootField().ChildCount(materialize: false)).IsEqualTo(1);
    }

    [Test]
    public async Task TryParseFrameIndexed_WithoutProtocolOverride_Succeeds()
    {
        using Stack stack = _BuildStack();
        byte[] data = FrameBuilders.GenerateStaticUdpFrame(128);
        Frame frame1 = _MakeFrame(stack, data, 1);
        Packet seed;
        {
            ParseOptions options = new(
                firstProtocol: stack.GetProtocolId("eth")!.Value);
            if (!Packet.TryParse(
                0,
                stack,
                frame1,
                in options,
                out Packet? parsed,
                out ParseFailure failure) || parsed is null)
            {
                throw new InvalidOperationException(failure.ToString());
            }

            seed = parsed;
        }
        PacketIndex index = new(stack);
        Frame frame2 = _MakeFrame(stack, data, 2);
        bool errParsed;
        {
            ParseOptions options = new(index: index);
            errParsed = Packet.TryParse(
                seed,
                1,
                stack,
                frame2,
                in options,
                out ParseFailure _);
        }
        await Assert.That(errParsed).IsTrue();
    }

    [Test]
    public async Task Buffer_NegativeIndex_ReturnsNull()
    {
        using Stack stack = _BuildStack();
        Frame frame = _MakeFrame(stack, FrameBuilders.GenerateStaticUdpFrame(64));
        Packet packet;
        {
            ParseOptions options = new(
                firstProtocol: stack.GetProtocolId("eth")!.Value);
            if (!Packet.TryParse(
                0,
                stack,
                frame,
                in options,
                out Packet? parsed,
                out ParseFailure failure) || parsed is null)
            {
                throw new InvalidOperationException(failure.ToString());
            }

            packet = parsed;
        }

        ReadOnlyMemory<byte>? negative = packet.Buffer(-1);
        ReadOnlyMemory<byte>? minValue = packet.Buffer(int.MinValue);

        await Assert.That(negative).IsNull();
        await Assert.That(minValue).IsNull();
    }

    [Test]
    public async Task FieldCount_AfterSeal_UsesVolatilePath()
    {
        using Stack stack = _BuildStack();
        Frame frame = _MakeFrame(stack, FrameBuilders.GenerateStaticUdpFrame(128));
        Packet packet;
        {
            ParseOptions options = new(
                firstProtocol: stack.GetProtocolId("eth")!.Value);
            if (!Packet.TryParse(
                0,
                stack,
                frame,
                in options,
                out Packet? parsed,
                out ParseFailure failure) || parsed is null)
            {
                throw new InvalidOperationException(failure.ToString());
            }

            packet = parsed;
        }
        int count = packet.FieldCount(materialize: false); // materialize: false — current materialized count only
        await Assert.That(count).IsGreaterThan(0);
        await Assert.That(packet.Info.Length).IsGreaterThan(0);
    }
}
