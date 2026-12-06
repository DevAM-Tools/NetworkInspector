// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Protocols.SignalMessage;

/// <summary>
/// Compact, immutable description of one signal for the parse hot path.
/// The members are declared with extraction and scaling first, then ids and text; the runtime is free to reorder the
/// fields of a struct that contains references, so the order is documentation, not a layout guarantee.
/// </summary>
/// <remarks>
/// The extractor delivers the raw bits as a bit pattern in an unsigned <see cref="ulong"/>; <see cref="ValueType"/>
/// decides how <see cref="SignalMessageBits.ToPhysical"/> reads that pattern (unsigned, two's complement, or IEEE 754).
/// Physical value is <c>value × factor + offset</c>, computed in <see cref="double"/>, so integer values beyond ±2^53
/// lose precision in the conversion (the raw bit pattern itself stays exact).
/// The struct is large, so the extraction and conversion helpers take it by <see langword="in"/> reference.
/// Thread safety: immutable value type; safe for concurrent reads (the referenced array and table are never
/// modified after compilation).
/// </remarks>
/// <param name="StartBit">
/// Bit position of the signal start (MSB for big-endian, LSB for little-endian). Bits are numbered inside a byte with
/// 0 as the least significant bit and the byte index is <c>StartBit / 8</c>, as in DBC files.
/// </param>
/// <param name="BitLength">Number of bits to extract (1–64; 32 or 64 for <see cref="SignalValueType.Float"/>).</param>
/// <param name="BigEndian"><see langword="true"/> for Motorola (big-endian) order; otherwise Intel
/// (little-endian).</param>
/// <param name="ValueType">How the bit pattern is read as a number (JSON <c>value_type</c>).</param>
/// <param name="Factor">Linear scaling factor: physical = value × factor + offset.</param>
/// <param name="Offset">Linear scaling offset.</param>
/// <param name="ResolutionDecimals">
/// Decimal places of the step of an integer signal (0–15), derived from factor and offset by the compiler: the
/// CustomText rounds the physical value to them before formatting, which removes binary residue but never a digit
/// the signal can carry. <see cref="NoResolution"/> for float signals and scalings without a short decimal form.
/// </param>
/// <param name="SignificantDigits">
/// Significant digits the CustomText shows (1–17, JSON <c>significant_digits</c>), or <see cref="AutomaticDigits"/>
/// for automatic precision, or <see cref="FixedTwoDecimals"/> for an untyped profile with no precision override.
/// </param>
/// <param name="SignalFieldId">Signal field id under the message container.</param>
/// <param name="RawFieldId">Optional raw child field; <see cref="FieldId.Invalid"/> when disabled.</param>
/// <param name="EnumFieldId">Optional enum child field; <see cref="FieldId.Invalid"/> when disabled.</param>
/// <param name="Name">Registered field name (JSON <c>name</c>; optional <c>.raw</c>/<c>.enum</c> suffixes are appended
/// by the protocol).</param>
/// <param name="UiName">Human-readable signal name for CustomText.</param>
/// <param name="Unit">Physical unit string (may be empty).</param>
/// <param name="Enums">Discrete value-name table for this signal, keyed by bit pattern.</param>
/// <param name="CustomTextByRaw">
/// Precomputed CustomText indexed by raw bit pattern when <paramref name="BitLength"/> is ≤ 12 (4096 slots).
/// <see langword="null"/> for wider signals, which format on materialize.
/// </param>
internal readonly record struct SignalInfo(
    ushort StartBit,
    byte BitLength,
    bool BigEndian,
    SignalValueType ValueType,
    double Factor,
    double Offset,
    byte ResolutionDecimals,
    byte SignificantDigits,
    FieldId SignalFieldId,
    FieldId RawFieldId,
    FieldId EnumFieldId,
    string Name,
    string UiName,
    string Unit,
    SignalEnumTable Enums,
    string[]? CustomTextByRaw)
{
    /// <summary>
    /// Value of <see cref="ResolutionDecimals"/> for a signal without a decimal step: a float signal, or a scaling
    /// whose
    /// decimals do not end within 15 places (factor 1/3). Its physical value is formatted without rounding to a step.
    /// </summary>
    internal const byte NoResolution = byte.MaxValue;

    /// <summary>
    /// Automatic display precision for an explicitly typed signal (15 significant digits for a double,
    /// single precision for unscaled float32).
    /// </summary>
    internal const byte AutomaticDigits = 0;

    /// <summary>Preserves two decimal places for profiles that omit both encoding and display precision.</summary>
    internal const byte FixedTwoDecimals = byte.MaxValue;

    /// <summary>Most significant digits a configuration may ask for: 17 tell every double apart.</summary>
    internal const byte MaxSignificantDigits = 17;
}

/// <summary>
/// Compile-time mux group: selector value plus signals (machine names still on <see cref="SignalInfo"/>).
/// </summary>
/// <param name="MuxValue">Mux selector value.</param>
/// <param name="Signals">Signals active for this mux value.</param>
internal readonly record struct CompiledMuxGroup(ulong MuxValue, SignalInfo[] Signals);
