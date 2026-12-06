// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Application;

/// <summary>
/// Bitfield writeback correctness for structured <see cref="SignalMessageLayer"/> instances.
/// </summary>
internal sealed class SignalMessageLayerWriteRoundTripTests
{
    #region Layout validation

    /// <summary>
    /// A float of 16 bits, a signed signal of 0 or 65 bits and an undefined value encoding each throw
    /// <see cref="ArgumentException"/> when the layout is built, as a static signal and as a mux group signal.
    /// </summary>
    /// <param name="width">Signal width in bits.</param>
    /// <param name="encoding">Value encoding of the signal.</param>
    [Test]
    [Arguments(16, SignalValueEncoding.Float)]
    [Arguments(0, SignalValueEncoding.Signed)]
    [Arguments(65, SignalValueEncoding.Signed)]
    [Arguments(64, (SignalValueEncoding)255)]
    public async Task LayoutRejectsInvalidEncodingsBeforeWriting(int width, SignalValueEncoding encoding)
    {
        SignalSpec signal = new("v", "V", 0, width, SignalEndian.Little, 1, 0, "") { ValueEncoding = encoding };
        await Assert.That(() => new SignalMessageLayout { Signals = [signal] }).Throws<ArgumentException>();
        await Assert.That(() => new SignalMessageLayout { MuxGroups = [new(0) { Signals = [signal] }] })
            .Throws<ArgumentException>();
    }

    #endregion

    #region Shared layout

    /// <summary>
    /// A new 4-byte layout with two little-endian 16-bit signals: <c>A</c> at bit 0 (factor 0.5, offset 50) and
    /// <c>B</c> at bit 16 (factor 1, offset 0); each read returns a fresh instance.
    /// </summary>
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

    #endregion

    #region Signal encoding

    /// <summary>
    /// Encoder stores physical 88 for signal A ⇒ raw (88-50)/0.5 = 76 ⇒ LE bytes 4C00.
    /// Signal B physical 513 ⇒ raw LE 0102.
    /// </summary>
    [Test]
    public async Task WriteHeaderEncodesScaledLittleEndianFields()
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
    /// rounding, and a float64 as its double pattern; each float width is written once little-endian (least significant
    /// byte first) and once big-endian (most significant byte first, the start bit naming the most significant bit).
    /// </summary>
    [Test, Property("Card", "TEST-SIGNAL-ENCODE")]
    public async Task WriteHeaderEncodesSignedAndFloatValues()
    {
        SignalMessageLayout layout = new()
        {
            PduId = 0x902,
            Name = "typed",
            UiName = "Typed",
            ByteLength = 25,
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
                },
                // Bytes 13-16: start bit 111 is bit 7 of byte 13, the most significant bit of the big-endian float32.
                new SignalSpec("FB", "FB", 111, 32, SignalEndian.Big, 1.0, 0.0, string.Empty)
                {
                    ValueEncoding = SignalValueEncoding.Float,
                },
                // Bytes 17-24: start bit 136 is bit 0 of byte 17, the least significant bit of the little-endian
                // float64.
                new SignalSpec("DL", "DL", 136, 64, SignalEndian.Little, 1.0, 0.0, string.Empty)
                {
                    ValueEncoding = SignalValueEncoding.Float,
                }),
            DispatchBindings = [],
            Mux = null,
            MuxGroups = [],
        };
        SignalMessageValueSet vals = SignalMessageValueSet.For(layout)
            .Set("S", -0.5)
            .Set("F", 1.2)
            .Set("D", -12.345)
            .Set("FB", -2.75)
            .Set("DL", 6.25);

        byte[] buffer = new byte[layout.ByteLength];
        new SignalMessageLayer(layout, vals).WriteHeader(buffer.AsSpan());

        await Assert.That(buffer[0]).IsEqualTo((byte)0xFF); // -0.5 / 0.5 = -1
        await Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(1, 4))).IsEqualTo(0x3DCCCCCDu); // 0.1f
        await Assert.That(BinaryPrimitives.ReadInt64BigEndian(buffer.AsSpan(5, 8)))
            .IsEqualTo(BitConverter.DoubleToInt64Bits(-12.345));

        // -2.75f = sign 1, exponent 128, fraction 0.375: 0xC0300000, most significant byte first.
        await Assert.That(Convert.ToHexString(buffer.AsSpan(13, 4))).IsEqualTo("C0300000");

        // 6.25 = sign 0, exponent 1025, fraction 0.5625: 0x4019000000000000, least significant byte first.
        await Assert.That(Convert.ToHexString(buffer.AsSpan(17, 8))).IsEqualTo("0000000000001940");
    }

    #endregion

    #region Bus composition

    /// <summary>
    /// FlexRay + Signal Message composition: the 4 signal bytes must appear at frame offset 7
    /// (immediately after the 7-byte FlexRay header).
    /// Signal A physical 88 ⇒ raw 76 = 0x4C; LE bytes 4C 00.
    /// Signal B physical 513 ⇒ raw 513 = 0x0201; LE bytes 01 02.
    /// </summary>
    [Test]
    public async Task FlexRaySignalMessageSignalBytesAtCorrectOffset()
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
    public async Task LinSignalMessageSignalBytesAtCorrectOffset()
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

    #endregion
}
