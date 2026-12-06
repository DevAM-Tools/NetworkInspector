// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Pcapng;

/// <summary>
/// The live limits of a PCAPNG or legacy PCAP reader, the effective ceilings for the comparisons in the
/// read loops, the legacy record rule, and the one home of the problem sentences that <see cref="IncrementalScanner"/>,
/// <see cref="PcapngSource"/>, and <see cref="PcapngStreamSource"/> report, so both readers refuse the same input with
/// the
/// same words.
/// </summary>
/// <remarks>
/// Built once when a source opens or a stream source is created, from its <see cref="PcapngSourceOptions"/>, and kept
/// for the
/// life of the source. Decisions sample the live values and report the limits that actually refused the input.
/// Every hit sentence is built with <c>CoreLimitPolicy.HitMessage</c>, so it names the measured value, the limit in
/// effect,
/// the key, and how to change it.
/// </remarks>
internal sealed class PcapngReadLimits
{
    private readonly PcapngSourceOptions _Options;

    #region Values

    /// <summary>Takes the limit values of <paramref name="options"/> and derives the ceilings of the read
    /// loops.</summary>
    /// <param name="options">The options of the source; already validated by their <c>init</c> accessors.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    internal PcapngReadLimits(PcapngSourceOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _Options = options;
    }

    /// <summary>The value of <see cref="PcapngSource.MaxBlockSizeLimit"/> in effect.</summary>
    internal LimitValue MaxBlockSize => _Options.MaxBlockSize;

    /// <summary>The value of <see cref="PcapngSource.MaxRecordSizeLimit"/> in effect.</summary>
    internal LimitValue MaxRecordSize => _Options.MaxRecordSize;

    /// <summary>The value of <see cref="PcapngSource.MaxRecordSizeWithoutSnapLengthLimit"/> in effect.</summary>
    internal LimitValue MaxRecordSizeWithoutSnapLength => _Options.MaxRecordSizeWithoutSnapLength;

    /// <summary>The value of <see cref="PcapngSource.MaxInterfacesLimit"/> in effect.</summary>
    internal LimitValue MaxInterfaces => _Options.MaxInterfaces;

    /// <summary>The value of <see cref="PcapngSource.MaxReportedSkipsLimit"/> in effect.</summary>
    internal LimitValue MaxReportedSkips => _Options.MaxReportedSkips;

    /// <summary>The largest PCAPNG block length read, at most
    /// <see cref="PcapConstants.MaxBlockSizeCeiling"/>.</summary>
    internal uint BlockCeiling => (uint)Math.Min(MaxBlockSize.Ceiling, PcapConstants.MaxBlockSizeCeiling);

    /// <summary>The largest legacy PCAP <c>incl_len</c> read, at most <see cref="Array.MaxLength"/>.</summary>
    internal long RecordCeiling => Math.Min(MaxRecordSize.Ceiling, Array.MaxLength);

    /// <summary>The largest <c>incl_len</c> of a legacy file that declares no snap length: the smaller record
    /// bound.</summary>
    internal long UndeclaredSnapCeiling => Math.Min(RecordCeiling, MaxRecordSizeWithoutSnapLength.Ceiling);

    /// <summary>The most interface blocks per reader; <see cref="long.MaxValue"/> when off.</summary>
    internal long InterfaceCeiling => MaxInterfaces.Ceiling;

    /// <summary>The most problems reported one by one; <see cref="long.MaxValue"/> when off.</summary>
    internal long ReportCeiling => MaxReportedSkips.Ceiling;

    #endregion

    #region Legacy records

    /// <summary>
    /// Decides whether a legacy PCAP record of <paramref name="inclLen"/> bytes is read. The record limit comes first
    /// (it
    /// protects memory, whatever the file declares); then the file's own snap length, or the bound for files without
    /// one.
    /// </summary>
    /// <param name="inclLen">The captured length of the record header (untrusted).</param>
    /// <param name="declaredSnapLength">The snap length exactly as the global header declares it; 0 means none.</param>
    /// <param name="problem">Why the record is not read; <see langword="null"/> when it is.</param>
    /// <param name="kind">
    /// The report kind of <paramref name="problem"/>: a limit hit is <see cref="FrameReadErrorKind.Other"/>.
    /// </param>
    /// <returns>
    /// <see langword="true"/> when the record is read; then <paramref name="inclLen"/> fits an <see cref="int"/>.
    /// </returns>
    /// <remarks>
    /// File, stream and indexed reads apply the same rule with the limits in effect at that read. A refused record has
    /// a known length, so a sequential reader can step over it.
    /// </remarks>
    internal bool TryAcceptLegacyRecord(uint inclLen, uint declaredSnapLength, [NotNullWhen(false)] out string? problem,
        out FrameReadErrorKind kind)
    {
        // A declared snap length is the file's own bound; without one the configured bound for such files applies.
        LimitValue recordLimit = MaxRecordSize;
        LimitValue noSnapLimit = declaredSnapLength == 0 ? MaxRecordSizeWithoutSnapLength : LimitValue.Off;
        long recordCeiling = Math.Min(recordLimit.Ceiling, Array.MaxLength);
        long ceiling = Math.Min(recordCeiling, noSnapLimit.Ceiling);
        if (inclLen > ceiling)
        {
            problem = _RecordLimitMessage(inclLen, noSnapLimit.Ceiling < recordCeiling, recordLimit, noSnapLimit);
            kind = FrameReadErrorKind.Other;
            return false;
        }

        // A record above the snap length the file itself declares contradicts its header: skipped like a damaged
        // record,
        // without a limit (the file's number, not a setting, refused it).
        if (declaredSnapLength > 0 && inclLen > declaredSnapLength)
        {
            problem = Invariant($"Legacy PCAP record of {inclLen} bytes is larger than the snap length of {declaredSnapLength} ")
                + "bytes that the file declares and was skipped.";
            kind = FrameReadErrorKind.MalformedHeader;
            return false;
        }

        problem = null;
        kind = default;
        return true;
    }

    /// <summary>The sentence of a legacy record above the record bound in effect.</summary>
    /// <param name="inclLen">The declared captured length.</param>
    /// <param name="undeclaredSnapLength">Whether the file declares no snap length.</param>
    /// <returns>The hit sentence of the limit that refused it, or a plain sentence when only the array bound
    /// did.</returns>
    /// <param name="recordLimit">The configured limit sampled for this decision.</param>
    /// <param name="noSnapLimit">The configured limit sampled for this decision.</param>
    private static string _RecordLimitMessage(long inclLen, bool undeclaredSnapLength, LimitValue recordLimit,
        LimitValue noSnapLimit)
    {
        // The bound without a snap length only speaks when it is the tighter one; otherwise the record limit refused
        // it.
        if (undeclaredSnapLength)
        {
            return PcapngSource.MaxRecordSizeWithoutSnapLengthLimit.HitMessage(
                Invariant($"Legacy PCAP record of {_Bytes(inclLen)} in a file without a snap length was skipped"),
                noSnapLimit);
        }

        return recordLimit.IsOff
            ? Invariant($"Legacy PCAP record of {inclLen} bytes is larger than one array holds and was skipped.")
            : PcapngSource.MaxRecordSizeLimit.HitMessage(
                Invariant($"Legacy PCAP record of {_Bytes(inclLen)} was skipped"), recordLimit);
    }

    #endregion

    #region Problem sentences

    /// <summary>The sentence of a PCAPNG block above <see cref="BlockCeiling"/>.</summary>
    /// <param name="blockType">The block type, for its name.</param>
    /// <param name="length">The declared (rounded) block length.</param>
    /// <param name="outcome">What the reader did, as a sentence part (<c>was skipped</c>).</param>
    /// <returns>
    /// The hit sentence, or a plain sentence when the limit is off and only the format bound refused the block.
    /// </returns>
    /// <param name="blockLimit">The configured limit sampled for this decision.</param>
    internal static string BlockLimitMessage(uint blockType, long length, string outcome, LimitValue blockLimit)
    {
        string block = PcapConstants.BlockTypeName(blockType);
        return blockLimit.IsOff
            ? Invariant($"{block} of {length} bytes is larger than the {PcapConstants.MaxBlockSizeCeiling} bytes a PCAPNG block ")
                + Invariant($"can have and {outcome}.")
            : PcapngSource.MaxBlockSizeLimit.HitMessage(Invariant($"{block} of {_Bytes(length)} {outcome}"), blockLimit);
    }

    /// <summary>The sentence of an interface block above <see cref="BlockCeiling"/>, kept as a broken
    /// interface.</summary>
    /// <param name="length">The declared (rounded) block length.</param>
    /// <param name="interfaceIndex">The position the placeholder took in its section; <c>-1</c> when the section is
    /// full.</param>
    /// <returns>The hit sentence.</returns>
    /// <param name="blockLimit">The configured limit sampled for this decision.</param>
    internal static string InterfaceBlockLimitMessage(long length, int interfaceIndex, LimitValue blockLimit) =>
        BlockLimitMessage(
        PcapConstants.BlockTypeIDB, length, interfaceIndex >= 0
            ? Invariant($"was not read; interface {interfaceIndex} keeps its position and its packets are skipped")
            : "was not read", blockLimit);

    /// <summary>The sentence of the interface block that crosses <see cref="InterfaceCeiling"/>; reading stops
    /// there.</summary>
    /// <param name="declared">Interface blocks counted before this one, all sections, broken ones included.</param>
    /// <returns>The hit sentence.</returns>
    /// <param name="interfaceLimit">The configured limit sampled for this decision.</param>
    internal static string InterfaceLimitMessage(long declared, LimitValue interfaceLimit) => PcapngSource
        .MaxInterfacesLimit.HitMessage(
        Invariant($"The file declares interface block number {declared + 1}; reading stopped there"), interfaceLimit);

    /// <summary>The summary sentence that replaces the reports beyond <see cref="ReportCeiling"/>.</summary>
    /// <returns>The hit sentence.</returns>
    internal static string ReportLimitMessage(LimitValue reportLimit) => PcapngSource.MaxReportedSkipsLimit.HitMessage(
        Invariant($"The scan found more than {reportLimit.Ceiling} problems; later problems are counted but not reported one by one"),
        reportLimit);

    /// <summary>The sentence of a section header past the 65,535 sections a reader can address (a format
    /// fact).</summary>
    /// <returns>The sentence.</returns>
    internal static string SectionLimitMessage() =>
        Invariant($"The file starts section number {ushort.MaxValue + 1}, more than the {ushort.MaxValue} sections a reader can ")
        + "address; reading stopped there.";

    /// <summary>The sentence of an interface block past the 65,536 interfaces one section can address (a format
    /// fact).</summary>
    /// <param name="sectionIndex">The section of the block.</param>
    /// <returns>The sentence.</returns>
    internal static string InterfacesPerSectionMessage(int sectionIndex) =>
        Invariant($"Section {sectionIndex} declares more than the {SectionInfo.MaxInterfaceCount} interfaces a section can ")
        + "address; the interface block was ignored and packets that name it are skipped.";

    /// <summary>The one report of an interface whose clock 64-bit timestamps cannot hold.</summary>
    /// <param name="sectionIndex">The section of the interface.</param>
    /// <param name="interfaceIndex">The interface index in its section.</param>
    /// <param name="rawResolution">The raw <c>if_tsresol</c> byte.</param>
    /// <returns>The sentence; the packets of the interface are then counted without a report each.</returns>
    internal static string UnsupportedTimestampResolutionMessage(int sectionIndex, int interfaceIndex,
        byte rawResolution) =>
        Invariant($"Interface {interfaceIndex} of section {sectionIndex} declares if_tsresol 0x{rawResolution:X2}, a resolution ")
        + "that 64-bit timestamps cannot hold; its packets are skipped and only counted.";

    /// <summary>A byte count in the unit form of the byte limits (<c>200 MiB</c>, <c>1234 B</c>).</summary>
    /// <param name="bytes">A non-negative byte count.</param>
    /// <returns>The text.</returns>
    private static string _Bytes(long bytes) => PcapngSource.MaxBlockSizeLimit.Format(LimitValue.Of(Math.Max(0,
        bytes)));

    #endregion
}
