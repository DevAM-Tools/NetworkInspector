// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Signal Message application layer for the <see cref="FrameStack"/> API.
/// Carries either a structured bitfield layout encoded by the constructor (preferred)
/// or caller-encoded bytes that <see cref="FromRawBytes"/> writes verbatim.
/// </summary>
/// <remarks>
/// <para>Capabilities:</para>
/// <list type="bullet">
///   <item><see cref="IPayloadLayer"/> — pure terminal payload carrier; no
///   layer can chain underneath it.</item>
///   <item><see cref="IStatelessLayer"/> — no per-frame mutable state.</item>
///   <item><see cref="IPseudoHeaderIndependent"/> — needs no transport pseudo
///   header.</item>
/// </list>
/// <para>
/// In the structured mode the constructor encodes each <see cref="SignalSpec"/>
/// according to its bit position, byte order, type and linear scaling once, and
/// throws there on an invalid value; <see cref="WriteHeader"/> only copies the
/// encoded bytes and never throws. The test bridge uses the same
/// <see cref="SignalMessageLayout"/> to configure the parser for round-trip tests.
/// </para>
/// <para>
/// In the raw-bytes mode the layer emits a copy of caller-supplied bytes, for
/// tests that compute the wire image elsewhere.
/// </para>
/// <para>Thread safety: immutable struct, safe for concurrent use.</para>
/// </remarks>
public readonly struct SignalMessageLayer : IFixPhaseParticipant, IStatelessLayer, IPayloadLayer,
    IPseudoHeaderIndependent
{
    #region Construction and encoding

    /// <summary>Privately owned wire bytes through the last signal. Trailing payload padding is emitted as
    /// zeroes.</summary>
    private readonly ReadOnlyMemory<byte> _WireBytes;

    /// <summary>Validates the finished layout and snapshots its encoded values for reuse across frames and
    /// threads.</summary>
    /// <param name="layout">PDU layout including static signals, selector and every possible mux group.</param>
    /// <param name="values">Values bound to this layout. The caller may change them after construction
    /// completes.</param>
    /// <exception cref="ArgumentException">The layout and values differ, or the layout cannot fit its declared
    /// payload.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A physical value is NaN or infinite, its scaled raw value overflows or does not fit the signal width, a mux
    /// group
    /// value or the selector value exceeds the selector width. The message names the signal or selector.
    /// </exception>
    /// <exception cref="InvalidOperationException">Invalid mux selection or unrepresentable constant signal
    /// value.</exception>
    public SignalMessageLayer(SignalMessageLayout layout, SignalMessageValueSet values)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(values);
        if (!ReferenceEquals(values.Layout, layout))
        {
            throw new ArgumentException("SignalMessageValueSet was built for a different SignalMessageLayout instance.", nameof(values));
        }

        // Read mutable input only during construction. Publish the private buffer after the entire encoding succeeds.
        byte[] encoded = new byte[layout.GetRequiredBytes()];
        _EncodeLayout(encoded, layout, values);
        _WireBytes = encoded;
        HeaderSize = layout.ByteLength;
    }

    /// <summary>Owns a copy of an already encoded payload so the source buffer can be reused immediately.</summary>
    /// <param name="bytes">Encoded payload; copied, and its length becomes <see cref="HeaderSize"/>.</param>
    private SignalMessageLayer(ReadOnlyMemory<byte> bytes)
    {
        _WireBytes = bytes.ToArray();
        HeaderSize = bytes.Length;
    }

    /// <summary>Copies an encoded payload into a reusable Signal Message layer.</summary>
    /// <param name="bytes">Wire bytes to snapshot.</param>
    /// <returns>A layer that writes those bytes verbatim.</returns>
    public static SignalMessageLayer FromRawBytes(ReadOnlyMemory<byte> bytes) => new(bytes);

    /// <summary>Writes the selected signals into the zeroed, geometry-checked prefix of the private snapshot.</summary>
    /// <param name="dst">Zero-initialized wire image.</param>
    /// <param name="layout">Validated layout.</param>
    /// <param name="values">Physical and raw values to capture.</param>
    /// <exception cref="ArgumentOutOfRangeException">A signal or selector value cannot be encoded in its
    /// width.</exception>
    /// <exception cref="InvalidOperationException">
    /// The selector has no value, matches no mux group, or a constant signal receives a value other than its offset.
    /// </exception>
    private static void _EncodeLayout(scoped Span<byte> dst, SignalMessageLayout layout, SignalMessageValueSet values)
    {
        // Static signals are always rendered.
        foreach (ref readonly SignalSpec sig in layout.Signals.AsSpan())
        {
            _EncodeSignal(dst, sig, values);
        }

        // Mux: write the selector, then render only the matching group.
        if (layout.Mux is not null)
        {
            MuxSpec mux = layout.Mux.Value;
            ulong muxRaw = _ResolveMuxRaw(mux, values);

            // Emit selector itself as a virtual unsigned signal.
            _WriteRawBits(dst, mux.StartBit, mux.BitLength, muxRaw, mux.Endian);

            bool matched = false;
            foreach (MuxGroupSpec group in layout.MuxGroups.AsSpan())
            {
                if (group.MuxValue == muxRaw)
                {
                    foreach (ref readonly SignalSpec sig in group.Signals.AsSpan())
                    {
                        _EncodeSignal(dst, sig, values);
                    }
                    matched = true;
                    break;
                }
            }
            if (!matched)
            {
                throw new InvalidOperationException(
                    Invariant($"Multiplexer '{mux.Name}' value {muxRaw} does not match any configured MuxGroup."));
            }
        }
    }

    #endregion

    #region Layer contract

    /// <inheritdoc />
    public int HeaderSize { get; }

    /// <inheritdoc />
    public void WriteHeader(scoped Span<byte> dst)
    {
        // Validate the complete destination before touching it, including padding beyond the last signal.
        Span<byte> header = dst[..HeaderSize];
        _WireBytes.Span.CopyTo(header);
        header[_WireBytes.Length..].Clear();
    }

    /// <summary>Returns the phases in which <see cref="ApplyPostFix"/> acts
    /// (<see cref="IFixPhaseParticipant"/>).</summary>
    /// <returns>Every phase in which <see cref="ApplyPostFix"/> writes a frame byte or a context member.</returns>
    /// <remarks>Sync: <see cref="ApplyPostFix"/> (a phase it starts acting in joins this set).</remarks>
    FixPhaseMask IFixPhaseParticipant.FixPhases() => FixPhaseMask.None;

    /// <inheritdoc />
    /// <remarks>
    /// No-op: payload bytes carry no length / checksum that needs patching.
    /// Sync: <see cref="IFixPhaseParticipant.FixPhases"/> (lists every phase this method acts in).
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ApplyPostFix(FixPhase phase, scoped Span<byte> frame, int myOffset, int myLength,
        scoped ref PostFixContext ctx)
    {
    }

    #endregion

    #region Encoder primitives

    /// <summary>
    /// Resolves the raw selector value for a mux signal: prefers an explicit
    /// raw value via <see cref="SignalMessageValueSet.SetRaw"/>, falls back to a
    /// physical value via <see cref="SignalMessageValueSet.Set"/> (no scaling for
    /// the selector itself), and otherwise throws so a missing mux value
    /// fails loudly instead of silently rendering group 0.
    /// </summary>
    /// <param name="mux">Selector whose width the layout has already validated (1 to 64 bits).</param>
    /// <param name="values">Value set that holds the selector value under <see cref="MuxSpec.Name"/>.</param>
    /// <returns>The selector value; it fits <see cref="MuxSpec.BitLength"/> bits.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The physical selector value is NaN, infinite or negative, or the selector value exceeds the selector width.
    /// </exception>
    /// <exception cref="InvalidOperationException">The value set holds no selector value.</exception>
    private static ulong _ResolveMuxRaw(MuxSpec mux, SignalMessageValueSet values)
    {
        // The writer keeps only the low BitLength bits: a wider value would put another group's selector on the wire
        // while this group's signals are encoded, so a parser would decode them with the wrong schema.
        ulong maxMux = mux.BitLength == 64
            ? ulong.MaxValue
            : (1UL << mux.BitLength) - 1UL;
        if (values.TryGetRaw(mux.Name, out ulong raw))
        {
            if (raw > maxMux)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(values),
                    raw,
                    Invariant($"Multiplexer selector '{mux.Name}' value {raw} exceeds its {mux.BitLength}-bit maximum {maxMux}."));
            }

            return raw;
        }

        if (values.TryGetPhysical(mux.Name, out double physical))
        {
            return _PhysicalSelectorToRaw(mux, physical, maxMux);
        }

        throw new InvalidOperationException(
            Invariant($"Multiplexer selector '{mux.Name}' has no value in the SignalMessageValueSet."));
    }

    /// <summary>Rounds a physical selector value half away from zero and checks it against the selector
    /// width.</summary>
    /// <param name="mux">Selector, for the error message.</param>
    /// <param name="physical">Physical selector value; the selector has no scaling.</param>
    /// <param name="maxMux">Largest value the selector width holds.</param>
    /// <returns>The selector value as an unsigned integer.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="physical"/> is NaN, infinite, negative after rounding, or above <paramref name="maxMux"/>.
    /// </exception>
    private static ulong _PhysicalSelectorToRaw(MuxSpec mux, double physical, ulong maxMux)
    {
        // Invariant: the range check runs on the double before the cast. A double-to-integer cast of NaN, an infinity
        // or a value outside the target range has no portable result, so it never decides a wire bit.
        const double MaxUInt64ExclusiveExact = 18446744073709551616.0;
        double rounded = Math.Round(physical, MidpointRounding.AwayFromZero);
        if (!double.IsFinite(rounded) || rounded < 0.0 || rounded >= MaxUInt64ExclusiveExact)
        {
            throw new ArgumentOutOfRangeException(
                nameof(physical),
                physical,
                Invariant($"Multiplexer selector '{mux.Name}' value must be a finite, non-negative 64-bit number."));
        }

        ulong value = (ulong)rounded;
        if (value > maxMux)
        {
            throw new ArgumentOutOfRangeException(
                nameof(physical),
                physical,
                Invariant($"Multiplexer selector '{mux.Name}' value {value} exceeds its {mux.BitLength}-bit maximum {maxMux}."));
        }

        return value;
    }

    /// <summary>
    /// Encodes a single static or mux-group signal into <paramref name="dst"/>:
    /// computes the raw bits from the value set, masks to <see cref="SignalSpec.BitLength"/>
    /// and writes them at <see cref="SignalSpec.StartBit"/> with the requested endianness.
    /// </summary>
    /// <param name="dst">Wire image the layout's geometry check already sized for the signal.</param>
    /// <param name="sig">Signal to encode.</param>
    /// <param name="values">Value set; a raw value wins over a physical one, an unset signal writes zero bits.</param>
    /// <exception cref="ArgumentOutOfRangeException">The physical value cannot be encoded (see
    /// <see cref="_ToRawBits"/>).</exception>
    /// <exception cref="InvalidOperationException">A constant signal receives a value other than its
    /// offset.</exception>
    private static void _EncodeSignal(scoped Span<byte> dst, SignalSpec sig, SignalMessageValueSet values)
    {
        ulong raw;

        // Raw values bypass scaling and type interpretation entirely.
        if (values.TryGetRaw(sig.Name, out ulong explicitRaw))
        {
            raw = explicitRaw;
        }
        else if (values.TryGetPhysical(sig.Name, out double physical))
        {
            raw = _ToRawBits(sig, physical);
        }
        else
        {
            // An unset signal contributes zero bits, including when it overlaps a previous signal.
            raw = 0;
        }

        _WriteRawBits(dst, sig.StartBit, sig.BitLength, raw, sig.Endian);
    }

    /// <summary>
    /// Converts a physical (post-scaled) signal value into raw bits: <c>value = (physical - offset) / factor</c>,
    /// written as <see cref="SignalSpec.ValueEncoding"/>. Integers are rounded half away from zero and must fit
    /// <see cref="SignalSpec.BitLength"/> (<see cref="_ConvertScaledDoubleToRawBits"/>); a float is written as its
    /// IEEE 754 single (32 bits) or double (64 bits) pattern.
    /// </summary>
    /// <param name="sig">The signal. A zero factor represents the constant physical value Offset.</param>
    /// <param name="physical">Physical value to encode.</param>
    /// <returns>
    /// The raw bit pattern; the low <see cref="SignalSpec.BitLength"/> bits carry it and the writer ignores the rest.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="physical"/> is NaN or infinite, its scaled value overflows, or the integer does not fit.
    /// </exception>
    /// <exception cref="InvalidOperationException">A constant signal (factor zero) receives a value other than its
    /// offset.</exception>
    private static ulong _ToRawBits(SignalSpec sig, double physical)
    {
        // NaN and the infinities have no physical meaning: reject them before any arithmetic, for every encoding. A
        // float signal that must carry a NaN or infinity pattern takes it as a raw value (SetRaw).
        if (!double.IsFinite(physical))
        {
            throw new ArgumentOutOfRangeException(nameof(physical), physical, Invariant($"Signal '{sig.Name}' value must be finite."));
        }

        if (sig.Factor == 0.0)
        {
            if (physical != sig.Offset)
            {
                throw new InvalidOperationException(
                    Invariant($"Signal '{sig.Name}' has factor zero and can only encode its offset {sig.Offset}, ")
                    + Invariant($"received {physical}."));
            }

            return 0;
        }

        // IEEE 754 stores the fractional value directly after reversing the physical scaling.
        if (sig.ValueEncoding == SignalValueEncoding.Float)
        {
            return _ToFloatBits(sig, physical);
        }

        return _ConvertScaledDoubleToRawBits(sig, physical);
    }

    /// <summary>Scales a finite physical value of a float signal and returns its IEEE 754 bit pattern.</summary>
    /// <param name="sig">Float signal of 32 or 64 bits with a non-zero factor.</param>
    /// <param name="physical">Finite physical value.</param>
    /// <returns>The single (32 bits) or double (64 bits) pattern of the scaled value.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The scaled value is infinite in the signal's
    /// precision.</exception>
    private static ulong _ToFloatBits(SignalSpec sig, double physical)
    {
        double scaled = (physical - sig.Offset) / sig.Factor;
        if (sig.BitLength == 32)
        {
            // A double above the single range rounds to an infinity: reject it instead of writing a value never set.
            float single = (float)scaled;
            if (!float.IsFinite(single))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(physical),
                    physical,
                    Invariant($"Scaled signal '{sig.Name}' value overflows a 32-bit float."));
            }

            return BitConverter.SingleToUInt32Bits(single);
        }

        if (!double.IsFinite(scaled))
        {
            throw new ArgumentOutOfRangeException(nameof(physical), physical, Invariant($"Scaled signal '{sig.Name}' value overflowed."));
        }

        return BitConverter.DoubleToUInt64Bits(scaled);
    }

    /// <summary>
    /// Scales a finite physical value of an integer signal, rounds it half away from zero and checks it against the
    /// signal width before any cast, so x64 and ARM64 produce the same bits or the same exception.
    /// </summary>
    /// <param name="spec">Signed or unsigned integer signal with a non-zero factor.</param>
    /// <param name="physical">Finite physical value (<see cref="_ToRawBits"/> rejects the others).</param>
    /// <returns>
    /// The two's-complement pattern of the rounded value. An unsigned signal also takes a negative value down to
    /// <c>-2^(BitLength-1)</c> as its two's-complement pattern, so <c>-1</c> writes all ones.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The scaled value overflows, leaves the 64-bit range, or does not fit <see cref="SignalSpec.BitLength"/>.
    /// </exception>
    private static ulong _ConvertScaledDoubleToRawBits(SignalSpec spec, double physical)
    {
        double scaled = (physical - spec.Offset) / spec.Factor;
        if (!double.IsFinite(scaled))
        {
            throw new ArgumentOutOfRangeException(nameof(physical), physical, Invariant($"Scaled signal '{spec.Name}' value overflowed."));
        }

        double rounded = Math.Round(scaled, MidpointRounding.AwayFromZero);

        // Invariant: every bound is an exact double, so each comparison decides before a cast. A cast of a double
        // outside the target range has no portable result and must never decide a wire bit.
        // Lower bound: -2^63 (-9223372036854775808.0 is exact in IEEE 754 double).
        // Exclusive upper bound for 64-bit unsigned: 2^64 (18446744073709551616.0 is exact in IEEE 754 double).
        const double MinInt64Exact = -9223372036854775808.0;
        const double MaxUInt64ExclusiveExact = 18446744073709551616.0;
        const double MaxInt64ExclusiveExact = 9223372036854775808.0;

        if (spec.ValueEncoding == SignalValueEncoding.Signed)
        {
            if (rounded < MinInt64Exact || rounded >= MaxInt64ExclusiveExact)
            {
                throw new ArgumentOutOfRangeException(nameof(physical), physical, Invariant($"Signed signal '{spec.Name}' exceeds 64-bit range."));
            }

            long signedVal = (long)rounded;
            if (spec.BitLength < 64)
            {
                long minSigned = -(1L << (spec.BitLength - 1));
                long maxSigned = (1L << (spec.BitLength - 1)) - 1L;
                if (signedVal < minSigned || signedVal > maxSigned)
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(physical),
                        physical,
                        Invariant($"Signed signal '{spec.Name}' exceeds {spec.BitLength}-bit range."));
                }
            }

            return unchecked((ulong)signedVal);
        }

        // Unsigned: allow negative two's-complement bit patterns within the signed range (for example -1 -> all ones)
        // and non-negative values up to 2^BitLength - 1.
        if (rounded < MinInt64Exact || rounded >= MaxUInt64ExclusiveExact)
        {
            throw new ArgumentOutOfRangeException(nameof(physical), physical, Invariant($"Unsigned signal '{spec.Name}' exceeds 64-bit range."));
        }

        if (rounded < 0.0)
        {
            long negVal = (long)rounded;
            if (spec.BitLength < 64 && negVal < -(1L << (spec.BitLength - 1)))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(physical),
                    physical,
                    Invariant($"Negative raw pattern on '{spec.Name}' exceeds {spec.BitLength}-bit range."));
            }

            return unchecked((ulong)negVal);
        }

        ulong unsignedVal = (ulong)rounded;
        ulong maxUnsigned = spec.BitLength == 64
            ? ulong.MaxValue
            : (1UL << spec.BitLength) - 1UL;
        if (unsignedVal > maxUnsigned)
        {
            throw new ArgumentOutOfRangeException(
                nameof(physical),
                physical,
                Invariant($"Unsigned signal '{spec.Name}' exceeds {spec.BitLength}-bit maximum {maxUnsigned}."));
        }

        return unsignedVal;
    }

    /// <summary>
    /// Writes the lowest <paramref name="bitLength"/> bits of <paramref name="raw"/>
    /// at <paramref name="startBit"/> in <paramref name="dst"/> with the given
    /// endianness. The bit order matches extraction in the parser's <c>SignalMessageBits</c>.
    /// </summary>
    /// <param name="dst">Wire image; the bits outside the field keep their value.</param>
    /// <param name="startBit">Field position: MSB for big-endian, LSB for little-endian signals.</param>
    /// <param name="bitLength">Field width, 1 to 64 bits; validated by the layout.</param>
    /// <param name="raw">Raw value; bits above <paramref name="bitLength"/> are ignored.</param>
    /// <param name="endian">Byte order of the field.</param>
    /// <remarks>Sync: the parser's <c>SignalMessageBits</c> (bit order of extraction).</remarks>
    private static void _WriteRawBits(scoped Span<byte> dst, int startBit, int bitLength, ulong raw,
        SignalEndian endian)
    {
        if (endian == SignalEndian.Big)
        {
            _WriteBigEndianBits(dst, startBit, bitLength, raw);
        }
        else
        {
            _WriteLittleEndianBits(dst, startBit, bitLength, raw);
        }
    }

    /// <summary>
    /// Big-endian / Motorola writeback: <paramref name="startBit"/> is the
    /// MSB position of the field; bits flow from MSB to LSB across byte
    /// boundaries with each new byte starting at bit position 7.
    /// </summary>
    /// <param name="dst">Wire image; the bits outside the field keep their value.</param>
    /// <param name="startBit">Bit position of the field's most significant bit.</param>
    /// <param name="bitLength">Field width in bits.</param>
    /// <param name="raw">Raw value; its low <paramref name="bitLength"/> bits are written.</param>
    private static void _WriteBigEndianBits(scoped Span<byte> dst, int startBit, int bitLength, ulong raw)
    {
        int bytePos = startBit / 8;
        int bitPos = startBit % 8;
        int bitsRemaining = bitLength;

        while (bitsRemaining > 0)
        {
            int available = bitPos + 1;
            int bitsToWrite = Math.Min(available, bitsRemaining);
            int shift = bitPos - bitsToWrite + 1;
            byte mask = (byte)((1 << bitsToWrite) - 1);

            // Top `bitsToWrite` bits of the as-yet-unconsumed portion of raw.
            int chunkStartBit = bitsRemaining - bitsToWrite;
            byte chunk = (byte)((raw >> chunkStartBit) & mask);

            byte clearedByte = (byte)(dst[bytePos] & ~(mask << shift));
            dst[bytePos] = (byte)(clearedByte | (chunk << shift));

            bitsRemaining -= bitsToWrite;
            bytePos++;
            bitPos = 7;
        }
    }

    /// <summary>
    /// Little-endian / Intel writeback: <paramref name="startBit"/> is the
    /// LSB position of the field; bit i of <paramref name="raw"/> ends up at
    /// (byteIndex = (startBit + i) / 8, bitIndex = (startBit + i) % 8).
    /// </summary>
    /// <param name="dst">Wire image; the bits outside the field keep their value.</param>
    /// <param name="startBit">Bit position of the field's least significant bit.</param>
    /// <param name="bitLength">Field width in bits.</param>
    /// <param name="raw">Raw value; its low <paramref name="bitLength"/> bits are written.</param>
    private static void _WriteLittleEndianBits(scoped Span<byte> dst, int startBit, int bitLength, ulong raw)
    {
        int firstByte = startBit / 8;
        int firstBit = startBit % 8;
        for (int i = 0; i < bitLength; i++)
        {
            int byteIndex = firstByte + (firstBit + i) / 8;
            int bitIndex = (firstBit + i) % 8;

            if ((raw & (1UL << i)) != 0)
            {
                dst[byteIndex] |= (byte)(1 << bitIndex);
            }
            else
            {
                dst[byteIndex] &= (byte)~(1 << bitIndex);
            }
        }
    }

    #endregion
}
