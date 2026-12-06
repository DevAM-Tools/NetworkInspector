// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Protocols;

/// <summary>
/// Controller Area Network (CAN) protocol parser (ISO 11898 / ISO 11898-1:2024).
/// Parses classic CAN, CAN FD, and CAN XL frames using the SocketCAN format (DLT 227).
/// The frame variant is determined by the XLF flag (0x80) at byte offset 4:
/// classic CAN and CAN FD never set bit 7; CAN XL always sets it.
/// Leaf protocol with few fields — no lazy population, direct <c>Append()</c>.
/// <para>SocketCAN classic/FD header format (8 bytes minimum):</para>
/// <code>
/// Bytes 0-3:  CAN ID (29-bit ID + EFF/RTR/ERR flags in bits 31-29)
/// Byte  4:    Payload length in bytes (SocketCAN len: 0-8 classic, 0-64 CAN FD; not the 4-bit DLC code)
/// Byte  5:    Flags (BRS=0x01, ESI=0x02, FDF=0x04 for CAN FD — Linux SocketCAN spec)
/// Bytes 6-7:  Reserved
/// Bytes 8+:   Data (0-8 classic, 0-64 CAN FD)
/// </code>
/// <para>SocketCAN CAN XL header format (12 bytes):</para>
/// <code>
/// Bytes  0-3:  Priority / VCID (32-bit BE; bits 0-10 = priority, bits 16-23 = VCID)
/// Byte   4:    Flags (XLF=0x80 always set, SEC=0x01, RRS=0x02)
/// Byte   5:    SDU Type
/// Bytes  6-7:  Payload Length (LE u16, 1-2048)
/// Bytes  8-11: Acceptance Field (LE u32)
/// Bytes 12+:   Data (1-2048 bytes)
/// </code>
/// <para>Field tree structure (classic / FD):</para>
/// <code>
/// can: Controller Area Network
/// ├── can.id: 0x123
/// ├── can.name: EngineSpeed                         [only when the configured file names this identifier]
/// ├── can.flags
/// │   ├── can.flags.xtd: false (Standard 11-bit)
/// │   ├── can.flags.rtr: false
/// │   ├── can.flags.err: false
/// │   ├── can.flags.fd: true                    [CAN FD only]
/// │   ├── can.flags.brs: true                   [CAN FD only]
/// │   └── can.flags.esi: false                  [CAN FD only]
/// ├── can.len: 8
/// └── can.data: (8 bytes)
/// </code>
/// <para>Field tree structure (CAN XL):</para>
/// <code>
/// canxl: CAN XL, Priority: 5, VCID: 0x1a, Length: 128
/// ├── canxl.priority: 5
/// ├── canxl.vcid: 0x1A
/// ├── canxl.flags
/// │   ├── canxl.flags.xlf: true (always set)
/// │   ├── canxl.flags.sec: false
/// │   └── canxl.flags.rrs: false
/// ├── canxl.sdu_type: 0x03
/// ├── canxl.len: 128
/// ├── canxl.acceptance_field: 0x12345678
/// └── canxl.data: (128 bytes)                  [conditional, if len > 0]
/// </code>
/// </summary>
/// <remarks>
/// <para><b>Thread safety:</b> The instance is effectively immutable once the stack is built: the field IDs, the
/// dispatch table IDs and the frozen message-name lookup are written only in <c>RegisterFields</c> (single-threaded
/// build phase) and are read-only afterwards, so <see cref="Parse"/> may run concurrently from several threads.
/// <see cref="ConfigLoadWarning"/> is likewise set only during registration.</para>
/// </remarks>
[Protocol("can", "Controller Area Network", Description = "CAN (ISO 11898)")]
[RegisterAtTable(FrameProtocol.LinkTypeTableName, LinkTypeSocketCAN)]
public sealed partial class CanProtocol : IProtocol
{
    #region Constants

    /// <summary>LinkType for SocketCAN (DLT_CAN_SOCKETCAN = 227).</summary>
    public const ulong LinkTypeSocketCAN = 227;

    /// <summary>Minimum SocketCAN classic/FD header size in bytes.</summary>
    private const int _MinHeaderSize = 8;

    /// <summary>Index group for always-present CAN classic/FD fields.</summary>
    private const string _CanIndexGroup = "can";

    /// <summary>
    /// Protocol table name for standard (11-bit, EFF clear) CAN identifier dispatch.
    /// Classic and CAN FD standard frames use this table. Extended frames never do.
    /// </summary>
    public const string IdTableName = "can.id";

    /// <summary>
    /// Protocol table name for extended (29-bit, EFF set) CAN identifier dispatch.
    /// Classic and CAN FD extended frames use this table. Standard frames never do.
    /// CAN XL uses this table with the 32-bit acceptance field as the key.
    /// </summary>
    public const string ExtendedIdTableName = "can.extended_id";

    // Bit masks for the 32-bit CAN ID word of struct can_frame (linux/can.h): the upper 3 bits carry flags, the
    // lower 29 bits the identifier. For standard frames only the lower 11 bits are significant.
    private const uint _EFF_FLAG = 0x80000000; // Extended Frame Format
    private const uint _RTR_FLAG = 0x40000000; // Remote Transmission Request
    private const uint _ERR_FLAG = 0x20000000; // Error frame
    private const uint _CAN_ID_MASK_STD = 0x7FF; // 11-bit standard ID
    private const uint _CAN_ID_MASK_EXT = 0x1FFFFFFF; // 29-bit extended ID

    // CAN FD flag bits (byte 5) — Linux SocketCAN spec layout.
    private const byte _BRS_FLAG = 0x01; // Bit Rate Switch
    private const byte _ESI_FLAG = 0x02; // Error State Indicator
    private const byte _FDF_FLAG = 0x04; // FD Frame

    // CAN XL discriminator (byte 4 bit 7) — shared discriminator used by both parse paths.
    // In the classic/FD layout byte 4 is the payload length (at most 64, so below 0x80) and never sets bit 7;
    // in the CAN XL layout byte 4 is the flags byte, which always sets it.
    private const byte _XLF_FLAG = 0x80; // CAN XL Frame indicator

    // CAN XL header layout
    /// <summary>CAN XL header size in bytes (before data payload).</summary>
    private const int _XlHeaderSize = 12;

    /// <summary>Maximum CAN XL payload length in bytes (ISO 11898-1:2024).</summary>
    private const int _XlMaxPayloadLength = 2048;

    // CAN XL flag bits (byte 4)
    private const byte _XlSEC_FLAG = 0x01; // Simple Extended Content
    private const byte _XlRRS_FLAG = 0x02; // Remote Request Substitution

    // CAN XL priority/VCID field masks (32-bit BE word at bytes 0-3)
    private const uint _XlPRIORITY_MASK = 0x7FF; // bits 0-10: 11-bit priority
    private const int _XlVCID_OFFSET = 16;        // bits 16-23: 8-bit VCID
    private const uint _XlVCID_VAL_MASK = 0xFF;   // mask after shifting

    /// <summary>Index group for always-present CAN XL fields.</summary>
    private const string _CanXlIndexGroup = "canxl";

    /// <summary>Index group for the CAN XL data payload field.</summary>
    private const string _CanXlDataIndexGroup = "canxl.data";

    #endregion

    #region Protocol container

    [BytesField("can", "Controller Area Network", IndexGroup = _CanIndexGroup)]
    private FieldId _ProtocolFieldId;

    #endregion

    #region Dispatch tables

    /// <summary>
    /// Dispatch table for standard 11-bit CAN IDs (classic and CAN FD, EFF clear).
    /// </summary>
    [ProtocolTableU64(IdTableName, "CAN Identifier")]
    private ProtocolTableId _IdTableId;

    /// <summary>
    /// Dispatch table for extended 29-bit CAN IDs (classic and CAN FD, EFF set)
    /// and for CAN XL acceptance-field keys.
    /// </summary>
    [ProtocolTableU64(ExtendedIdTableName, "CAN Extended Identifier")]
    private ProtocolTableId _ExtendedIdTableId;

    #endregion

    #region Fields (always present)

    [U64Field("can.id", "Identifier", IndexGroup = _CanIndexGroup)]
    private FieldId _IdFieldId;

    [NoneField("can.flags", "Flags", IndexGroup = _CanIndexGroup)]
    private FieldId _FlagsFieldId;

    [BoolField("can.flags.xtd", "Extended Frame Format", IndexGroup = _CanIndexGroup)]
    private FieldId _FlagsXtdFieldId;

    [BoolField("can.flags.rtr", "Remote Transmission Request", IndexGroup = _CanIndexGroup)]
    private FieldId _FlagsRtrFieldId;

    [BoolField("can.flags.err", "Error Frame", IndexGroup = _CanIndexGroup)]
    private FieldId _FlagsErrFieldId;

    [U64Field("can.dlc", "Data Length Code", IndexGroup = "can.classic")]
    private FieldId _DlcFieldId;

    [U64Field("can.len", "Length", IndexGroup = _CanIndexGroup)]
    private FieldId _LenFieldId;

    #endregion

    #region CAN FD fields (conditional)

    [BoolField("can.flags.fd", "FD Frame", IndexGroup = "can.fd")]
    private FieldId _FlagsFdFieldId;

    [BoolField("can.flags.brs", "Bit Rate Switch", IndexGroup = "can.fd")]
    private FieldId _FlagsBrsFieldId;

    [BoolField("can.flags.esi", "Error State Indicator", IndexGroup = "can.fd")]
    private FieldId _FlagsEsiFieldId;

    #endregion

    #region Data (conditional — present when DLC > 0)

    [BytesField("can.data", "Data", IndexGroup = "can.data")]
    private FieldId _DataFieldId;

    #endregion

    #region Message name field (conditional — present when config provides a name)

    [StringField("can.name", "Message Name", IndexGroup = "can.name")]
    private FieldId _NameFieldId;

    #endregion

    #region CAN XL protocol container

    [BytesField("canxl", "CAN XL", IndexGroup = _CanXlIndexGroup)]
    private FieldId _CanxlProtocolFieldId;

    #endregion

    #region CAN XL fields (always present when frame is CAN XL)

    [U64Field("canxl.priority", "Priority", IndexGroup = _CanXlIndexGroup)]
    private FieldId _CanxlPriorityFieldId;

    [U64Field("canxl.vcid", "Virtual CAN Network ID", IndexGroup = _CanXlIndexGroup)]
    private FieldId _CanxlVcidFieldId;

    [NoneField("canxl.flags", "Flags", IndexGroup = _CanXlIndexGroup)]
    private FieldId _CanxlFlagsFieldId;

    [BoolField("canxl.flags.xlf", "CAN XL Frame", IndexGroup = _CanXlIndexGroup)]
    private FieldId _CanxlFlagsXlfFieldId;

    [BoolField("canxl.flags.sec", "Simple Extended Content", IndexGroup = _CanXlIndexGroup)]
    private FieldId _CanxlFlagsSecFieldId;

    [BoolField("canxl.flags.rrs", "Remote Request Substitution", IndexGroup = _CanXlIndexGroup)]
    private FieldId _CanxlFlagsRrsFieldId;

    [U64Field("canxl.sdu_type", "SDU Type", IndexGroup = _CanXlIndexGroup)]
    private FieldId _CanxlSduTypeFieldId;

    [U64Field("canxl.len", "Payload Length", IndexGroup = _CanXlIndexGroup)]
    private FieldId _CanxlLenFieldId;

    [U64Field("canxl.acceptance_field", "Acceptance Field", IndexGroup = _CanXlIndexGroup)]
    private FieldId _CanxlAcceptanceFieldId;

    #endregion

    #region CAN XL data (conditional — present when payload length > 0)

    [BytesField("canxl.data", "Data", IndexGroup = _CanXlDataIndexGroup)]
    private FieldId _CanxlDataFieldId;

    #endregion

    #region Settings

    /// <summary>Path to JSON config file for CAN message name resolution.</summary>
    [PathSetting("can.config_file", "Configuration File", "can", SettingPathKind.ExistingFile,
        Filters = ["*.json"], AllowRelative = true,
        Description = "Path to JSON file mapping CAN IDs to message names")]
    private string? _ConfigFile;

    #endregion

    #region Runtime state — populated in _RegisterFieldsCustom

    /// <summary>
    /// Number of repeated identifiers named in the configuration warning (the warning text must stay bounded when the
    /// file repeats many identifiers). A reporting detail of the message, not a protection limit: all repeated entries
    /// are
    /// ignored regardless of this value, and the warning states how many there were.
    /// </summary>
    private const int _MaxReportedRepeatedIds = 8;

    /// <summary>Message name lookup: CAN ID → display name. Built from config file.</summary>
    private FrozenDictionary<uint, string> _MessageNames = FrozenDictionary<uint, string>.Empty;

    /// <summary>
    /// Warning produced during registration if the config file referenced by
    /// <c>can.config_file</c> could not be loaded; <see langword="null"/> when loading
    /// succeeded or no path was configured.
    /// </summary>
    public SettingsLoadWarning? ConfigLoadWarning
    {
        get; private set;
    }

    /// <summary>
    /// Loads CAN configuration and builds the message name lookup dictionary.
    /// Runs at the end of RegisterFields, after settings have been loaded into the
    /// <c>_ConfigFile</c> backing field. Building the lookup here keeps all CAN-specific
    /// configuration state inside the registration phase, so the resulting <c>Stack</c> stays
    /// truly immutable.
    /// </summary>
    partial void _RegisterFieldsCustom(IStackBuilder builder, ProtocolId protocolId)
    {
        // A missing path is not an error (no names, no warning). A load failure is reported through
        // ConfigLoadWarning instead of throwing, so a bad config file never prevents the stack from being built.
        builder.Settings.TryLoadReferencedJsonConfig(
            "can.config_file", CanConfigContext.Default.CanConfig,
            out CanConfig? config, out SettingsLoadWarning? configLoadWarning);
        ConfigLoadWarning = configLoadWarning;

        // Build the immutable name lookup. FrozenDictionary is optimized for the read-mostly, build-once pattern:
        // Parse does one lock-free lookup per frame and the structure is safe to read from many threads.
        // A null or empty "messages" array (including after a failed load) leaves the lookup empty.
        if (config?.Messages is { Length: > 0 })
        {
            Dictionary<uint, string> names = new(config.Messages.Length);
            int nullEntries = 0;
            int repeatedEntries = 0;
            List<uint> repeatedIds = [];
            foreach (CanMessageEntry? msg in config.Messages)
            {
                // A JSON null entry names no message: skip it (reported below) instead of failing the registration.
                if (msg is null)
                {
                    nullEntries++;
                    continue;
                }

                // Key is the configured ID as written; Parse looks up the ID with the EFF/RTR/ERR bits already
                // masked off, so an entry only matches when it is given without flag bits. TryAdd keeps the first
                // entry for a repeated ID. The later entry is reported below instead of being dropped without a sign:
                // the lookup has one id space for standard and extended frames (the "extended" flag of an entry is not
                // part of the key), so a standard and an extended entry with the same number also collide.
                if (!names.TryAdd(msg.Id, msg.Name))
                {
                    repeatedEntries++;
                    if (repeatedIds.Count < _MaxReportedRepeatedIds && !repeatedIds.Contains(msg.Id))
                    {
                        repeatedIds.Add(msg.Id);
                    }
                }
            }
            _MessageNames = names.ToFrozenDictionary();

            if (nullEntries > 0 || repeatedEntries > 0)
            {
                ConfigLoadWarning = _BuildConfigProblemWarning(nullEntries, repeatedEntries, repeatedIds);
            }
        }
        else
        {
            _MessageNames = FrozenDictionary<uint, string>.Empty;
        }
    }

    /// <summary>
    /// Builds the single warning that reports the problems found in the message list of the configuration file:
    /// null entries and entries that repeat an already configured identifier.
    /// </summary>
    /// <param name="nullEntries">Number of JSON null entries that were skipped.</param>
    /// <param name="repeatedEntries">Number of entries ignored because an earlier entry already used their
    /// identifier.</param>
    /// <param name="repeatedIds">The first few repeated identifiers, listed in the text.</param>
    private static SettingsLoadWarning _BuildConfigProblemWarning(int nullEntries, int repeatedEntries,
        List<uint> repeatedIds)
    {
        // Both problems share one warning (the protocol exposes a single ConfigLoadWarning). The identifier list is
        // cut at _MaxReportedRepeatedIds so that a hostile or generated file cannot produce an unbounded message.
        StringBuilder text = new();
        if (nullEntries > 0)
        {
            text.Append(CultureInfo.InvariantCulture, $"The CAN configuration contains {nullEntries} null entries in 'messages'. They are ignored.");
        }

        if (repeatedEntries > 0)
        {
            if (text.Length > 0)
            {
                text.Append(' ');
            }

            text.Append(
                CultureInfo.InvariantCulture,
                $"The CAN configuration repeats a message identifier in {repeatedEntries} entries; the first entry of an identifier is kept");
            text.Append(" and the later ones are ignored (standard and extended entries share one identifier space). Repeated identifiers:");
            foreach (uint id in repeatedIds)
            {
                text.Append(CultureInfo.InvariantCulture, $" 0x{id:X}");
            }

            if (repeatedEntries > repeatedIds.Count)
            {
                text.Append(" ...");
            }
        }

        return new SettingsLoadWarning(
            SettingsLoadWarningKind.DeserializationError,
            "can",
            "can.config_file",
            text.ToString());
    }

    /// <summary>
    /// Parses a CAN frame from SocketCAN format.
    /// No lazy population — all fields are appended directly.
    /// After appending fields, dispatches data-frame payloads on <paramref name="parentField"/>
    /// so sub-protocols are siblings of the CAN container (same as Ethernet / PDU Transport).
    /// Standard frames (EFF clear) use <c>can.id</c>; extended frames (EFF set) use
    /// <c>can.extended_id</c>. The two tables are exclusive — there is no fallback.
    /// Frames with the XLF flag are handed to the CAN XL parser.
    /// </summary>
    /// <param name="parentField">Parent field that receives the CAN container and, for data frames, the dispatched
    /// payload.</param>
    /// <param name="data">Raw SocketCAN frame starting at its first header byte.</param>
    /// <param name="context">Parse context; used to record presence in the packet index and to dispatch the
    /// payload.</param>
    /// <returns>
    /// The frame size in bytes (header plus the possibly clamped payload), a <see cref="ParseError"/> when the data is
    /// shorter than the header or than the payload length byte declares, or the error of the dispatched sub-protocol.
    /// </returns>
    public ParseResult Parse(in MutField parentField, ReadOnlyMemory<byte> data, in ParseContext context)
    {
        if (data.Length < _MinHeaderSize)
        {
            return ParseError.InsufficientDataWithInfo(ProtocolName, _MinHeaderSize, (ulong)data.Length);
        }

        ReadOnlySpan<byte> span = data.Span;

        // CAN XL detection: byte 4 bit 7 (_XLF_FLAG) distinguishes CAN XL from classic/FD.
        // The classic/FD length byte is at most 64 — it never sets bit 7. The CAN XL parser re-validates its own
        // (longer) header, so the 8-byte check above is only the minimum needed to read byte 4.
        if ((span[4] & _XLF_FLAG) != 0)
        {
            return _ParseCanXl(in parentField, data, in context);
        }

        // Parse 32-bit CAN ID with flags. LINKTYPE_CAN_SOCKETCAN (DLT 227) stores the
        // CAN-ID/flags word in network byte order (big-endian); see
        // https://www.tcpdump.org/linktypes/LINKTYPE_CAN_SOCKETCAN.html.
        uint rawId = BinaryPrimitives.ReadUInt32BigEndian(span);
        bool isExtended = (rawId & _EFF_FLAG) != 0;
        bool isRtr = (rawId & _RTR_FLAG) != 0;
        bool isError = (rawId & _ERR_FLAG) != 0;
        uint canId = isExtended ? (rawId & _CAN_ID_MASK_EXT) : (rawId & _CAN_ID_MASK_STD);

        // Length byte (named dlc after the can.len field, but it is a byte count) and the FD flags byte
        byte dlc = span[4];
        byte fdFlags = span[5];
        bool isFd = (fdFlags & _FDF_FLAG) != 0;

        // Extract FD-specific flag bits here so they are available for FormatFd below.
        bool brs = isFd && (fdFlags & _BRS_FLAG) != 0;
        bool esi = isFd && (fdFlags & _ESI_FLAG) != 0;

        // SocketCAN's struct can_frame.len / canfd_frame.len holds the actual
        // payload byte count (0..8 for classic, 0..64 for FD) — there is no
        // DLC encoding on the wire for either variant. Clamp defensively to
        // the protocol-allowed maximum: a malformed length byte (up to 127 here) then cannot make the slice
        // below read past the frame, and can.len still shows the raw value so the anomaly stays visible.
        int dataLen = isFd ? Math.Min(dlc, (byte)64) : Math.Min(dlc, (byte)8);

        // Verify we have enough data (header plus the clamped payload). Bytes after the frame, if any, are not
        // consumed.
        int totalLen = _MinHeaderSize + (isRtr ? 0 : dataLen);
        if (data.Length < totalLen)
        {
            return ParseError.InsufficientDataWithInfo(ProtocolName, (ulong)totalLen, (ulong)data.Length);
        }

        // Index presence is recorded only after validation so truncated frames are not indexed as CAN.
        context.RecordProtocolPresence(_ProtocolId);
        context.RecordGroupPresence(_CanGroupId);

        // Build summary. The packet info and container text are formatted lazily (only when read) from the raw values.
        // Use full 32-bit hex formatting for CAN IDs to support extended 29-bit identifiers
        string canKind = isFd
            ? "Controller Area Network FD, ID: 0x"
            : "Controller Area Network, ID: 0x";

        parentField.SetPacketInfo(isFd
            ? LazyString.FormatLazy(canId, static s => string.Create(CultureInfo.InvariantCulture,
                $"CAN FD 0x{new UpperHex8(s)}"))
            : LazyString.FormatLazy(canId, static s => string.Create(CultureInfo.InvariantCulture,
                $"CAN 0x{new UpperHex8(s)}")));

        MutField canField = parentField.AppendWithCustomText(
            _ProtocolFieldId, FieldValue.NewBytes(data[..totalLen]),
            canKind, new UpperHex8(canId), ", Length: ", dlc);

        // CAN ID: the value is the masked identifier; the display text distinguishes the width. The cast to ushort is
        // lossless for standard frames because canId was masked with the 11-bit mask above.
        if (isExtended)
        {
            canField.AppendWithCustomText(
                _IdFieldId, FieldValue.NewU64(canId), "0x", new UpperHex8(canId), " (Extended)");
        }
        else
        {
            canField.AppendWithCustomText(
                _IdFieldId, FieldValue.NewU64(canId), "0x", new UpperHex3((ushort)canId), " (Standard)");
        }

        // Message name from configuration (empty lookup when no file is configured; the name field is then absent)
        if (_MessageNames.TryGetValue(canId, out string? messageName))
        {
            context.RecordGroupPresence(_CanNameGroupId);
            canField.Append(_NameFieldId, FieldValue.NewString(messageName));
        }

        // Flags container — precomputed display text lists active flag abbreviations (table lookup, no string
        // building).
        string flagsText = isFd
            ? CanFlagsFormatter.FormatFd(isExtended, isRtr, isError, brs, esi)
            : CanFlagsFormatter.FormatClassic(isExtended, isRtr, isError);
        MutField flagsField = canField.AppendWithCustomText(_FlagsFieldId, FieldValue.None, flagsText);
        flagsField.Append(_FlagsXtdFieldId, FieldValue.NewBool(isExtended));
        flagsField.Append(_FlagsRtrFieldId, FieldValue.NewBool(isRtr));
        flagsField.Append(_FlagsErrFieldId, FieldValue.NewBool(isError));

        // CAN FD specific flags (appended under the same flags container; FDF is by definition true here)
        if (isFd)
        {
            context.RecordGroupPresence(_CanFdGroupId);
            flagsField.Append(_FlagsFdFieldId, FieldValue.NewBool(true));
            flagsField.Append(_FlagsBrsFieldId, FieldValue.NewBool(brs));
            flagsField.Append(_FlagsEsiFieldId, FieldValue.NewBool(esi));
        }

        // Length byte as sent (unclamped)
        canField.Append(_LenFieldId, FieldValue.NewU64(dlc));

        if (!isFd)
        {
            byte busDlc = dlc == 8 && span[7] is >= 9 and <= 15 ? span[7] : dlc;
            context.RecordGroupPresence(_CanClassicGroupId);
            canField.Append(_DlcFieldId, FieldValue.NewU64(busDlc));
        }

        // Remote requests convey only the requested length.
        if (!isRtr && dataLen > 0)
        {
            context.RecordGroupPresence(_CanDataGroupId);
            canField.Append(_DataFieldId, FieldValue.NewBytes(data.Slice(_MinHeaderSize, dataLen)));

            // RTR and error frames have no application payload. Skip sub-protocol dispatch so
            // can.id / can.extended_id bindings cannot decode dummy or error bytes.
            if (!isRtr && !isError)
            {
                ReadOnlyMemory<byte> payload = data.Slice(_MinHeaderSize, dataLen);
                // EFF selects exactly one table: standard → can.id, extended → can.extended_id.
                ProtocolTableId tableId = isExtended
                    ? _ExtendedIdTableId
                    : _IdTableId;
                ParseResult dispatchResult = parentField.TryCallNextProtocolU64(
                    tableId, canId, payload, in context);
                if (dispatchResult.TryPropagateError(out ParseResult error))
                {
                    return error;
                }
            }
        }

        return totalLen;
    }

    /// <summary>
    /// Parses a CAN XL frame from SocketCAN format (ISO 11898-1:2024).
    /// Called by <see cref="IProtocol.Parse"/> when the XLF flag (0x80) is set at byte offset 4.
    /// No lazy population — all fields are appended directly.
    /// </summary>
    /// <remarks>
    /// When the payload is non-empty, the frame is dispatched via <c>can.extended_id</c>
    /// using the 32-bit <c>canxl.acceptance_field</c>. Priority is not used as a
    /// <c>can.id</c> key — that table is the classic/FD 11-bit ID space and must not
    /// match CAN XL payloads.
    /// </remarks>
    /// <param name="parentField">Parent field that receives the decoded CAN XL container and children.</param>
    /// <param name="data">Raw frame bytes starting at offset 0 (12-byte header + payload).</param>
    /// <param name="context">Parse context; used to record index presence and passed on to sub-protocol
    /// dispatch.</param>
    /// <returns>
    /// Header size plus the clamped payload length, a <see cref="ParseError"/> when the data is shorter than that,
    /// or the error of the dispatched sub-protocol.
    /// </returns>
    private ParseResult _ParseCanXl(in MutField parentField, ReadOnlyMemory<byte> data, in ParseContext context)
    {
        // Validate minimum header size (the caller only guaranteed the 8-byte classic header)
        if (data.Length < _XlHeaderSize)
        {
            return ParseError.InsufficientDataWithInfo(ProtocolName, _XlHeaderSize, (ulong)data.Length);
        }

        ReadOnlySpan<byte> span = data.Span;

        // Parse the 32-bit priority/VCID field.
        // LINKTYPE_CAN_SOCKETCAN (DLT 227) stores this word in big-endian (network) byte order;
        // the priority/VCID field is big-endian in
        // LINKTYPE_CAN_SOCKETCAN captures, for historical reasons."
        // bits 0-10 = priority, bits 16-23 = VCID.
        uint rawPrio = BinaryPrimitives.ReadUInt32BigEndian(span);
        uint priority = rawPrio & _XlPRIORITY_MASK;
        uint vcid = (rawPrio >> _XlVCID_OFFSET) & _XlVCID_VAL_MASK;

        // Flags (byte 4 — XLF is always set; SEC and RRS are optional)
        byte flags = span[4];
        bool isSec = (flags & _XlSEC_FLAG) != 0;
        bool isRrs = (flags & _XlRRS_FLAG) != 0;

        // SDU type (byte 5)
        byte sduType = span[5];

        // Payload length (little-endian u16, bytes 6-7).
        // The spec (ISO 11898-1:2024) defines valid range 1-2048; a value of 0 is technically
        // a spec violation but accepted here to allow display of the other header fields.
        // canxl.len always reflects the raw wire value; effectivePayloadLength is additionally
        // clamped to _XlMaxPayloadLength (2048) to guard against malformed frames.
        ushort payloadLength = BinaryPrimitives.ReadUInt16LittleEndian(span[6..]);

        // Acceptance field (little-endian u32, bytes 8-11).
        // Application-level 32-bit identifier; used as the dispatch key for can.extended_id.
        uint acceptanceField = BinaryPrimitives.ReadUInt32LittleEndian(span[8..]);

        // Clamp payload length to protocol maximum to guard against malformed frames.
        // effectivePayloadLength drives memory slicing; canxl.len records the raw wire value.
        int effectivePayloadLength = Math.Min((int)payloadLength, _XlMaxPayloadLength);

        // Verify we have enough data for header + payload
        int totalLen = _XlHeaderSize + effectivePayloadLength;
        if (data.Length < totalLen)
        {
            return ParseError.InsufficientDataWithInfo(ProtocolName, (ulong)totalLen, (ulong)data.Length);
        }

        // Record protocol and index group presence (after validation, so truncated frames are not indexed)
        context.RecordProtocolPresence(_ProtocolId);
        context.RecordGroupPresence(_CanxlGroupId);

        // Build summary text: packet info "CAN XL P:N VCID:0xNN", container title
        // "CAN XL, Priority: N, VCID: 0xNN, Length: N" (Length is the raw wire value). Both are formatted lazily.
        parentField.SetPacketInfo(LazyString.FormatLazy(
            (priority, vcidText: Helpers.DisplayTables.FormatHexU8((byte)vcid)),
            static s => string.Create(CultureInfo.InvariantCulture, $"CAN XL P:{s.priority} VCID:{s.vcidText}")));

        // Append protocol container with frame slice bytes
        MutField xlField = parentField.AppendWithCustomText(
            _CanxlProtocolFieldId, FieldValue.NewBytes(data[..totalLen]),
            "CAN XL, Priority: ", priority,
            ", VCID: ", Helpers.DisplayTables.FormatHexU8((byte)vcid),
            ", Length: ", payloadLength);

        // Priority (11-bit, bits 0-10 of the priority/VCID word)
        xlField.Append(_CanxlPriorityFieldId, FieldValue.NewU64(priority));

        // Virtual CAN Network ID (8-bit, bits 16-23 of the priority/VCID word)
        xlField.AppendWithCustomText(_CanxlVcidFieldId, FieldValue.NewU64(vcid),
            Helpers.DisplayTables.FormatHexU8((byte)vcid));

        // Flags container — XLF is structurally always true for CAN XL frames.
        // Precomputed display text lists "XLF" plus any active variable flags.
        MutField flagsField = xlField.AppendWithCustomText(
            _CanxlFlagsFieldId, FieldValue.None, CanFlagsFormatter.FormatXl(isSec, isRrs));
        flagsField.Append(_CanxlFlagsXlfFieldId, FieldValue.NewBool(true));
        flagsField.Append(_CanxlFlagsSecFieldId, FieldValue.NewBool(isSec));
        flagsField.Append(_CanxlFlagsRrsFieldId, FieldValue.NewBool(isRrs));

        // SDU Type (hex display)
        xlField.AppendWithCustomText(_CanxlSduTypeFieldId, FieldValue.NewU64(sduType),
            Helpers.DisplayTables.FormatHexU8(sduType));

        // Payload Length
        xlField.Append(_CanxlLenFieldId, FieldValue.NewU64(payloadLength));

        // Acceptance Field (hex display)
        xlField.AppendWithCustomText(_CanxlAcceptanceFieldId, FieldValue.NewU64(acceptanceField),
            "0x", new UpperHex8(acceptanceField));

        // Data payload (conditional — present when payload length > 0).
        // Dispatch on parentField (sibling of the CAN XL container) via can.extended_id
        // keyed by the 32-bit acceptance field — the application identifier, not the
        // 11-bit arbitration priority.
        if (effectivePayloadLength > 0)
        {
            context.RecordGroupPresence(_CanxlDataGroupId);
            ReadOnlyMemory<byte> payload = data.Slice(_XlHeaderSize, effectivePayloadLength);
            xlField.Append(_CanxlDataFieldId, FieldValue.NewBytes(payload));

            ParseResult dispatchResult = parentField.TryCallNextProtocolU64(
                _ExtendedIdTableId, acceptanceField, payload, in context);
            if (dispatchResult.TryPropagateError(out ParseResult error))
            {
                return error;
            }
        }

        return totalLen;
    }

    #endregion
}
