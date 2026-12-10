// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core.Tests;

/// <summary>
/// Pins <see cref="Packet.TryGetEffectLayerKey"/> packing and slice-identity rules.
/// Additional-buffer binds run inside <see cref="IProtocol.Parse"/> before Seal.
/// </summary>
internal sealed class PacketEffectLayerKeyTests
{
    [Test]
    public async Task TryGetEffectLayerKey_FrameSlice_PacksBufferZeroAndOffset()
    {
        using Stack stack = _BuildStack();
        Packet packet;
        {
            ParseOptions options = new();
            if (!Packet.TryParse(
                0,
                stack,
                _MakeFrame(stack),
                in options,
                out Packet? parsed,
                out ParseFailure failure) || parsed is null)
            {
                throw new InvalidOperationException(failure.ToString());
            }

            packet = parsed;
        }

        bool ok = packet.TryGetEffectLayerKey(packet.Frame.Data.Slice(14, 8), out ulong key);

        await Assert.That(ok).IsTrue();
        await Assert.That(key).IsEqualTo(14UL);
    }

    [Test]
    public async Task TryGetEffectLayerKey_BoundFrameSlice_StillPacksAsFrame()
    {
        using SettingsManager settingsManager = new();
        StackBuilder builder = new(settingsManager, new FrameInterfaceRegistry());
        BindDuringParseProtocol proto = new(bindFrameSlice: true);
        ProtocolId protoId = builder.RegisterProtocol(proto);
        using Stack stack = builder.Build();
        Packet packet;
        {
            ParseOptions options = new(firstProtocol: protoId);
            if (!Packet.TryParse(
                0,
                stack,
                _MakeFrame(stack),
                in options,
                out Packet? parsed,
                out ParseFailure failure) || parsed is null)
            {
                throw new InvalidOperationException(failure.ToString());
            }

            packet = parsed;
        }

        await Assert.That(proto.KeyOk).IsTrue();
        await Assert.That(proto.Key).IsEqualTo(14UL);
        await Assert.That(proto.Key).IsNotEqualTo(1UL << 56);
        await Assert.That(packet.BufferCount).IsEqualTo(2);
    }

    [Test]
    public async Task TryGetEffectLayerKey_AdditionalBuffer_PacksBufferIndexOne()
    {
        byte[] extra = [1, 2, 3, 4, 5, 6, 7, 8];
        using SettingsManager settingsManager = new();
        StackBuilder builder = new(settingsManager, new FrameInterfaceRegistry());
        BindDuringParseProtocol proto = new(extra: extra, sliceStart: 2, sliceLength: 4);
        ProtocolId protoId = builder.RegisterProtocol(proto);
        using Stack stack = builder.Build();
        {
            ParseOptions options = new(firstProtocol: protoId);
            if (!Packet.TryParse(
                0,
                stack,
                _MakeFrame(stack),
                in options,
                out Packet? _,
                out ParseFailure failure))
            {
                throw new InvalidOperationException(failure.ToString());
            }
        }

        await Assert.That(proto.KeyOk).IsTrue();
        await Assert.That(proto.Key).IsEqualTo((1UL << 56) | 2UL);
    }

    [Test]
    public async Task TryGetEffectLayerKey_MemoryManagerSlice_PacksBufferIndexOne()
    {
        byte[] extra = [1, 2, 3, 4, 5, 6, 7, 8];
        using ArrayMemoryManager manager = new(extra);
        using SettingsManager settingsManager = new();
        StackBuilder builder = new(settingsManager, new FrameInterfaceRegistry());
        BindDuringParseProtocol proto = new(extra: manager.Memory, sliceStart: 2, sliceLength: 4);
        ProtocolId protoId = builder.RegisterProtocol(proto);
        using Stack stack = builder.Build();
        {
            ParseOptions options = new(firstProtocol: protoId);
            if (!Packet.TryParse(
                0,
                stack,
                _MakeFrame(stack),
                in options,
                out Packet? _,
                out ParseFailure failure))
            {
                throw new InvalidOperationException(failure.ToString());
            }
        }

        await Assert.That(proto.KeyOk).IsTrue();
        await Assert.That(proto.Key).IsEqualTo((1UL << 56) | 2UL);
    }

    [Test]
    public async Task TryGetEffectLayerKey_EmptySlice_PacksOffset()
    {
        using Stack stack = _BuildStack();
        Packet packet;
        {
            ParseOptions options = new();
            if (!Packet.TryParse(
                0,
                stack,
                _MakeFrame(stack),
                in options,
                out Packet? parsed,
                out ParseFailure failure) || parsed is null)
            {
                throw new InvalidOperationException(failure.ToString());
            }

            packet = parsed;
        }

        bool ok = packet.TryGetEffectLayerKey(packet.Frame.Data.Slice(14, 0), out ulong key);

        await Assert.That(ok).IsTrue();
        await Assert.That(key).IsEqualTo(14UL);
        await Assert.That(key).IsNotEqualTo(0UL);
    }

    [Test]
    public async Task TryGetEffectLayerKey_EmptyData_ReturnsFalse()
    {
        using Stack stack = _BuildStack();
        Packet packet;
        {
            ParseOptions options = new();
            if (!Packet.TryParse(
                0,
                stack,
                _MakeFrame(stack),
                in options,
                out Packet? parsed,
                out ParseFailure failure) || parsed is null)
            {
                throw new InvalidOperationException(failure.ToString());
            }

            packet = parsed;
        }

        bool ok = packet.TryGetEffectLayerKey(ReadOnlyMemory<byte>.Empty, out ulong key);

        await Assert.That(ok).IsFalse();
        await Assert.That(key).IsEqualTo(0UL);
    }

    [Test]
    public async Task TryGetEffectLayerKey_MemoryManagerEmptySlice_PacksOffset()
    {
        byte[] extra = [1, 2, 3, 4, 5, 6, 7, 8];
        using ArrayMemoryManager manager = new(extra);
        using SettingsManager settingsManager = new();
        StackBuilder builder = new(settingsManager, new FrameInterfaceRegistry());
        BindDuringParseProtocol proto = new(extra: manager.Memory, sliceStart: 2, sliceLength: 0);
        ProtocolId protoId = builder.RegisterProtocol(proto);
        using Stack stack = builder.Build();
        {
            ParseOptions options = new(firstProtocol: protoId);
            if (!Packet.TryParse(
                0,
                stack,
                _MakeFrame(stack),
                in options,
                out Packet? _,
                out ParseFailure failure))
            {
                throw new InvalidOperationException(failure.ToString());
            }
        }

        await Assert.That(proto.KeyOk).IsTrue();
        await Assert.That(proto.Key).IsEqualTo((1UL << 56) | 2UL);
    }

    [Test]
    public async Task TryGetEffectLayerKey_TwoEmptySlices_RecordDistinctKeys()
    {
        using Stack stack = _BuildStack();
        Packet packet;
        {
            ParseOptions options = new();
            if (!Packet.TryParse(
                0,
                stack,
                _MakeFrame(stack),
                in options,
                out Packet? parsed,
                out ParseFailure failure) || parsed is null)
            {
                throw new InvalidOperationException(failure.ToString());
            }

            packet = parsed;
        }
        bool ok14 = packet.TryGetEffectLayerKey(packet.Frame.Data.Slice(14, 0), out ulong key14);
        bool ok20 = packet.TryGetEffectLayerKey(packet.Frame.Data.Slice(20, 0), out ulong key20);
        EffectStore<int> store = new();
        store.Record(0, key14, 1);
        store.Record(0, key20, 2);

        await Assert.That(ok14 && ok20).IsTrue();
        await Assert.That(store.TryGet(0, key14, out int first) && first == 1).IsTrue();
        await Assert.That(store.TryGet(0, key20, out int second) && second == 2).IsTrue();
    }

    [Test]
    public async Task TryGetEffectLayerKey_CopyNotSlice_ReturnsFalse()
    {
        using Stack stack = _BuildStack();
        Packet packet;
        {
            ParseOptions options = new();
            if (!Packet.TryParse(
                0,
                stack,
                _MakeFrame(stack),
                in options,
                out Packet? parsed,
                out ParseFailure failure) || parsed is null)
            {
                throw new InvalidOperationException(failure.ToString());
            }

            packet = parsed;
        }
        byte[] copy = packet.Frame.Data.ToArray();

        bool ok = packet.TryGetEffectLayerKey(copy, out ulong key);

        await Assert.That(ok).IsFalse();
        await Assert.That(key).IsEqualTo(0UL);
    }


    [Test]
    [Property("Card", "TEST-PACKET-BUFFERS-KEYS")]
    public async Task TryGetEffectLayerKey_OffsetAtOrAbove16MiB_PacksWithoutCorruptingBufferIndex()
    {
        using Stack stack = _BuildStack();
        Packet packet = _ParseFrameOfLength(stack, 0x1000000 + 32);

        bool frameOk = packet.TryGetEffectLayerKey(packet.Frame.Data[0x1000000..], out ulong frameKey);

        await Assert.That(frameOk).IsTrue();
        await Assert.That(frameKey).IsEqualTo(0x1000000UL);

        // Derived buffer (index 1) at offset 16 MiB + 16 bytes must pack into bits 63..56 = 1 without colliding with
        // buffer index 2.
        byte[] largeDerived = new byte[0x1000000 + 32];
        using SettingsManager settingsManager = new();
        StackBuilder builder = new(settingsManager, new FrameInterfaceRegistry());
        BindDuringParseProtocol proto = new(extra: largeDerived, sliceStart: 0x1000010, sliceLength: 8);
        ProtocolId protoId = builder.RegisterProtocol(proto);
        using Stack derivedStack = builder.Build();
        ParseOptions options = new(firstProtocol: protoId);
        bool parsed = Packet.TryParse(0, derivedStack, _MakeFrame(derivedStack), in options, out _, out _);

        await Assert.That(parsed).IsTrue();
        await Assert.That(proto.KeyOk).IsTrue();
        await Assert.That(proto.Key).IsEqualTo((1UL << 56) | 0x1000010UL);
        await Assert.That(proto.Key >> 56).IsEqualTo(1UL);
    }

    [Test]
    public async Task TryGetEffectLayerKey_Largest24BitOffset_Packs()
    {
        using Stack stack = _BuildStack();
        Packet packet = _ParseFrameOfLength(stack, 0x1000000);

        bool ok = packet.TryGetEffectLayerKey(packet.Frame.Data[0xFFFFFF..], out ulong key);

        await Assert.That(ok).IsTrue();
        await Assert.That(key).IsEqualTo(0xFFFFFFUL);
    }

    /// <summary>Parses a frame of <paramref name="length"/> zero bytes (EtherType 0) with the standard protocols and
    /// returns the packet.</summary>
    private static Packet _ParseFrameOfLength(Stack stack, int length)
    {
        Frame frame = Frame.Create(
            0,
            Timestamp.FromSecs(0),
            new byte[length],
            LinkType.Ethernet,
            FrameInterfaceId.Invalid,
            stack.FrameInterfaceRegistry).Value;
        ParseOptions options = new();
        if (!Packet.TryParse(0, stack, frame, in options, out Packet? parsed, out ParseFailure failure))
        {
            throw new InvalidOperationException(failure.ToString());
        }

        return parsed;
    }

    private static Stack _BuildStack()
    {
        using SettingsManager settingsManager = new();
        StackBuilder builder = new(settingsManager, new FrameInterfaceRegistry());
        ProtocolRegistration.RegisterStandardProtocols(builder);
        return builder.Build();
    }

    private static Frame _MakeFrame(Stack stack)
    {
        byte[] data = new byte[64];
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(12), 0x0800);
        return Frame.Create(
            0,
            Timestamp.FromSecs(0),
            data,
            LinkType.Ethernet,
            FrameInterfaceId.Invalid,
            stack.FrameInterfaceRegistry).Value;
    }

    /// <summary>
    /// Binds an extra buffer or a frame slice during Parse so keys are taken before Seal.
    /// </summary>
    private sealed class BindDuringParseProtocol : IProtocol
    {
        private readonly ReadOnlyMemory<byte> _Extra;
        private readonly int _SliceStart;
        private readonly int _SliceLength;
        private readonly bool _BindFrameSlice;

        public BindDuringParseProtocol(
            ReadOnlyMemory<byte> extra = default,
            int sliceStart = 0,
            int sliceLength = 0,
            bool bindFrameSlice = false)
        {
            _Extra = extra;
            _SliceStart = sliceStart;
            _SliceLength = sliceLength;
            _BindFrameSlice = bindFrameSlice;
        }

        public string Name => "bind.parse";
        public string UiName => "Bind Parse";
        public ulong Key { get; private set; }
        public bool KeyOk { get; private set; }

        public ParseResult Parse(in MutField parentField, ReadOnlyMemory<byte> data, in ParseContext context)
        {
            if (_BindFrameSlice)
            {
                ReadOnlyMemory<byte> slice = data.Slice(14, 8);
                _ = parentField.TryBindBuffer(slice, out _, out _);
                KeyOk = parentField.TryGetEffectLayerKey(slice, out ulong key);
                Key = key;
                return data.Length;
            }

            _ = parentField.TryBindBuffer(_Extra, out ReadOnlyMemory<byte> bound, out _);
            KeyOk = parentField.TryGetEffectLayerKey(bound.Slice(_SliceStart, _SliceLength), out ulong extraKey);
            Key = extraKey;
            return data.Length;
        }
    }

    /// <summary>
    /// Memory manager used to pin the non-array <see cref="Packet.TryGetEffectLayerKey"/> path.
    /// </summary>
    private sealed class ArrayMemoryManager : MemoryManager<byte>
    {
        private readonly byte[] _Buffer;

        public ArrayMemoryManager(byte[] buffer) => _Buffer = buffer;

        public override Span<byte> GetSpan() => _Buffer;

        public override MemoryHandle Pin(int elementIndex = 0) => default;

        public override void Unpin()
        {
        }

        protected override void Dispose(bool disposing)
        {
        }
    }
}
