// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Protocols.SignalMessage;

/// <summary>
/// One immutable, stateless signal-message protocol instance compiled from JSON.
/// <see cref="IProtocol.Parse"/> appends a lazy protocol container; signals and mux children are
/// built in the container populator from stored payload bytes.
/// </summary>
/// <remarks>
/// <para>
/// <b>Length contract:</b> <see cref="IProtocol.Parse"/> requires
/// <c>data.Length &gt;= RequiredByteLength</c> (see <see cref="SignalMessageBits"/>),
/// stores and extracts only that prefix, and returns <see cref="RequiredByteLength"/> as
/// consumed. Trailing bytes at the end of the capture frame are shown as
/// <c>packet.unparsed_data</c> by <c>PacketProtocol</c> when the frame protocol
/// reports a consumed count shorter than the frame.
/// <see cref="SignalMessageBits.ExtractRawUnchecked"/> performs no per-signal bounds checks —
/// Debug and Release behave identically.
/// </para>
/// <para>
/// <b>Field tree</b> (sibling of the caller protocol, same as Ethernet / UDP):
/// </para>
/// <code>
/// parent (e.g. same parent as pdu_transport)
/// └── {name}: {ui_name}                 [lazy container]
///     ├── {signal}: physical F64
///     │   ├── {signal}.raw              [optional, signal_message.show_raw]
///     │   └── {signal}.enum             [optional, signal_message.show_enum]
///     └── {mux}                         [optional]
///         ├── {mux}.value
///         └── mux-group signals
/// </code>
/// <para>
/// Signals are children of this container, never of <c>pdu_transport.pdu</c>.
/// Mux-group signals hang under the mux field.
/// </para>
/// <para>
/// <b>Pipeline (inside populator):</b> extract the raw bit pattern as <see cref="ulong"/> → read it as
/// <see cref="SignalInfo.ValueType"/> (unsigned, two's complement, IEEE 754) → physical =
/// <c>value × factor + offset</c> → optional enum name → CustomText →
/// append signal under the container with <see cref="FieldValue.NewF64"/>.
/// </para>
/// <para>
/// <b>Best effort:</b> compile and registration skip invalid or colliding signals with a
/// warning so siblings still appear. Parse never invokes a null container populator.
/// </para>
/// <para><b>Thread safety:</b> Immutable after <see cref="RegisterFields"/> completes.
/// Designed for single-threaded parse ownership per <see cref="Stack"/>; concurrent
/// <see cref="IProtocol.Parse"/> on the same instance is safe because there is no mutable parse state.</para>
/// </remarks>
internal sealed class SignalMessageProtocol : IProtocol
{
    #region Constants

    /// <summary>
    /// Mux selectors up to this bit length get a dense <c>muxValue → signals</c> table
    /// (256 slots at 8 bits). Wider selectors keep a linear group scan — typical DBC mux
    /// is 8 bits or less, and a 2^16 pointer table would dwarf the group list.
    /// Constant (not configurable): it is a memory/lookup-speed trade-off of the data structure, not a trust-boundary
    /// limit, because the selector width is already bounded to 1..64 bits by the compiler.
    /// </summary>
    private const byte _DenseMuxMaxBitLength = 8;

    /// <summary>
    /// CustomText is precomputed for every raw value when bit length is at most this
    /// (4096 strings at 12 bits). Wider signals format on the materialize path.
    /// Registration pays up to 4096 strings per signal once so that materializing a frame
    /// costs one array index instead of a number-format pass and a string allocation per signal.
    /// The table (4096 references = 32 KiB) also stays below the large-object-heap threshold. Constant, not
    /// configurable:
    /// it only bounds a registration-time memory/speed trade-off and does not guard against untrusted input.
    /// </summary>
    private const byte _PrecomputedCustomTextMaxBitLength = 12;

    #endregion

    #region Protocol identity

    /// <inheritdoc/>
    public string Name { get; }

    /// <inheritdoc/>
    public string UiName { get; }

    /// <inheritdoc/>
    public string? Description { get; }

    /// <summary>
    /// Minimum payload length in bytes: the exclusive end byte of the farthest signal
    /// (static, mux selector, and every mux-group signal). Because Parse guarantees at least this many
    /// bytes, extraction needs no per-signal bounds check.
    /// </summary>
    internal int RequiredByteLength { get; }

    /// <summary>Dispatch-table bindings (table name and key) that route payloads to this protocol; wired by the
    /// registration type.</summary>
    internal DispatchBinding[] DispatchBindings { get; }

    private readonly bool _ShowRaw;
    private readonly bool _ShowEnum;

    #endregion

    #region Runtime tables

    // The compiled signals arrive without FieldIds because fields can only be registered once the builder
    // and ProtocolId exist. RegisterFields turns the "pending" arrays into the registered runtime arrays
    // below (SignalInfo is an immutable record struct, so the registered copies are made with 'with').
    private SignalInfo[] _PendingStaticSignals;
    private CompiledMuxGroup[] _PendingMuxGroups;
    private SignalInfo? _PendingMuxSignal;

    // Runtime tables are written only by RegisterFields during the single-threaded stack build and are
    // read-only afterwards, so Parse and the populator read them without synchronization.
    private SignalInfo[] _StaticSignals;
    private MuxGroupRuntime[] _MuxGroups;
    /// <summary>
    /// Dense mux lookup when the selector is ≤ <see cref="_DenseMuxMaxBitLength"/> bits.
    /// Index is the raw mux value; a null slot means no group for that value.
    /// </summary>
    private SignalInfo[]?[]? _MuxByValue;
    private SignalInfo _MuxSignal;

    // False when the message has no (usable) mux selector, or when registering the mux fields failed.
    private bool _HasMux;

    // Invalid until registration succeeds for the respective field; Parse checks _ContainerFieldId so that
    // a failed registration yields "not parsed" instead of appending an unregistered field.
    private FieldId _ContainerFieldId = FieldId.Invalid;
    private FieldId _MuxFieldId = FieldId.Invalid;
    private FieldId _MuxValueFieldId = FieldId.Invalid;
    private ProtocolId _ProtocolId = ProtocolId.Invalid;
    private IndexGroupId _IndexGroupId = IndexGroupId.Invalid;

    /// <summary>
    /// Container materializer. The constructor assigns <see cref="_NoOpPopulator"/> so
    /// <see cref="IProtocol.Parse"/> never invokes a null delegate if field registration is incomplete.
    /// </summary>
    private LazyPopulator _ContainerPopulator = _NoOpPopulator;

    #endregion

    #region Construction

    /// <summary>
    /// No-op populator so <see cref="IProtocol.Parse"/> never sees a null delegate when
    /// <see cref="RegisterFields"/> does not finish (best-effort registration).
    /// </summary>
    private static ParseResult _NoOpPopulator(in LazyContext _) => 0;

    /// <summary>
    /// Creates a message protocol from a compiled config. Field IDs are assigned in
    /// <see cref="RegisterFields"/>. Compiled arrays are treated as empty when null.
    /// </summary>
    /// <param name="compiled">Validated message definition produced by the compiler (layout already checked).</param>
    /// <param name="settings">Compile settings; only the show-raw and show-enum switches are used here.</param>
    /// <exception cref="ArgumentException">Thrown when the compiled message name is null, empty, or
    /// whitespace.</exception>
    internal SignalMessageProtocol(CompiledSignalMessage compiled, in SignalMessageCompileSettings settings)
    {
        if (string.IsNullOrWhiteSpace(compiled.Name))
        {
            throw new ArgumentException("Compiled message name is required.", nameof(compiled));
        }

        Name = compiled.Name;
        UiName = compiled.UiName;
        Description = compiled.Description;
        RequiredByteLength = compiled.RequiredByteLength;
        DispatchBindings = compiled.DispatchBindings ?? [];
        _ShowRaw = settings.ShowRaw;
        _ShowEnum = settings.ShowEnum;
        _PendingStaticSignals = compiled.StaticSignals ?? [];
        _PendingMuxGroups = compiled.MuxGroups ?? [];
        _PendingMuxSignal = compiled.MuxSignal;
        _HasMux = compiled.MuxSignal is not null;
        _StaticSignals = [];
        _MuxGroups = [];
        _MuxSignal = default;
    }

    #endregion

    #region Protocol

    /// <inheritdoc/>
    /// <remarks>
    /// <para>
    /// Eager/lazy contract (PROTOCOL_GUIDE §9 / §13b): <see cref="IProtocol.Parse"/> only
    /// records presence and appends the lazy message container
    /// (<see cref="MutField.AppendLazyWithCustomText(FieldId, FieldValue, LazyString, LazyPopulator)"/> with
    /// <see cref="FieldValue.NewBytes"/>).
    /// All signal and mux fields are appended inside <see cref="_PopulateContainerFields"/>.
    /// Optional <c>.raw</c>/<c>.enum</c> children are appended with their parent signal
    /// in that same materialization pass.
    /// </para>
    /// </remarks>
    public ParseResult Parse(in MutField parentField, ReadOnlyMemory<byte> data, in ParseContext context)
    {
        // Best-effort registration: never append with an unregistered container field.
        if (!_ContainerFieldId.IsValid)
        {
            return 0;
        }

        if (data.Length < RequiredByteLength)
        {
            return ParseError.InsufficientDataWithInfo(Name, (ulong)RequiredByteLength, (ulong)data.Length);
        }

        context.RecordProtocolPresence(_ProtocolId);
        context.RecordGroupPresence(_IndexGroupId);

        // Store only the bytes extractors need. Slicing a ReadOnlyMemory does not copy: the container
        // references the frame buffer, and the signals are decoded later (only if the field tree is
        // actually materialized) instead of for every parsed frame.
        ReadOnlyMemory<byte> stored = data[..RequiredByteLength];
        parentField.AppendLazyWithCustomText(
            _ContainerFieldId,
            FieldValue.NewBytes(stored),
            UiName,
            _ContainerPopulator);

        return RequiredByteLength;
    }

    #endregion

    #region Lazy Populator

    /// <summary>
    /// Materializes signal and mux children from the input payload.
    /// </summary>
    private ParseResult _PopulateContainerFields(in LazyContext context)
    {
        MutField container = context.Container;
        if (!context.Input.Data.TryGetAsBytes(out ReadOnlyMemory<byte> payload))
        {
            return ParseError.InvalidData(Name, "Container value is not of type Bytes");
        }

        // Parse stored exactly RequiredByteLength bytes, which covers every static, mux and mux-group
        // signal, so the extractors skip per-signal bounds checks. Static signals first, then the
        // mux container: that is the child order shown in the field tree.
        ReadOnlySpan<byte> span = payload.Span;
        _AppendStaticSignals(in container, span);
        _AppendMuxSignals(in container, span);
        return 0;
    }

    /// <summary>
    /// Extracts each always-present signal and appends it under the container.
    /// Inlined into the populator: it is the per-signal loop of the lazy materialization path.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void _AppendStaticSignals(in MutField container, ReadOnlySpan<byte> span)
    {
        SignalInfo[] staticSignals = _StaticSignals;
        for (int i = 0; i < staticSignals.Length; i++)
        {
            ref readonly SignalInfo signal = ref staticSignals[i];
            ulong raw = SignalMessageBits.ExtractRawUnchecked(span, in signal);
            _AppendSignal(in container, raw, in signal);
        }
    }

    /// <summary>
    /// Reads the mux selector, appends the mux container with <c>.value</c>, then group signals.
    /// Dense tables (selector ≤ 8 bits) are indexed by raw value; wider selectors scan groups.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void _AppendMuxSignals(in MutField container, ReadOnlySpan<byte> span)
    {
        if (!_HasMux)
        {
            return;
        }

        // The selector is always appended (even when no group matches) so the tree shows which
        // multiplexer value the frame carried. Its field id is _MuxFieldId, not a SignalFieldId:
        // _MuxSignal is stored with invalid signal ids because it is not a regular signal.
        ref readonly SignalInfo mux = ref _MuxSignal;
        ulong muxValue = SignalMessageBits.ExtractRawUnchecked(span, in mux);
        MutField muxField = container.AppendWithCustomText(
            _MuxFieldId,
            FieldValue.NewU64(muxValue),
            mux.UiName, ": ", muxValue);
        muxField.Append(_MuxValueFieldId, FieldValue.NewU64(muxValue));

        // Only the group whose mux_value equals the selector is decoded: signals of other groups are
        // defined to be present only for their own selector value, so decoding them would show noise.
        SignalInfo[]? groupSignals = _LookupMuxGroup(muxValue);
        if (groupSignals is null)
        {
            return;
        }

        for (int s = 0; s < groupSignals.Length; s++)
        {
            ref readonly SignalInfo signal = ref groupSignals[s];
            ulong raw = SignalMessageBits.ExtractRawUnchecked(span, in signal);
            _AppendSignal(in muxField, raw, in signal);
        }
    }

    /// <summary>
    /// Resolves mux-group signals for <paramref name="muxValue"/>; <see langword="null"/> when unmatched.
    /// Dense table: O(1) index with no comparison loop. Linear scan fallback: for selectors wider than
    /// <see cref="_DenseMuxMaxBitLength"/> bits, where a table indexed by value would be too large.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private SignalInfo[]? _LookupMuxGroup(ulong muxValue)
    {
        SignalInfo[]?[]? dense = _MuxByValue;
        if (dense is not null)
        {
            // Defensive: the extracted selector has at most the selector bit length bits, so it is
            // always below dense.Length; the check keeps an out-of-range index impossible by construction.
            if (muxValue >= (ulong)dense.Length)
            {
                return null;
            }

            return dense[(int)muxValue];
        }

        MuxGroupRuntime[] groups = _MuxGroups;
        for (int g = 0; g < groups.Length; g++)
        {
            ref readonly MuxGroupRuntime group = ref groups[g];
            if (group.MuxValue == muxValue)
            {
                return group.Signals;
            }
        }

        return null;
    }

    /// <summary>
    /// Appends a signal field (physical F64 + CustomText) and optional <c>.raw</c>/<c>.enum</c> children.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void _AppendSignal(in MutField parent, ulong raw, in SignalInfo signal)
    {
        // Physical value and enum name are resolved up front because both the CustomText and the optional
        // .enum child need the name; the enum lookup is skipped entirely for signals without value_names.
        double phys = SignalMessageBits.ToPhysical(raw, in signal);
        string? enumName = null;
        if (signal.Enums.Kind != SignalEnumKind.None)
        {
            if (signal.Enums.TryGetName(raw, out string? resolved))
            {
                enumName = resolved;
            }
        }

        // CustomText is built only when a field tree stores it or a value cache records it (WantsCustomText);
        // otherwise only the typed F64 value is appended and no text work happens at all.
        MutField signalField;
        if (parent.WantsCustomText(signal.SignalFieldId))
        {
            LazyString text;
            string[]? cached = signal.CustomTextByRaw;
            if (cached is not null)
            {
                // Precomputed table (bit length <= 12): raw < 2^BitLength is guaranteed by the extractor
                // masking, so the index is in range. Reuses one shared string per raw value, no formatting.
                text = new LazyString(cached[(int)raw]);
            }
            else
            {
                // Wide signal: a table over every raw value would be too large, so the text is composed
                // per signal through LazyString.FormatLazy instead.
                text = _BuildCustomText(in signal, raw, phys, enumName);
            }

            signalField = parent.AppendWithCustomText(
                signal.SignalFieldId,
                FieldValue.NewF64(phys),
                text);
        }
        else
        {
            signalField = parent.Append(signal.SignalFieldId, FieldValue.NewF64(phys));
        }

        // Optional children: their ids are Invalid unless the show_raw / show_enum setting was on and
        // registration succeeded, so a disabled child costs only this check. A signed raw value is shown with its
        // sign (I64, matching its registered type); unsigned and float raw values are the bit pattern (U64).
        if (signal.RawFieldId.IsValid)
        {
            if (signal.ValueType == SignalValueType.Signed)
            {
                signalField.Append(signal.RawFieldId, FieldValue.NewI64(SignalMessageBits.ToSigned(raw, signal
                    .BitLength)));
            }
            else
            {
                signalField.Append(signal.RawFieldId, FieldValue.NewU64(raw));
            }
        }

        if (signal.EnumFieldId.IsValid && enumName is not null)
        {
            signalField.Append(signal.EnumFieldId, FieldValue.NewString(enumName));
        }
    }

    #endregion

    #region Custom Text

    /// <summary>
    /// General format strings for 0–17 significant digits, indexed by <see cref="SignalInfo.SignificantDigits"/>; index
    /// 0
    /// (<see cref="SignalInfo.AutomaticDigits"/>) is <c>G15</c>, the precision a double carries.
    /// Perf: a static table instead of composing <c>"G" + n</c> per formatted value.
    /// </summary>
    private static readonly string[] _SignificantDigitFormats =
    [
        "G15", "G1", "G2", "G3", "G4", "G5", "G6", "G7", "G8", "G9", "G10", "G11", "G12", "G13", "G14", "G15", "G16", "G17",
    ];

    /// <summary>
    /// Everything the CustomText of one signal value needs, captured by value so the text can be built later.
    /// </summary>
    /// <param name="UiName">Signal UI name.</param>
    /// <param name="Unit">Physical unit; empty for none.</param>
    /// <param name="EnumName">Value name of the raw pattern; <see langword="null"/> for none.</param>
    /// <param name="Physical">Physical value from <see cref="SignalMessageBits.ToPhysical"/>.</param>
    /// <param name="Raw">Raw bit pattern.</param>
    /// <param name="ValueType">Value type of the signal (decides the raw text).</param>
    /// <param name="BitLength">Signal bit length (sign extension and float width).</param>
    /// <param name="UnscaledSingle">The physical value is an unscaled IEEE binary32 value.</param>
    /// <param name="ResolutionDecimals">Decimals of the signal step, or <see cref="SignalInfo.NoResolution"/>.</param>
    /// <param name="SignificantDigits">Configured digits, or <see cref="SignalInfo.AutomaticDigits"/>.</param>
    private readonly record struct CustomTextParts(
        string UiName,
        string Unit,
        string? EnumName,
        double Physical,
        ulong Raw,
        SignalValueType ValueType,
        byte BitLength,
        bool UnscaledSingle,
        byte ResolutionDecimals,
        byte SignificantDigits);

    /// <summary>
    /// Builds the CustomText <c>{ui_name}: {physical}[ {unit}] ({raw})[ [{enum}]]</c> lazily: one state box now, the
    /// string only when somebody reads the field. The text itself is <see cref="_FormatCustomText"/>.
    /// </summary>
    /// <param name="signal">Signal descriptor.</param>
    /// <param name="raw">Raw bit pattern.</param>
    /// <param name="phys">Physical value of <paramref name="raw"/>.</param>
    /// <param name="enumName">Value name of <paramref name="raw"/>; <see langword="null"/> for none.</param>
    /// <returns>The deferred text.</returns>
    private static LazyString _BuildCustomText(in SignalInfo signal, ulong raw, double phys, string? enumName)
        => LazyString.FormatLazy(_CustomTextPartsOf(in signal, raw, phys, enumName), static p => _FormatCustomText(
            in p));

    /// <summary>Captures the parts of the CustomText of <paramref name="raw"/>.</summary>
    /// <param name="signal">Signal descriptor.</param>
    /// <param name="raw">Raw bit pattern.</param>
    /// <param name="phys">Physical value of <paramref name="raw"/>.</param>
    /// <param name="enumName">Value name of <paramref name="raw"/>; <see langword="null"/> for none.</param>
    /// <returns>The parts by value.</returns>
    private static CustomTextParts _CustomTextPartsOf(in SignalInfo signal, ulong raw, double phys, string? enumName)
        => new(
            signal.UiName,
            signal.Unit,
            enumName,
            phys,
            raw,
            signal.ValueType,
            signal.BitLength,
            signal.ValueType == SignalValueType.Float && signal.BitLength == 32 && signal.Factor == 1 && signal.Offset
                == 0,
            signal.ResolutionDecimals,
            signal.SignificantDigits);

    /// <summary>
    /// Formats <c>{ui_name}: {physical}[ {unit}] ({raw})[ [{enum}]]</c> in the invariant culture, for example
    /// <c>Temperature: -0.1 °C (-1)</c>, <c>Speed: 12.5 km/h (1250)</c>, or <c>Pressure: 0.1 bar (0x3DCCCCCD)</c>.
    /// Absent unit and enum parts leave no separator behind.
    /// </summary>
    /// <param name="parts">The captured parts.</param>
    /// <returns>The text.</returns>
    /// <remarks>
    /// Physical value, in three stages:
    /// <list type="number">
    ///   <item>An integer signal is rounded to its step (<see cref="CustomTextParts.ResolutionDecimals"/>), which
    /// removes binary residue: 3 × 0.1 prints <c>0.3</c>, −0.3 + 0.3 prints <c>0</c>, not
    /// <c>-5.55111512312578E-17</c>
    ///   or <c>-0</c>.</item>
    ///   <item>Configured significant digits format with <c>G{n}</c>.</item>
    ///   <item>
    ///     Otherwise the shortest text within the precision of the source: an unscaled 32-bit float at single precision
    ///   (0.1f reads <c>0.1</c>, not <c>0.10000000149011612</c>), every other value with at most 15 significant
    ///   digits, the digits a double carries reliably; digits 16 and 17 are where residue lives.</item>
    /// </list>
    /// The general format never pads with zeros and switches to exponent form for magnitudes from 10^15 (or 10^n with
    /// n configured digits) and below 10^−4: 2^64 − 1 reads <c>1.84467440737096E+19</c>, while the raw part keeps the
    /// exact integer.
    /// Raw value: signed in decimal with its sign, unsigned in decimal, float as the hexadecimal bit pattern (8 or 16
    /// digits), because the decimal number of a float pattern means nothing to a reader.
    /// Perf: written into one pooled interpolation buffer; the only allocation is the result string.
    /// </remarks>
    private static string _FormatCustomText(in CustomTextParts parts)
    {
        DefaultInterpolatedStringHandler text = new(literalLength: 8, formattedCount: 5, CultureInfo.InvariantCulture);
        text.AppendFormatted(parts.UiName);
        text.AppendLiteral(": ");

        // Physical value, stage 1: an integer signal never shows digits below its step.
        double shown = parts.Physical;
        if (parts.ResolutionDecimals != SignalInfo.NoResolution)
        {
            shown = Math.Round(shown, parts.ResolutionDecimals);
            if (shown == 0.0)
            {
                // Comparing equal to 0.0 is true for −0.0 as well; assigning +0.0 drops the sign the rounding left.
                shown = 0.0;
            }
        }

        // Scaling happens in double precision. Narrowing the result can merge distinct physical values.
        if (parts.SignificantDigits == SignalInfo.FixedTwoDecimals)
        {
            text.AppendFormatted(shown, "F2");
        }
        else if (parts.SignificantDigits == SignalInfo.AutomaticDigits && parts.UnscaledSingle)
        {
            text.AppendFormatted((float)shown);
        }
        else
        {
            text.AppendFormatted(shown, _SignificantDigitFormats[parts.SignificantDigits]);
        }

        if (parts.Unit.Length > 0)
        {
            text.AppendLiteral(" ");
            text.AppendFormatted(parts.Unit);
        }

        // Raw value in the reading of its value type.
        text.AppendLiteral(" (");
        if (parts.ValueType == SignalValueType.Signed)
        {
            text.AppendFormatted(SignalMessageBits.ToSigned(parts.Raw, parts.BitLength));
        }
        else if (parts.ValueType == SignalValueType.Float)
        {
            text.AppendLiteral("0x");
            if (parts.BitLength == 32)
            {
                text.AppendFormatted(parts.Raw, "X8");
            }
            else
            {
                text.AppendFormatted(parts.Raw, "X16");
            }
        }
        else
        {
            text.AppendFormatted(parts.Raw);
        }

        text.AppendLiteral(")");

        if (parts.EnumName is not null)
        {
            text.AppendLiteral(" [");
            text.AppendFormatted(parts.EnumName);
            text.AppendLiteral("]");
        }

        return text.ToStringAndClear();
    }

    /// <summary>
    /// Builds a raw→CustomText table when <see cref="SignalInfo.BitLength"/> is
    /// ≤ <see cref="_PrecomputedCustomTextMaxBitLength"/>. Returns <see langword="null"/> otherwise.
    /// Setup-only; the materialize path indexes the result with no formatting.
    /// </summary>
    private static string[]? _TryBuildCustomTextTable(in SignalInfo signal)
    {
        byte bitLength = signal.BitLength;
        if (bitLength == 0 || bitLength > _PrecomputedCustomTextMaxBitLength)
        {
            return null;
        }

        // bitLength is 1..12 → slotCount is 2..4096 (fits in int, below LOH for the string[] header).
        // The loop below assigns every slot, so skipping the zero-fill of the uninitialized array is safe.
        int slotCount = 1 << bitLength;
        string[] table = GC.AllocateUninitializedArray<string>(slotCount);

        // Formats once per possible raw value, with exactly the same text _AppendSignal would compose at
        // parse time (physical value, unit, raw, enum name), so both paths stay interchangeable.
        for (int raw = 0; raw < slotCount; raw++)
        {
            ulong rawU = (ulong)raw;
            double phys = SignalMessageBits.ToPhysical(rawU, in signal);
            string? enumName = null;
            if (signal.Enums.Kind != SignalEnumKind.None)
            {
                if (signal.Enums.TryGetName(rawU, out string? resolved))
                {
                    enumName = resolved;
                }
            }

            table[raw] = _FormatCustomText(_CustomTextPartsOf(in signal, rawU, phys, enumName));
        }

        return table;
    }

    #endregion

    #region Registration

    /// <summary>
    /// Registers container/signal/mux fields and finalizes <see cref="SignalInfo"/> FieldIds.
    /// Invalid or colliding fields are skipped with a warning; siblings still register.
    /// The container populator is assigned only after the container field succeeds.
    /// </summary>
    /// <param name="builder">Stack builder. Caller guarantees non-null.</param>
    /// <param name="protocolId">Id returned by <see cref="IStackBuilder.RegisterProtocol"/>.</param>
    /// <param name="warnings">Receives per-field skip warnings. Caller guarantees non-null.</param>
    internal void RegisterFields(IStackBuilder builder, ProtocolId protocolId,
        ICollection<SettingsLoadWarning> warnings)
    {
        _ProtocolId = protocolId;
        _IndexGroupId = builder.GetOrCreateIndexGroup(Name);

        // Container first: without it nothing can be appended, so on failure every table is cleared and
        // _ContainerFieldId stays Invalid, which makes Parse return "not parsed" (the no-op populator stays).
        if (!_TryRegisterField(
                builder,
                protocolId,
                Name,
                UiName,
                FieldType.Bytes,
                "Signal message container",
                warnings,
                out _ContainerFieldId))
        {
            _HasMux = false;
            _StaticSignals = [];
            _PendingStaticSignals = [];
            _PendingMuxGroups = [];
            _PendingMuxSignal = null;
            return;
        }

        builder.DeclareProtocolLocalLazyContainer(_ContainerFieldId);

        // Static signals: a failed signal is dropped, the others stay usable (best effort).
        _StaticSignals = _RegisterSignalArray(builder, protocolId, _PendingStaticSignals, warnings);
        _PendingStaticSignals = [];

        // Mux: the selector needs both its container field and the ".value" child; if either fails the
        // whole mux (including its groups) is disabled, because group signals hang under the mux field.
        if (_HasMux && _PendingMuxSignal is SignalInfo muxCompiled)
        {
            string muxName = muxCompiled.Name;
            bool muxOk = _TryRegisterField(
                builder,
                protocolId,
                muxName,
                muxCompiled.UiName,
                FieldType.U64,
                "Multiplexer",
                warnings,
                out _MuxFieldId);
            if (muxOk)
            {
                muxOk = _TryRegisterField(
                    builder,
                    protocolId,
                    Invariant($"{muxName}.value"),
                    "Mux Value",
                    FieldType.U64,
                    "Multiplexer selector value",
                    warnings,
                    out _MuxValueFieldId);
            }

            if (!muxOk)
            {
                _HasMux = false;
            }
            else
            {
                // The selector is decoded with the shared extractor, which only needs the bit layout; the
                // signal field ids are cleared because the selector is appended under _MuxFieldId instead.
                _MuxSignal = muxCompiled with
                {
                    SignalFieldId = FieldId.Invalid,
                    RawFieldId = FieldId.Invalid,
                    EnumFieldId = FieldId.Invalid,
                };

                MuxGroupRuntime[] groups = new MuxGroupRuntime[_PendingMuxGroups.Length];
                for (int g = 0; g < _PendingMuxGroups.Length; g++)
                {
                    SignalInfo[] registered = _RegisterSignalArray(
                        builder,
                        protocolId,
                        _PendingMuxGroups[g].Signals,
                        warnings);
                    groups[g] = new MuxGroupRuntime(_PendingMuxGroups[g].MuxValue, registered);
                }

                _MuxGroups = groups;
                _MuxByValue = _TryBuildDenseMuxIndex(_MuxSignal.BitLength, groups);
            }
        }

        _PendingMuxGroups = [];
        _PendingMuxSignal = null;

        // Bind the method group to a delegate once here (it captures 'this') instead of converting it on
        // every Parse call, which would allocate a delegate per frame. Assigned last so Parse can never
        // see a half-registered instance with a real populator.
        _ContainerPopulator = _PopulateContainerFields;
    }

    /// <summary>
    /// Precomputes a dense mux lookup when the selector domain is small enough.
    /// Returns <see langword="null"/> for wider selectors (linear scan in <see cref="_LookupMuxGroup"/>).
    /// </summary>
    private static SignalInfo[]?[]? _TryBuildDenseMuxIndex(byte muxBitLength, MuxGroupRuntime[] groups)
    {
        if (muxBitLength > _DenseMuxMaxBitLength)
        {
            return null;
        }

        // muxBitLength is 1..8 here, so at most 256 slots (2 KiB of references). Slots without a group stay
        // null, which the lookup returns as "no group for this selector value".
        int slotCount = 1 << muxBitLength;
        SignalInfo[]?[] table = new SignalInfo[]?[slotCount];
        for (int g = 0; g < groups.Length; g++)
        {
            // The compiler already rejects mux_value above the selector's maximum raw value and duplicate
            // values; the bound check only protects the array index.
            ulong muxValue = groups[g].MuxValue;
            if (muxValue < (ulong)slotCount)
            {
                table[(int)muxValue] = groups[g].Signals;
            }
        }

        return table;
    }

    /// <summary>
    /// Registers each compiled signal. A failed parent field skips that signal; a failed
    /// optional <c>.raw</c>/<c>.enum</c> child leaves the parent registered without that child.
    /// </summary>
    private SignalInfo[] _RegisterSignalArray(
        IStackBuilder builder,
        ProtocolId protocolId,
        SignalInfo[] compiled,
        ICollection<SettingsLoadWarning> warnings)
    {
        // Each signal registers independently: the parent field is mandatory (skip the signal on failure),
        // the optional .raw / .enum children are best effort (the signal stays, only the child is missing).
        // The raw-to-text table is built here, once, so the parse path never formats small signals.
        List<SignalInfo> result = new(compiled.Length);
        for (int i = 0; i < compiled.Length; i++)
        {
            ref readonly SignalInfo src = ref compiled[i];
            string fieldName = src.Name;
            if (!_TryRegisterField(
                    builder,
                    protocolId,
                    fieldName,
                    src.UiName,
                    FieldType.F64,
                    "Physical signal value (value × factor + offset)",
                    warnings,
                    out FieldId signalId))
            {
                continue;
            }

            FieldId rawId = FieldId.Invalid;
            FieldId enumId = FieldId.Invalid;
            if (_ShowRaw)
            {
                // Sync: _AppendSignal appends I64 for a signed raw value and U64 (the bit pattern) otherwise.
                bool signed = src.ValueType == SignalValueType.Signed;
                if (!_TryRegisterField(
                        builder,
                        protocolId,
                        Invariant($"{fieldName}.raw"),
                        "Raw Value",
                        signed
                            ? FieldType.I64
                            : FieldType.U64,
                        signed
                            ? "Raw signal value (two's complement)"
                            : "Raw signal bits",
                        warnings,
                        out rawId))
                {
                    rawId = FieldId.Invalid;
                }
            }

            if (_ShowEnum && src.Enums.Kind != SignalEnumKind.None)
            {
                if (!_TryRegisterField(
                        builder,
                        protocolId,
                        Invariant($"{fieldName}.enum"),
                        "Enum Value",
                        FieldType.String,
                        "Named enum value",
                        warnings,
                        out enumId))
                {
                    enumId = FieldId.Invalid;
                }
            }

            result.Add(src with
            {
                SignalFieldId = signalId,
                RawFieldId = rawId,
                EnumFieldId = enumId,
                CustomTextByRaw = _TryBuildCustomTextTable(in src),
            });
        }

        return result.ToArray();
    }

    /// <summary>
    /// Registers one field when the name is valid and unused. Collisions and invalid names
    /// produce a warning and return <see langword="false"/> without throwing.
    /// </summary>
    private bool _TryRegisterField(
        IStackBuilder builder,
        ProtocolId protocolId,
        string name,
        string uiName,
        FieldType fieldType,
        string description,
        ICollection<SettingsLoadWarning> warnings,
        out FieldId id)
    {
        // Names come from a user-supplied JSON file (trust boundary). Re-validating here, right before the
        // builder call, and pre-checking for collisions turns bad or duplicate names into per-field
        // warnings instead of a RegistrationException that would abort the whole message.
        id = FieldId.Invalid;
        if (!NameValidation.IsValidName(name))
        {
            _AddFieldWarning(warnings, name, "invalid name.");
            return false;
        }

        if (!NameValidation.IsValidUiName(uiName))
        {
            _AddFieldWarning(warnings, name, "invalid ui_name.");
            return false;
        }

        if (builder.GetFieldId(name) is not null)
        {
            _AddFieldWarning(warnings, name, "name already registered.");
            return false;
        }

        try
        {
            id = builder.RegisterFieldInGroup(
                protocolId,
                name,
                uiName,
                fieldType,
                Name,
                description);
            return true;
        }
        catch (RegistrationException ex)
        {
            _AddFieldWarning(warnings, name, ex.Message);
            return false;
        }
    }

    /// <summary>Appends a per-field registration warning for this message.</summary>
    private void _AddFieldWarning(ICollection<SettingsLoadWarning> warnings, string fieldName, string detail)
    {
        warnings.Add(new SettingsLoadWarning(
            SettingsLoadWarningKind.ExternalConfigUnavailable,
            "signal_message",
            SignalMessageRegistration.ConfigFileSetting,
            Invariant($"Skipping field '{fieldName}' in message '{Name}': {detail}")));
    }

    #endregion
}
