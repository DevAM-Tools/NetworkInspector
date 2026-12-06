// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Application;

/// <summary>Wire boundaries, constant signals and ownership of reusable Signal Message layers.</summary>
internal sealed class SignalMessageEncodingTests
{
    #region Wire boundaries and constant signals

    /// <summary>
    /// A 64-bit unsigned signal keeps the exact wire bits of physical values at and above 2^63 and of -1 (all ones),
    /// and a raw <see cref="ulong.MaxValue"/> is written unchanged.
    /// </summary>
    /// <param name="physical">Physical value to encode with factor 1 and offset 0.</param>
    /// <param name="expected">Little-endian 64-bit word expected on the wire.</param>
    [Test, Property("Card", "TEST-SIGNAL-ENCODE")]
    [Arguments(9223372036854775808d, 0x8000000000000000UL)]
    [Arguments(9223372036854777856d, 0x8000000000000800UL)]
    [Arguments(-1d, ulong.MaxValue)]
    public async Task Unsigned64PhysicalValuesKeepTheirWireBits(double physical, ulong expected)
    {
        SignalMessageLayout layout = new() { ByteLength = 8, Signals = [new("v", "V", 0, 64, SignalEndian.Little, 1, 0,
            "")] };
        SignalMessageValueSet values = SignalMessageValueSet.For(layout).Set("v", physical);
        byte[] bytes = new byte[8];
        new SignalMessageLayer(layout, values).WriteHeader(bytes);
        await Assert.That(BinaryPrimitives.ReadUInt64LittleEndian(bytes)).IsEqualTo(expected);

        values.SetRaw("v", ulong.MaxValue);
        new SignalMessageLayer(layout, values).WriteHeader(bytes);
        await Assert.That(BinaryPrimitives.ReadUInt64LittleEndian(bytes)).IsEqualTo(ulong.MaxValue);
    }

    /// <summary>
    /// A signal whose last bit lands on the last payload byte builds and writes the expected wire bytes in both byte
    /// orders; the same signal in a layout one byte shorter throws <see cref="ArgumentException"/> at construction.
    /// </summary>
    /// <param name="endian">Byte order of the signal.</param>
    /// <param name="startBit">Start bit in the byte order's numbering.</param>
    /// <param name="width">Signal width in bits.</param>
    /// <param name="wireHex">Expected payload as hex; its length sets the declared payload length.</param>
    [Test]
    [Arguments(SignalEndian.Little, 0, 32, "FFFFFFFF")]
    [Arguments(SignalEndian.Big, 7, 32, "FFFFFFFF")]
    [Arguments(SignalEndian.Little, 7, 64, "80FFFFFFFFFFFFFF7F")]
    [Arguments(SignalEndian.Big, 0, 64, "01FFFFFFFFFFFFFFFE")]
    public async Task SignalFitsExactlyAndOneByteShortIsRejected(SignalEndian endian, int startBit, int width,
        string wireHex)
    {
        SignalSpec signal = new("v", "V", startBit, width, endian, 1, 0, "") { ValueEncoding = SignalValueEncoding
            .Float };
        int length = wireHex.Length / 2;
        SignalMessageLayout layout = new() { Signals = [signal], ByteLength = length };
        SignalMessageLayer layer = new(layout, SignalMessageValueSet.For(layout).SetRaw("v", ulong.MaxValue));
        byte[] bytes = new byte[length];
        layer.WriteHeader(bytes);
        await Assert.That(Convert.ToHexString(bytes)).IsEqualTo(wireHex);

        SignalMessageLayout shortLayout = new() { ByteLength = length - 1, Signals = [signal] };
        await Assert.That(() => new SignalMessageLayer(shortLayout, SignalMessageValueSet.For(shortLayout)))
            .Throws<ArgumentException>();
    }

    /// <summary>
    /// A mux selector that ends past the payload, and a signal of a group other than the selected one that ends past
    /// it, both throw <see cref="ArgumentException"/> at construction: every group must fit, not only the active one.
    /// </summary>
    [Test]
    public async Task SelectorAndInactiveGroupMustFitTheDeclaredPayload()
    {
        SignalMessageLayout selectorTooLong = new()
        {
            Mux = new("m", "M", 7, 64, SignalEndian.Little),
            MuxGroups = [new(0)],
            ByteLength = 8,
        };
        SignalMessageLayout groupTooLong = new()
        {
            ByteLength = 8,
            Mux = new("m", "M", 0, 1, SignalEndian.Little),
            MuxGroups = [new(0), new(1) { Signals = [new("v", "V", 0, 64, SignalEndian.Big, 1, 0, "")] }],
        };
        foreach (SignalMessageLayout layout in new[] { selectorTooLong, groupTooLong })
        {
            SignalMessageValueSet values = SignalMessageValueSet.For(layout).SetRaw("m", 0);
            await Assert.That(() => new SignalMessageLayer(layout, values)).Throws<ArgumentException>();
        }
    }

    /// <summary>
    /// A constant signal (factor 0, offset 5) rejects any other physical value with
    /// <see cref="InvalidOperationException"/>,
    /// encodes its offset 5 as raw 0, and writes an explicit raw value unchanged, for every value encoding.
    /// </summary>
    /// <param name="encoding">Value encoding of the 32-bit signal.</param>
    [Test]
    [Arguments(SignalValueEncoding.Unsigned)]
    [Arguments(SignalValueEncoding.Signed)]
    [Arguments(SignalValueEncoding.Float)]
    public async Task ConstantSignalAcceptsItsOffsetAndExplicitBits(SignalValueEncoding encoding)
    {
        SignalSpec signal = new("v", "V", 0, 32, SignalEndian.Little, 0, 5, "") { ValueEncoding = encoding };
        SignalMessageLayout layout = new() { ByteLength = 4, Signals = [signal] };
        SignalMessageValueSet values = SignalMessageValueSet.For(layout).Set("v", 7);
        await Assert.That(() => new SignalMessageLayer(layout, values)).Throws<InvalidOperationException>();

        byte[] bytes = [0xFF, 0xFF, 0xFF, 0xFF];
        new SignalMessageLayer(layout, values.Set("v", 5)).WriteHeader(bytes);
        await Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(bytes)).IsEqualTo(0u);
        new SignalMessageLayer(layout, values.SetRaw("v", 0x3F800000)).WriteHeader(bytes);
        await Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(bytes)).IsEqualTo(0x3F800000u);
    }

    /// <summary>
    /// Layers snapshot their bytes at construction: later value-set updates and changes to the raw source buffer do not
    /// reach them, 16 parallel writes all produce the same bytes, and a destination shorter than the layer throws
    /// <see cref="ArgumentOutOfRangeException"/> without writing.
    /// </summary>
    [Test]
    public async Task LayersOwnTheirBytesAcrossParallelWritesAndCallerUpdates()
    {
        SignalMessageLayout layout = new() { ByteLength = 2, Signals = [new("v", "V", 0, 8, SignalEndian.Little, 1, 0,
            "")] };
        SignalMessageValueSet values = SignalMessageValueSet.For(layout).SetRaw("v", 255);
        SignalMessageLayer original = new(layout, values);
        SignalMessageLayer updated = new(layout, values.SetRaw("v", 2));
        byte[] source = [0x55];
        SignalMessageLayer raw = SignalMessageLayer.FromRawBytes(source);
        source[0] = 0;

        string[] results = new string[16];
        Parallel.For(0, results.Length, i =>
        {
            byte[] output = [0xAA, 0xAA, 0xAA, 0xAA, 0xAA, 0xAA];
            original.WriteHeader(output);
            updated.WriteHeader(output.AsSpan(2));
            raw.WriteHeader(output.AsSpan(4));
            results[i] = Convert.ToHexString(output);
        });
        await Assert.That(results.All(bytes => bytes == "FF00020055AA")).IsTrue();

        byte[] tooShort = [0xAA];
        await Assert.That(() => original.WriteHeader(tooShort)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(tooShort[0]).IsEqualTo((byte)0xAA);
    }

    #endregion

    #region Mux group construction

    /// <summary>A group built with the two-argument constructor keeps its value and signals and renders them for its
    /// selector.</summary>
    [Test]
    public async Task MuxGroupConstructorSignalsRenderWhenTheSelectorMatches()
    {
        SignalSpec signal = new("v", "V", 8, 8, SignalEndian.Little, 1, 0, "");
        MuxGroupSpec group = new(1, [signal]);
        SignalMessageLayout layout = new()
        {
            ByteLength = 2,
            Mux = new("m", "M", 0, 8, SignalEndian.Little),
            MuxGroups = [new(0), group],
        };
        byte[] bytes = [0xAA, 0xAA];

        new SignalMessageLayer(layout, SignalMessageValueSet.For(layout).SetRaw("m", 1).SetRaw("v", 0x5C)).WriteHeader(
            bytes);

        await Assert.That(group.MuxValue).IsEqualTo(1UL);
        await Assert.That(group.Signals.Length).IsEqualTo(1);
        await Assert.That(group.Signals[0]).IsEqualTo(signal);
        await Assert.That(Convert.ToHexString(bytes)).IsEqualTo("015C");
    }

    /// <summary>A default (uninitialized) signal array is rejected like a null argument.</summary>
    [Test]
    public async Task MuxGroupConstructorRejectsDefaultSignals()
    {
        await Assert.That(static () => new MuxGroupSpec(1, default)).Throws<ArgumentNullException>();
    }

    /// <summary>A group built from its selector value alone has an empty, initialized signal array.</summary>
    [Test]
    public async Task MuxGroupWithoutSignalsHasEmptySignals()
    {
        MuxGroupSpec group = new(3);

        await Assert.That(group.Signals.IsDefault).IsFalse();
        await Assert.That(group.Signals.Length).IsEqualTo(0);
    }

    #endregion

    #region Physical value range

    /// <summary>Builds a one-signal layout of <paramref name="width"/> bits at bit 0, little-endian.</summary>
    /// <param name="width">Signal width in bits (1 to 64).</param>
    /// <param name="encoding">Numeric encoding of the signal.</param>
    /// <param name="factor">Scaling factor.</param>
    /// <returns>A layout of 8 bytes.</returns>
    private static SignalMessageLayout _OneSignal(int width, SignalValueEncoding encoding, double factor = 1)
        => new() { ByteLength = 8, Signals = [new("v", "V", 0, width, SignalEndian.Little, factor, 0,
            "") { ValueEncoding = encoding }] };

    /// <summary>Encodes <paramref name="physical"/> into <paramref name="layout"/> and returns the 64-bit little-endian
    /// wire value.</summary>
    /// <param name="layout">Layout with a signal named <c>v</c>.</param>
    /// <param name="physical">Physical value of <c>v</c>.</param>
    /// <returns>The first 8 payload bytes as a little-endian number.</returns>
    private static ulong _EncodeOne(SignalMessageLayout layout, double physical)
    {
        byte[] bytes = new byte[8];
        new SignalMessageLayer(layout, SignalMessageValueSet.For(layout).Set("v", physical)).WriteHeader(bytes);
        return BinaryPrimitives.ReadUInt64LittleEndian(bytes);
    }

    /// <summary>NaN and both infinities are rejected for every encoding, with the signal named, before any
    /// cast.</summary>
    [Test]
    [Arguments(double.NaN, SignalValueEncoding.Unsigned)]
    [Arguments(double.PositiveInfinity, SignalValueEncoding.Signed)]
    [Arguments(double.NegativeInfinity, SignalValueEncoding.Unsigned)]
    [Arguments(double.NaN, SignalValueEncoding.Float)]
    [Arguments(double.PositiveInfinity, SignalValueEncoding.Float)]
    public async Task NonFinitePhysicalValueIsRejectedWithTheSignalName(double physical, SignalValueEncoding encoding)
    {
        SignalMessageLayout layout = _OneSignal(64, encoding);

        ArgumentOutOfRangeException? error = await Assert.That(() => _EncodeOne(layout, physical))
            .Throws<ArgumentOutOfRangeException>();

        await Assert.That(error?.Message).Contains("Signal 'v' value must be finite.");
    }

    /// <summary>A finite value whose inverse scaling overflows to an infinity is rejected instead of being
    /// cast.</summary>
    [Test]
    [Arguments(SignalValueEncoding.Unsigned, 64)]
    [Arguments(SignalValueEncoding.Float, 64)]
    [Arguments(SignalValueEncoding.Float, 32)]
    public async Task ScaledOverflowIsRejected(SignalValueEncoding encoding, int width)
    {
        SignalMessageLayout layout = _OneSignal(width, encoding, factor: 1e-300);

        ArgumentOutOfRangeException? error = await Assert.That(() => _EncodeOne(layout, 1e300))
            .Throws<ArgumentOutOfRangeException>();

        await Assert.That(error?.Message).Contains("'v'");
    }

    /// <summary>A double that is finite but above the single range is rejected for a 32-bit float signal.</summary>
    [Test]
    public async Task Float32ValueAboveSingleRangeIsRejected()
    {
        SignalMessageLayout layout = _OneSignal(32, SignalValueEncoding.Float);

        await Assert.That(_EncodeOne(layout, 3.4e38)).IsEqualTo((ulong)BitConverter.SingleToUInt32Bits((float)3.4e38));
        await Assert.That(() => _EncodeOne(layout, 1e39)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>The largest and smallest value of each integer width builds; one step beyond fails.</summary>
    [Test]
    [Arguments(SignalValueEncoding.Signed, 8, 127d, 0x7FUL)]
    [Arguments(SignalValueEncoding.Signed, 8, -128d, 0x80UL)]
    [Arguments(SignalValueEncoding.Signed, 64, -9223372036854775808d, 0x8000000000000000UL)]
    [Arguments(SignalValueEncoding.Unsigned, 8, 255d, 0xFFUL)]
    [Arguments(SignalValueEncoding.Unsigned, 8, 254.5d, 0xFFUL)]
    [Arguments(SignalValueEncoding.Unsigned, 8, -128d, 0x80UL)]
    [Arguments(SignalValueEncoding.Unsigned, 64, -9223372036854775808d, 0x8000000000000000UL)]
    public async Task IntegerAtItsWidthLimitBuilds(SignalValueEncoding encoding, int width, double physical,
        ulong expected)
    {
        ulong mask = width == 64
            ? ulong.MaxValue
            : (1UL << width) - 1;

        ulong wire = _EncodeOne(_OneSignal(width, encoding), physical);

        await Assert.That(wire & mask).IsEqualTo(expected);
    }

    /// <summary>A value one step outside the signal width, or outside the 64-bit range, is rejected instead of being
    /// masked.</summary>
    [Test]
    [Arguments(SignalValueEncoding.Signed, 8, 128d, "exceeds 8-bit range")]
    [Arguments(SignalValueEncoding.Signed, 8, -129d, "exceeds 8-bit range")]
    [Arguments(SignalValueEncoding.Signed, 64, 9223372036854775808d, "exceeds 64-bit range")]
    [Arguments(SignalValueEncoding.Signed, 64, -1e19, "exceeds 64-bit range")]
    [Arguments(SignalValueEncoding.Unsigned, 8, 256d, "exceeds 8-bit maximum 255")]
    [Arguments(SignalValueEncoding.Unsigned, 8, 255.5d, "exceeds 8-bit maximum 255")]
    [Arguments(SignalValueEncoding.Unsigned, 8, -129d, "exceeds 8-bit range")]
    [Arguments(SignalValueEncoding.Unsigned, 64, 18446744073709551616d, "exceeds 64-bit range")]
    [Arguments(SignalValueEncoding.Unsigned, 64, -1e19, "exceeds 64-bit range")]
    public async Task IntegerBeyondItsWidthIsRejected(SignalValueEncoding encoding, int width, double physical,
        string reason)
    {
        SignalMessageLayout layout = _OneSignal(width, encoding);

        ArgumentOutOfRangeException? error = await Assert.That(() => _EncodeOne(layout, physical))
            .Throws<ArgumentOutOfRangeException>();

        await Assert.That(error?.Message).Contains("'v'");
        await Assert.That(error?.Message).Contains(reason);
    }

    #endregion

    #region Scaling parameters

    /// <summary>A NaN or infinite factor or offset is rejected when the spec is created or changed with
    /// <c>with</c>.</summary>
    [Test]
    [Arguments(double.NaN, 0d, "Factor")]
    [Arguments(double.PositiveInfinity, 0d, "Factor")]
    [Arguments(1d, double.NaN, "Offset")]
    [Arguments(1d, double.NegativeInfinity, "Offset")]
    public async Task NonFiniteScalingIsRejectedAtConstruction(double factor, double offset, string paramName)
    {
        ArgumentOutOfRangeException? created = await Assert.That(() => new SignalSpec("v", "V", 0, 8, SignalEndian.Little,
            factor, offset, ""))
            .Throws<ArgumentOutOfRangeException>();
        SignalSpec valid = new("v", "V", 0, 8, SignalEndian.Little, 1, 0, "");
        ArgumentOutOfRangeException? changed = await Assert.That(() => valid with { Factor = factor, Offset = offset })
            .Throws<ArgumentOutOfRangeException>();

        await Assert.That(created?.ParamName).IsEqualTo(paramName);
        await Assert.That(changed?.ParamName).IsEqualTo(paramName);
    }

    /// <summary>Finite scaling, the constant factor zero included, is kept unchanged by construction and
    /// <c>with</c>.</summary>
    [Test]
    public async Task FiniteScalingIsKept()
    {
        SignalSpec spec = new("v", "V", 0, 8, SignalEndian.Little, 0.25, -40, "");
        SignalSpec constant = spec with { Factor = 0, Offset = double.MaxValue };

        await Assert.That(spec.Factor).IsEqualTo(0.25);
        await Assert.That(spec.Offset).IsEqualTo(-40d);
        await Assert.That(constant.Factor).IsEqualTo(0d);
        await Assert.That(constant.Offset).IsEqualTo(double.MaxValue);
    }

    #endregion

    #region Mux selector width

    /// <summary>Builds a layout with a 2-bit selector at bit 0 and one group per value in
    /// <paramref name="groupValues"/>.</summary>
    /// <param name="width">Selector width in bits.</param>
    /// <param name="groupValues">Selector values of the groups.</param>
    /// <returns>A layout of 8 bytes.</returns>
    private static SignalMessageLayout _MuxLayout(int width, params ulong[] groupValues)
        => new()
        {
            ByteLength = 8,
            Mux = new("m", "M", 0, width, SignalEndian.Little),
            MuxGroups = [.. groupValues.Select(static value => new MuxGroupSpec(value))],
        };

    /// <summary>A group value that fits the selector builds; the next value fails with the group list named.</summary>
    [Test]
    public async Task MuxGroupValueMustFitTheSelectorWidth()
    {
        SignalMessageLayout fits = _MuxLayout(2, 0, 3);
        SignalMessageLayout tooWide = _MuxLayout(2, 0, 4);
        SignalMessageLayout full64 = _MuxLayout(64, ulong.MaxValue);
        byte[] bytes = new byte[8];

        new SignalMessageLayer(fits, SignalMessageValueSet.For(fits).SetRaw("m", 3)).WriteHeader(bytes);
        ArgumentOutOfRangeException? error = await Assert.That(() => new SignalMessageLayer(tooWide,
            SignalMessageValueSet.For(tooWide).SetRaw("m", 0)))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(bytes[0]).IsEqualTo((byte)0x03);
        await Assert.That(error?.ParamName).IsEqualTo("MuxGroups");
        await Assert.That(error?.Message).Contains("MuxValue 4 exceeds 2-bit multiplexor maximum 3.");

        new SignalMessageLayer(full64, SignalMessageValueSet.For(full64).SetRaw("m", ulong.MaxValue)).WriteHeader(bytes);
        await Assert.That(BinaryPrimitives.ReadUInt64LittleEndian(bytes)).IsEqualTo(ulong.MaxValue);
    }

    /// <summary>A raw selector value wider than the selector is rejected instead of being masked onto another
    /// group.</summary>
    [Test]
    public async Task RawSelectorValueMustFitTheSelectorWidth()
    {
        SignalMessageLayout layout = _MuxLayout(2, 0);

        ArgumentOutOfRangeException? error = await Assert.That(() => new SignalMessageLayer(layout,
            SignalMessageValueSet.For(layout).SetRaw("m", 4)))
            .Throws<ArgumentOutOfRangeException>();

        await Assert.That(error?.ParamName).IsEqualTo("values");
        await Assert.That(error?.Message).Contains("Multiplexer selector 'm' value 4 exceeds its 2-bit maximum 3.");
    }

    /// <summary>A physical selector value rounds half away from zero and must be finite, non-negative and fit the
    /// width.</summary>
    [Test]
    [Arguments(2.5d, true)]
    [Arguments(3d, true)]
    [Arguments(3.5d, false)]
    [Arguments(-1d, false)]
    [Arguments(double.NaN, false)]
    [Arguments(double.PositiveInfinity, false)]
    [Arguments(1e20, false)]
    public async Task PhysicalSelectorValueMustFitTheSelectorWidth(double physical, bool builds)
    {
        SignalMessageLayout layout = _MuxLayout(2, 3);
        SignalMessageValueSet values = SignalMessageValueSet.For(layout).Set("m", physical);
        byte[] bytes = new byte[8];

        if (builds)
        {
            new SignalMessageLayer(layout, values).WriteHeader(bytes);
            await Assert.That(bytes[0]).IsEqualTo((byte)0x03);
        }
        else
        {
            ArgumentOutOfRangeException? error = await Assert.That(() => new SignalMessageLayer(layout, values))
                .Throws<ArgumentOutOfRangeException>();
            await Assert.That(error?.Message).Contains("Multiplexer selector 'm'");
        }
    }

    #endregion
}
