// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Signal Message application layer for the new <see cref="FrameStack"/> API.
/// Carries either a structured bitfield layout (preferred) or a raw payload
/// blob (legacy, behind the explicit <see cref="FromRawBytes"/> factory).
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
/// In the structured mode the layer renders each <see cref="SignalSpec"/>
/// according to its bit position, byte order, type and linear scaling. The
/// test bridge uses the same <see cref="SignalMessageLayout"/> to configure
/// the parser for round-trip tests.
/// </para>
/// <para>
/// In the raw-bytes mode the layer just emits a caller-supplied byte blob,
/// preserving compatibility with tests that pre-compute the wire image
/// elsewhere.
/// </para>
/// <para>Thread safety: immutable struct, safe for concurrent use.</para>
/// </remarks>
public readonly struct SignalMessageLayer : IStatelessLayer, IPayloadLayer, IPseudoHeaderIndependent
{
    /// <summary>Privately owned wire bytes through the last signal. Trailing payload padding is emitted as zeroes.</summary>
    private readonly ReadOnlyMemory<byte> _WireBytes;

    /// <summary>Validates the finished layout and snapshots its encoded values for reuse across frames and threads.</summary>
    /// <param name="layout">PDU layout including static signals, selector and every possible mux group.</param>
    /// <param name="values">Values bound to this layout. The caller may change them after construction completes.</param>
    /// <exception cref="ArgumentException">The layout and values differ, or the layout cannot fit its declared payload.</exception>
    /// <exception cref="InvalidOperationException">Invalid mux selection or unrepresentable constant signal value.</exception>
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
    private SignalMessageLayer(ReadOnlyMemory<byte> bytes)
    {
        _WireBytes = bytes.ToArray();
        HeaderSize = bytes.Length;
    }

    /// <summary>Copies an encoded payload into a reusable Signal Message layer.</summary>
    /// <param name="bytes">Wire bytes to snapshot.</param>
    /// <returns>A layer that writes those bytes verbatim.</returns>
    public static SignalMessageLayer FromRawBytes(ReadOnlyMemory<byte> bytes) => new(bytes);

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

    /// <summary>Writes the selected signals into the zeroed, geometry-checked prefix of the private snapshot.</summary>
    /// <param name="dst">Zero-initialized wire image.</param>
    /// <param name="layout">Validated layout.</param>
    /// <param name="values">Physical and raw values to capture.</param>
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

    /// <inheritdoc />
    /// <remarks>No-op: payload bytes carry no length / checksum that needs patching.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ApplyPostFix(FixPhase phase, scoped Span<byte> frame, int myOffset, int myLength, scoped ref PostFixContext ctx)
    {
    }

    #region Encoder primitives

    /// <summary>
    /// Resolves the raw selector value for a mux signal: prefers an explicit
    /// raw value via <see cref="SignalMessageValueSet.SetRaw"/>, falls back to a
    /// physical value via <see cref="SignalMessageValueSet.Set"/> (no scaling for
    /// the selector itself), and otherwise throws so a missing mux value
    /// fails loudly instead of silently rendering group 0.
    /// </summary>
    private static ulong _ResolveMuxRaw(MuxSpec mux, SignalMessageValueSet values)
    {
        if (values.TryGetRaw(mux.Name, out ulong raw))
        {
            return raw;
        }
        if (values.TryGetPhysical(mux.Name, out double physical))
        {
            return (ulong)Math.Round(physical, MidpointRounding.AwayFromZero);
        }
        throw new InvalidOperationException(
            Invariant($"Multiplexer selector '{mux.Name}' has no value in the SignalMessageValueSet."));
    }

    /// <summary>
    /// Encodes a single static or mux-group signal into <paramref name="dst"/>:
    /// computes the raw bits from the value set, masks to <see cref="SignalSpec.BitLength"/>
    /// and writes them at <see cref="SignalSpec.StartBit"/> with the requested endianness.
    /// </summary>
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
    /// written as <see cref="SignalSpec.ValueEncoding"/>. Integers are rounded half away from zero and cut to
    /// <see cref="SignalSpec.BitLength"/> as two's complement (a negative unsigned value wraps); a float is written as
    /// its IEEE 754 single (32 bits) or double (64 bits) pattern.
    /// </summary>
    /// <param name="sig">The signal. A zero factor represents the constant physical value Offset.</param>
    /// <param name="physical">Physical value to encode.</param>
    /// <returns>The raw bit pattern in the low <see cref="SignalSpec.BitLength"/> bits.</returns>
    private static ulong _ToRawBits(SignalSpec sig, double physical)
    {
        if (sig.Factor == 0.0)
        {
            if (physical != sig.Offset)
            {
                throw new InvalidOperationException(
                    Invariant($"Signal '{sig.Name}' has factor zero and can only encode its offset {sig.Offset}, received {physical}."));
            }

            return 0;
        }

        double scaled = (physical - sig.Offset) / sig.Factor;

        // IEEE 754 stores the fractional value directly after reversing the physical scaling.
        if (sig.ValueEncoding == SignalValueEncoding.Float)
        {
            if (sig.BitLength == 32)
            {
                return BitConverter.SingleToUInt32Bits((float)scaled);
            }

            return BitConverter.DoubleToUInt64Bits(scaled);
        }

        double rounded = Math.Round(scaled, MidpointRounding.AwayFromZero);
        // Nonnegative unsigned values include the upper half of UInt64. Negative inputs retain two's-complement masking.
        ulong raw = sig.ValueEncoding == SignalValueEncoding.Unsigned && rounded >= 0
            ? unchecked((ulong)rounded)
            : unchecked((ulong)(long)rounded);
        ulong mask = sig.BitLength == 64 ? ulong.MaxValue : (1UL << sig.BitLength) - 1;
        return raw & mask;
    }

    /// <summary>
    /// Writes the lowest <paramref name="bitLength"/> bits of <paramref name="raw"/>
    /// at <paramref name="startBit"/> in <paramref name="dst"/> with the given
    /// endianness. The bit order matches extraction in the parser's <c>SignalMessageBits</c>.
    /// </summary>
    private static void _WriteRawBits(scoped Span<byte> dst, int startBit, int bitLength, ulong raw, SignalEndian endian)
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
