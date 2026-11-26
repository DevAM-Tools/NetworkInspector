// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information.

namespace NetworkInspector.FrameBuilder.Tests.Application;

/// <summary>
/// Bitfield writeback correctness for structured <see cref="SignalMessageLayer"/> instances.
/// </summary>
internal sealed class SignalMessageLayerWriteRoundTripTests
{
    [Test]
    [Arguments(16, SignalValueEncoding.Float)]
    [Arguments(0, SignalValueEncoding.Signed)]
    [Arguments(65, SignalValueEncoding.Signed)]
    [Arguments(64, (SignalValueEncoding)255)]
    public async Task LayoutRejectsInvalidEncodingsBeforeWriting(int width, SignalValueEncoding encoding)
    {
        SignalSpec signal = new("v", "V", 0, width, SignalEndian.Little, 1, 0, "") { ValueEncoding = encoding };
        await Assert.That(() => new SignalMessageLayout { Signals = [signal] }).Throws<ArgumentException>();
        await Assert.That(() => new SignalMessageLayout { MuxGroups = [new(0) { Signals = [signal] }] }).Throws<ArgumentException>();
    }

    private static SignalMessageLayout _DualUint16LittleEndianFixture =>
        new()
        {
            PduId = 0x901,
            Name = "smoke",
            UiName = "Smoke",
            ByteLength = 4,
            Signals = ImmutableArray.Create(
                new SignalSpec
                {
                    Name = "A",
                    UiName = "A",
                    StartBit = 0,
                    BitLength = 16,
                    Endian = SignalEndian.Little,
                    Factor = 0.5,
                    Offset = 50.0,
                    Unit = string.Empty,
                },
                new SignalSpec
                {
                    Name = "B",
                    UiName = "B",
                    StartBit = 16,
                    BitLength = 16,
                    Endian = SignalEndian.Little,
                    Factor = 1.0,
                    Offset = 0.0,
                    Unit = string.Empty,
                }),
            DispatchBindings = [],
            Mux = null,
            MuxGroups = [],
        };

    /// <summary>
    /// Encoder stores physical 88 for signal A ⇒ raw (88-50)/0.5 = 76 ⇒ LE bytes 4C00.
    /// Signal B physical 513 ⇒ raw LE 0102.
    /// </summary>
    [Test]
    public async Task WriteHeader_EncodesScaledLittleEndianFields()
    {
        SignalMessageLayout layout = _DualUint16LittleEndianFixture;

        SignalMessageValueSet vals =
            SignalMessageValueSet.For(layout)
                .Set("A", 88.0)
                .Set("B", 513.0);

        SignalMessageLayer layer = new(layout, vals);
        byte[] buffer = new byte[layout.ByteLength];
        layer.WriteHeader(buffer.AsSpan());

        await Assert.That(buffer[0]).IsEqualTo((byte)0x4C); // raw 76
        await Assert.That(buffer[1]).IsEqualTo((byte)0x00);
        await Assert.That(buffer[2]).IsEqualTo((byte)0x01);
        await Assert.That(buffer[3]).IsEqualTo((byte)0x02);
    }

    /// <summary>
    /// A signed value is written in two's complement cut to its width, a float32 as its IEEE 754 single pattern without
    /// rounding, and a big-endian float64 as its double pattern most significant byte first.
    /// </summary>
    [Test, Property("Card", "TEST-SIGNAL-ENCODE")]
    public async Task WriteHeader_EncodesSignedAndFloatValues()
    {
        SignalMessageLayout layout = new()
        {
            PduId = 0x902,
            Name = "typed",
            UiName = "Typed",
            ByteLength = 13,
            Signals = ImmutableArray.Create(
                new SignalSpec("S", "S", 0, 8, SignalEndian.Little, 0.5, 0.0, string.Empty)
                {
                    ValueEncoding = SignalValueEncoding.Signed,
                },
                new SignalSpec("F", "F", 8, 32, SignalEndian.Little, 2.0, 1.0, string.Empty)
                {
                    ValueEncoding = SignalValueEncoding.Float,
                },
                new SignalSpec("D", "D", 47, 64, SignalEndian.Big, 1.0, 0.0, string.Empty)
                {
                    ValueEncoding = SignalValueEncoding.Float,
                }),
            DispatchBindings = [],
            Mux = null,
            MuxGroups = [],
        };
        SignalMessageValueSet vals = SignalMessageValueSet.For(layout).Set("S", -0.5).Set("F", 1.2).Set("D", -12.345);

        byte[] buffer = new byte[layout.ByteLength];
        new SignalMessageLayer(layout, vals).WriteHeader(buffer.AsSpan());

        await Assert.That(buffer[0]).IsEqualTo((byte)0xFF); // -0.5 / 0.5 = -1
        await Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(1, 4))).IsEqualTo(0x3DCCCCCDu); // 0.1f
        await Assert.That(BinaryPrimitives.ReadInt64BigEndian(buffer.AsSpan(5, 8)))
            .IsEqualTo(BitConverter.DoubleToInt64Bits(-12.345));
    }

    /// <summary>
    /// FlexRay + Signal Message composition: the 4 signal bytes must appear at frame offset 7
    /// (immediately after the 7-byte FlexRay header).
    /// Signal A physical 88 ⇒ raw 76 = 0x4C; LE bytes 4C 00.
    /// Signal B physical 513 ⇒ raw 513 = 0x0201; LE bytes 01 02.
    /// </summary>
    [Test]
    public async Task FlexRay_SignalMessage_SignalBytesAtCorrectOffset()
    {
        SignalMessageLayout layout = _DualUint16LittleEndianFixture;

        SignalMessageValueSet vals =
            SignalMessageValueSet.For(layout)
                .Set("A", 88.0)
                .Set("B", 513.0);

        SignalMessageLayer spdu = new(layout, vals);

        // Encode signal bytes first, then pass as FlexRay payload (IRootLayer cannot .Then(payloadLayer)).
        byte[] signalBytes = new byte[layout.ByteLength];
        spdu.WriteHeader(signalBytes.AsSpan());

        // frameId=42, cycleCount=0, 4-byte payload → total frame = 7 + 4 = 11 bytes.
        FB.FlexRayLayer flexray = new(frameId: 42, cycleCount: 0, payload: signalBytes.AsMemory());
        FB.CreatedStack<FB.StatelessStack<FB.FlexRayLayer, FB.StackEnd>, FB.NoTrailer, FB.NoInterceptor> stack
            = FB.FrameStack.Start(flexray).CreateWithFixedValues();

        byte[] frame = new byte[11];
        FB.FrameSequence<FB.StatelessStack<FB.FlexRayLayer, FB.StackEnd>, FB.NoTrailer, FB.NoInterceptor> seq
            = stack.Build(ReadOnlySpan<byte>.Empty);
        seq.MoveNext(frame, out int written);

        await Assert.That(written).IsEqualTo(11);

        // Signal bytes are at offset 7 (after the 7-byte FlexRay header).
        await Assert.That(frame[7]).IsEqualTo((byte)0x4C);
        await Assert.That(frame[8]).IsEqualTo((byte)0x00);
        await Assert.That(frame[9]).IsEqualTo((byte)0x01);
        await Assert.That(frame[10]).IsEqualTo((byte)0x02);
    }

    /// <summary>
    /// LIN + Signal Message composition: the 4 signal bytes must appear at frame offset 8
    /// (immediately after the 8-byte LIN header).
    /// Signal A physical 88 ⇒ raw 76 = 0x4C; LE bytes 4C 00.
    /// Signal B physical 513 ⇒ raw 513; LE bytes 01 02.
    /// LIN max payload is 8 bytes; 4 bytes is within spec.
    /// </summary>
    [Test]
    public async Task Lin_SignalMessage_SignalBytesAtCorrectOffset()
    {
        SignalMessageLayout layout = _DualUint16LittleEndianFixture;

        SignalMessageValueSet vals =
            SignalMessageValueSet.For(layout)
                .Set("A", 88.0)
                .Set("B", 513.0);

        SignalMessageLayer spdu = new(layout, vals);

        // Encode signal bytes first, then pass as LIN data (IRootLayer cannot .Then(payloadLayer)).
        byte[] signalBytes = new byte[layout.ByteLength];
        spdu.WriteHeader(signalBytes.AsSpan());

        // frameId=0x10, 4-byte data → total frame = 8 + 4 = 12 bytes.
        FB.LinLayer lin = new(frameId: 0x10, data: signalBytes.AsSpan());
        FB.CreatedStack<FB.StatelessStack<FB.LinLayer, FB.StackEnd>, FB.NoTrailer, FB.NoInterceptor> stack
            = FB.FrameStack.Start(lin).CreateWithFixedValues();

        byte[] frame = new byte[12];
        FB.FrameSequence<FB.StatelessStack<FB.LinLayer, FB.StackEnd>, FB.NoTrailer, FB.NoInterceptor> seq
            = stack.Build(ReadOnlySpan<byte>.Empty);
        seq.MoveNext(frame, out int written);

        await Assert.That(written).IsEqualTo(12);

        // Signal bytes are at offset 8 (after the 8-byte LIN header).
        await Assert.That(frame[8]).IsEqualTo((byte)0x4C);
        await Assert.That(frame[9]).IsEqualTo((byte)0x00);
        await Assert.That(frame[10]).IsEqualTo((byte)0x01);
        await Assert.That(frame[11]).IsEqualTo((byte)0x02);
    }
}
