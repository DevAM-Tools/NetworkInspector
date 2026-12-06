// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Blf.Format.Objects;

/// <summary>
/// Parses BLF AppText objects to extract channel name metadata.
///
/// AppText (object type 65) is a metadata-only object written by Vector CANoe and CANalyzer
/// when starting a measurement. One AppText record per channel contains the user-defined
/// channel name, the channel number, and the bus type.
///
/// Payload layout (all fields little-endian):
/// <code>
///   [0..4)   source         — <see cref="BlfConstants.AppTextSourceChannel"/> (1) for channel names
///   [4..8)   reserved       — channel in bits 8–15, bus type in bits 16–23
///   [8..12)  textLength     — byte length of the UTF-8 text that follows the 16-byte header
///   [12..16) reserved2      — unused; must still be present
///   [16..)   text           — UTF-8; this parser uses the second <c>;</c>-separated token
/// </code>
///
/// Vector channel text is <c>Path;ClusterName;...</c>. The interface name is token index 1.
/// A missing or empty second token is not a channel name.
///
/// Only records whose <c>source</c> equals <see cref="BlfConstants.AppTextSourceChannel"/>
/// carry a channel name. Other AppText records (comments, metadata, XML) are ignored.
/// </summary>
/// <remarks>
/// Stateless and thread-safe: every call works on its own arguments. AppText records are metadata that occur a few
/// times
/// per file (one per channel), so unlike the per-frame parsers this one allocates a string and does not use frame
/// slabs.
/// </remarks>
internal static class AppTextParser
{
    internal static bool TryParseChannelName(ReadOnlySpan<byte> payload, out byte channelNumber, out byte busType,
        out string? name) =>
        ParseChannelName(payload, BlfSource.MaxChannelNameLengthLimit.DefaultValue.Ceiling, out channelNumber,
            out busType, out name, out _)
        == AppTextChannelName.Valid;

    #region Constants

    /// <summary>
    /// AppText header size: source + reserved1 + textLength + reserved2 (4 × 4 bytes).
    /// </summary>
    private const int _AppTextHeaderSize = 16;

    #endregion

    #region Public API

    /// <summary>
    /// Reads the channel name entry of an AppText payload. Never throws for malformed input; a malformed or foreign
    /// record is
    /// simply not a channel name. Decodes only the name token, and only when it fits <paramref name="maxNameLength"/>.
    /// </summary>
    /// <param name="payload">
    /// Raw payload bytes starting immediately after the BLF object header
    /// (i.e. the slice returned by <see cref="BlfObjectInfo.Payload"/>).
    /// </param>
    /// <param name="maxNameLength">
    /// The longest name in characters that is used (the ceiling of <see cref="BlfSource.MaxChannelNameLengthLimit"/>).
    /// </param>
    /// <param name="channelNumber">
    /// The channel number encoded in bits 8–15 of the reserved u32 at offset 4; set for every result but
    /// <see cref="AppTextChannelName.NotChannelName"/>.
    /// </param>
    /// <param name="busType">
    /// The bus-type byte encoded in bits 16–23 of the reserved u32 at offset 4; set like
    /// <paramref name="channelNumber"/>.
    /// Compare against <see cref="BlfConstants.BusTypeCan"/>, <see cref="BlfConstants.BusTypeEthernet"/>, etc.
    /// </param>
    /// <param name="name">The channel name (second <c>;</c>-separated token) for
    /// <see cref="AppTextChannelName.Valid"/>; else null.</param>
    /// <param name="nameLength">The length of the name in characters; 0 for
    /// <see cref="AppTextChannelName.NotChannelName"/>.</param>
    /// <returns>
    /// <see cref="AppTextChannelName.NotChannelName"/> when the payload is too short, not a channel-name record, the
    /// text length
    /// is inconsistent, or token index 1 is missing or empty; <see cref="AppTextChannelName.TooLong"/> when the name
    /// has more
    /// characters than <paramref name="maxNameLength"/>; <see cref="AppTextChannelName.Invalid"/> when it is blank or
    /// holds a
    /// control character (the interface registry refuses such names); <see cref="AppTextChannelName.Valid"/> otherwise.
    /// </returns>
    /// <remarks>
    /// Security: threat · the name and its length come from the file, so a name could be as long as its object
    /// (hundreds of
    /// MiB) and could hold control characters that the interface registry refuses with an exception; mitigation · the
    /// token is
    /// located on the bytes (<c>;</c> is one byte in UTF-8 and never part of a multi-byte sequence), its length is
    /// checked
    /// before it is decoded, and a blank or control-character name is reported instead of used; residual risk ·
    /// counting the
    /// characters of a token longer than the limit reads its bytes once (no allocation).
    /// </remarks>
    internal static AppTextChannelName ParseChannelName(
        ReadOnlySpan<byte> payload,
        long maxNameLength,
        out byte channelNumber,
        out byte busType,
        out string? name,
        out long nameLength)
    {
        channelNumber = 0;
        busType = 0;
        name = null;
        nameLength = 0;

        // Header guard: every field read below lies inside the fixed 16-byte header.
        if (payload.Length < _AppTextHeaderSize)
        {
            return AppTextChannelName.NotChannelName;
        }

        // Only source 1 carries a channel name; comments, metadata and XML records share object type 65 and are
        // skipped.
        uint source = BinaryPrimitives.ReadUInt32LittleEndian(payload);
        if (source != BlfConstants.AppTextSourceChannel)
        {
            return AppTextChannelName.NotChannelName;
        }

        // textLength comes from the file and is untrusted. It is compared in uint arithmetic (no sign or overflow
        // surprise)
        // against the bytes that really follow the header, so a crafted value can neither read out of range nor make
        // the
        // string below larger than the payload that was already read. Zero is rejected: an empty text has no name.
        uint textLengthUint = BinaryPrimitives.ReadUInt32LittleEndian(payload[8..]);
        if (textLengthUint == 0
            || textLengthUint > (uint)int.MaxValue
            || textLengthUint > (uint)(payload.Length - _AppTextHeaderSize))
        {
            return AppTextChannelName.NotChannelName;
        }

        // A trailing NUL counted in textLength (C-string style writers) is tolerated: drop one so it does not end up in
        // the
        // name. This product's own exporter writes no terminator, so both forms round-trip.
        ReadOnlySpan<byte> textBytes = payload.Slice(_AppTextHeaderSize, (int)textLengthUint);
        if (textBytes.Length > 0 && textBytes[^1] == 0)
        {
            textBytes = textBytes[..^1];
        }

        // Token 1 of "Path;ClusterName;..." is the interface name, located on the bytes so the rest of the (possibly
        // long)
        // text is never decoded.
        int firstSeparator = textBytes.IndexOf((byte)';');
        if (firstSeparator < 0)
        {
            return AppTextChannelName.NotChannelName;
        }

        ReadOnlySpan<byte> rest = textBytes[(firstSeparator + 1)..];
        int secondSeparator = rest.IndexOf((byte)';');
        ReadOnlySpan<byte> token = secondSeparator < 0
            ? rest
            : rest[..secondSeparator];
        if (token.IsEmpty)
        {
            return AppTextChannelName.NotChannelName;
        }

        // The channel number and bus type are packed into the "reserved" word. Both are single bytes, so the narrowing
        // casts
        // after the mask cannot lose information. From here on the record is a channel name, so they are always
        // returned.
        uint reserved = BinaryPrimitives.ReadUInt32LittleEndian(payload[4..]);
        channelNumber = (byte)((reserved >> BlfConstants.AppTextReservedChannelShift) & BlfConstants
            .AppTextReservedByteMask);
        busType = (byte)((reserved >> BlfConstants.AppTextReservedBusTypeShift) & BlfConstants.AppTextReservedByteMask);

        // UTF-8 never yields more UTF-16 characters than bytes, so a token within the limit in bytes is within it in
        // characters
        // and is decoded at once; only a longer token is counted, without allocating.
        if (token.Length > maxNameLength)
        {
            nameLength = Encoding.UTF8.GetCharCount(token);
            if (nameLength > maxNameLength)
            {
                return AppTextChannelName.TooLong;
            }
        }

        string decoded = Encoding.UTF8.GetString(token);
        nameLength = decoded.Length;
        if (string.IsNullOrWhiteSpace(decoded) || !NameValidation.IsValidUiName(decoded))
        {
            return AppTextChannelName.Invalid;
        }

        name = decoded;
        return AppTextChannelName.Valid;
    }

    #endregion
}

/// <summary>The result of <see cref="AppTextParser.ParseChannelName"/>.</summary>
internal enum AppTextChannelName
{
    /// <summary>The record is no channel-name record (or carries no name token).</summary>
    NotChannelName,

    /// <summary>The name is usable.</summary>
    Valid,

    /// <summary>The name is longer than the channel name limit; the channel keeps its default name.</summary>
    TooLong,

    /// <summary>The name is blank or holds a control character; the channel keeps its default name.</summary>
    Invalid,
}
