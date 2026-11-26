// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Single Source of Truth describing one Signal Message as a structured bitfield
/// layout. The same in-memory definition feeds three consumers in a test:
/// <list type="bullet">
///   <item>the FrameBuilder <see cref="SignalMessageLayer"/>'s bitfield encoder,</item>
///   <item>the parser-side JSON config (via the test bridge),</item>
///   <item>the tshark UAT profile generator.</item>
/// </list>
/// </summary>
/// <remarks>
/// The layout mirrors the parser-side
/// <c>SignalMessageConfig</c> JSON model verbatim but uses typed enums
/// (<see cref="SignalEndian"/>, <see cref="SignalValueEncoding"/>) instead of string fields. This lets the
/// FrameBuilder pick a meaningful encoder at compile time without a
/// string-switch on every byte.
/// <para>Thread safety: instances are immutable after construction.</para>
/// </remarks>
public sealed class SignalMessageLayout
{
    /// <summary>Exclusive end byte of the furthest static signal.</summary>
    private readonly int _StaticBytes;

    /// <summary>Exclusive end byte across all possible mux groups.</summary>
    private readonly int _GroupBytes;

    /// <summary>Machine-readable message protocol name (unique; also the container field name).</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Human-readable message UI name for the container field.</summary>
    public string UiName { get; init; } = string.Empty;

    /// <summary>Optional legacy tag; not serialized to parser JSON.</summary>
    public uint PduId
    {
        get; init;
    }

    /// <summary>Total wire-length of the PDU payload in bytes.</summary>
    public int ByteLength
    {
        get; init;
    }

    /// <summary>Static signals — always present in every emitted frame.</summary>
    /// <exception cref="ArgumentException">A signal has an invalid start bit, width, byte order or numeric encoding.</exception>
    public ImmutableArray<SignalSpec> Signals
    {
        get;
        init
        {
            _StaticBytes = _RequiredSignalBytes(value.AsSpan());
            field = value;
        }
    } = [];

    /// <summary>
    /// Optional multiplexer selector: when set, exactly one of the
    /// <see cref="MuxGroups"/> is rendered in addition to the static
    /// <see cref="Signals"/>, picked by the selector value at runtime.
    /// </summary>
    public MuxSpec? Mux
    {
        get; init;
    }

    /// <summary>Multiplexer groups; only the group matching the active selector value is rendered.</summary>
    /// <exception cref="ArgumentException">A group signal has an invalid start bit, width, byte order or numeric encoding.</exception>
    public ImmutableArray<MuxGroupSpec> MuxGroups
    {
        get;
        init
        {
            int required = 0;
            foreach (MuxGroupSpec group in value.AsSpan())
            {
                required = Math.Max(required, _RequiredSignalBytes(group.Signals.AsSpan()));
            }

            _GroupBytes = required;
            field = value;
        }
    } = [];

    /// <summary>
    /// Dispatch-table bindings (e.g. <c>can.id</c>, <c>pdu_transport.id</c>,
    /// <c>udp.port</c>) under which the parser shall register this PDU. The
    /// FrameBuilder itself does not consume these; the test bridge writes
    /// them into the parser JSON and the UAT profile so all three sides
    /// agree on dispatch.
    /// </summary>
    public ImmutableArray<DispatchBinding> DispatchBindings { get; init; } = [];

    /// <summary>Checks the finished layout against its declared length, after all init properties have been assigned.</summary>
    /// <returns>The payload prefix that can contain signal bits. The remaining bytes are padding.</returns>
    internal int GetRequiredBytes()
    {
        int required = Math.Max(_StaticBytes, _GroupBytes);
        if (Mux is MuxSpec mux)
        {
            required = Math.Max(required, _EndByte(mux.Name, mux.StartBit, mux.BitLength, mux.Endian));
        }

        if (ByteLength < required)
        {
            throw new ArgumentException(Invariant($"Layout '{Name}' declares {ByteLength} bytes but its signals require {required}."), nameof(ByteLength));
        }

        return required;
    }

    /// <summary>Computes the exclusive end byte in Intel or Motorola bit order without adding widths to a potentially large start bit.</summary>
    /// <param name="name">Signal or selector name for diagnostics.</param>
    /// <param name="startBit">First wire bit according to the byte order.</param>
    /// <param name="width">Field width in bits.</param>
    /// <param name="endian">Wire byte order.</param>
    /// <returns>Number of payload bytes needed to include the last bit.</returns>
    private static int _EndByte(string name, int startBit, int width, SignalEndian endian)
    {
        if (startBit < 0 || width is < 1 or > 64 || endian is not (SignalEndian.Big or SignalEndian.Little))
        {
            throw new ArgumentException(Invariant($"Signal '{name}' has an invalid start bit ({startBit}), width ({width}), or byte order ({endian})."));
        }

        int bit = startBit % 8;
        int skipped = endian == SignalEndian.Little ? bit : 7 - bit;
        return startBit / 8 + (skipped + width + 7) / 8;
    }

    /// <summary>Validates encodings and computes the largest extent once per signal collection.</summary>
    /// <param name="signals">Static signals or signals in one mux group.</param>
    /// <returns>Required byte count, or zero for an empty collection.</returns>
    private static int _RequiredSignalBytes(ReadOnlySpan<SignalSpec> signals)
    {
        int required = 0;
        foreach (ref readonly SignalSpec signal in signals)
        {
            if (signal.ValueEncoding == SignalValueEncoding.Float && signal.BitLength is not (32 or 64))
            {
                throw new ArgumentException(Invariant($"Float signal '{signal.Name}' needs 32 or 64 bits, received {signal.BitLength}."), nameof(signals));
            }

            if (signal.ValueEncoding is not (SignalValueEncoding.Unsigned or SignalValueEncoding.Signed or SignalValueEncoding.Float))
            {
                throw new ArgumentException(Invariant($"Signal '{signal.Name}' has an unknown value encoding."), nameof(signals));
            }

            required = Math.Max(required, _EndByte(signal.Name, signal.StartBit, signal.BitLength, signal.Endian));
        }

        return required;
    }
}

/// <summary>
/// Definition of a single signal within a <see cref="SignalMessageLayout"/>:
/// bit position, encoding, scaling and (optionally) discrete value names.
/// </summary>
/// <remarks>
/// The bit-numbering follows the dissector convention in <c>SignalMessageProtocol</c>:
/// for big-endian, <see cref="StartBit"/> is the MSB position; for little-endian, it is the LSB position.
/// </remarks>
/// <param name="Name">Layout-local encoder key. The test JSON bridge writes the parser field name as <c>{message}.{Name}</c>.</param>
/// <param name="UiName">Human-readable signal UI name written into JSON <c>ui_name</c>.</param>
/// <param name="StartBit">Bit position of the signal start (MSB for big-endian, LSB for little-endian).</param>
/// <param name="BitLength">Number of bits to encode (1-64).</param>
/// <param name="Endian">Byte / bit order the signal uses on the wire.</param>
/// <param name="Factor">Linear scaling factor: physical = value * factor + offset.</param>
/// <param name="Offset">Linear scaling offset: physical = value * factor + offset.</param>
/// <param name="Unit">Physical unit string (e.g. <c>"rpm"</c>, <c>"°C"</c>); pass-through to parser/UAT.</param>
public readonly record struct SignalSpec(
    string Name,
    string UiName,
    int StartBit,
    int BitLength,
    SignalEndian Endian,
    double Factor,
    double Offset,
    string Unit)
{
    #region Properties

    /// <summary>
    /// How the bits carry the value: unsigned (the default of a new spec), two's complement signed, or IEEE 754 float
    /// (32 or 64 bits). The encoder writes physical values in this form, and the test bridges write it as the parser's
    /// JSON <c>value_type</c> and the dissector profile's data type.
    /// </summary>
    public SignalValueEncoding ValueEncoding { get; init; }

    /// <summary>
    /// Optional map raw bit pattern → display name (e.g. <c>0 → "Off"</c>; a signed −1 at 8 bits is <c>0xFF</c>);
    /// passed through to the parser config and the tshark UAT.
    /// </summary>
    internal ImmutableDictionary<ulong, string>? ValueNames { get; init; }

    #endregion
}

/// <summary>
/// Multiplexer selector: a small bit-field within the same PDU that selects
/// which <see cref="MuxGroupSpec"/> is currently active.
/// </summary>
/// <param name="Name">Layout-local mux encoder key. The test JSON bridge writes the parser field name as <c>{message}.{Name}</c>.</param>
/// <param name="UiName">Multiplexer UI name written into JSON <c>ui_name</c>.</param>
/// <param name="StartBit">Bit position of the selector (same convention as <see cref="SignalSpec.StartBit"/>).</param>
/// <param name="BitLength">Number of bits in the selector (1-64).</param>
/// <param name="Endian">Byte / bit order used by the selector.</param>
public readonly record struct MuxSpec(
    string Name,
    string UiName,
    int StartBit,
    int BitLength,
    SignalEndian Endian);

/// <summary>
/// A group of mux-conditional signals: only rendered when the multiplexer
/// selector equals <see cref="MuxValue"/>.
/// </summary>
/// <param name="MuxValue">Selector value that activates this group.</param>
public readonly record struct MuxGroupSpec(ulong MuxValue)
{
    #region Properties

    /// <summary>Signals contained in this group.</summary>
    internal ImmutableArray<SignalSpec> Signals { get; init; }

    #endregion
}

/// <summary>
/// Parser-table binding for dynamic dispatch registration.
/// </summary>
/// <remarks>
/// Mirrors the parser's <c>dispatch_bindings</c> list and the tshark dissector's
/// dispatch-table preferences: the same binding is emitted in three places
/// to keep all consumers in lock-step.
/// </remarks>
/// <param name="Table">Dispatch-table name (e.g. <c>"can.id"</c>, <c>"pdu_transport.id"</c>, <c>"udp.port"</c>).</param>
/// <param name="Key">Key value at which this PDU is registered.</param>
public readonly record struct DispatchBinding(string Table, ulong Key);

/// <summary>
/// How a <see cref="SignalSpec"/> carries its value in its bits; the counterpart of the parser's JSON <c>value_type</c>.
/// </summary>
/// <remarks>Sync: SignalMessageConfigBridge omits the unsigned default and writes <c>signed</c> or <c>float</c> for typed signals.</remarks>
public enum SignalValueEncoding : byte
{
    /// <summary>Plain binary number (0 to 2^n − 1).</summary>
    Unsigned = 0,

    /// <summary>Two's complement (−2^(n−1) to 2^(n−1) − 1).</summary>
    Signed = 1,

    /// <summary>IEEE 754: 32 bits single, 64 bits double precision.</summary>
    Float = 2,
}

/// <summary>
/// Byte / bit order convention used by a signal or multiplexer selector.
/// </summary>
public enum SignalEndian : byte
{
    /// <summary>Motorola order; <c>start_bit</c> is the MSB position.</summary>
    Big = 0,

    /// <summary>Intel order; <c>start_bit</c> is the LSB position.</summary>
    Little = 1,
}
