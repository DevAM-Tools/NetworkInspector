// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Asc;

/// <summary>
/// A problem the open-time scan of <see cref="AscSource"/> found and the sequential read reports in file order.
/// </summary>
internal enum AscScanProblemKind : byte
{
    /// <summary>Hit of <see cref="AscSource.MaxLineLengthLimit"/>: the line was skipped. Value: its length.</summary>
    LineLimit,

    /// <summary>
    /// With <see cref="AscSource.MaxLineLengthLimit"/> off, a line outgrew the largest buffer
    /// (<see cref="Array.MaxLength"/>).
    /// Value: the bytes counted.
    /// </summary>
    LineBeyondBuffer,

    /// <summary>
    /// With <see cref="AscSource.MaxLineLengthLimit"/> off, a disk line is longer than the largest read window of
    /// <see cref="AscFrameIndex"/>: it could not be read back, so it was skipped. Value: its bytes with the line end.
    /// </summary>
    LineBeyondWindow,

    /// <summary>
    /// With <see cref="AscSource.MaxEthernetRecordSizeLimit"/> off, an Ethernet packet spans more than the largest read
    /// window of
    /// <see cref="AscFrameIndex"/>: its frame fails when it is read. Value: the bytes from the packet line to the cut.
    /// </summary>
    RecordBeyondWindow,

    /// <summary>The file never left its header: no line starts with a digit or a minus sign. Value: unused.</summary>
    NoDataLine,
}

/// <summary>
/// One problem of the open-time scan, kept until the sequential read reaches <paramref name="BeforeFrame"/> (a problem
/// is
/// reported before that frame, so the events keep file order).
/// </summary>
/// <param name="BeforeFrame">The number of frames indexed before the problem: it is reported before that frame
/// id.</param>
/// <param name="Kind">The problem.</param>
/// <param name="Offset">File offset of the line the problem is about; 0 for
/// <see cref="AscScanProblemKind.NoDataLine"/>.</param>
/// <param name="LineLimit">The configured bound used for a line-length decision.</param>
/// <param name="Value">The measured value; see <see cref="AscScanProblemKind"/>.</param>
/// <remarks>
/// No retention limit is needed: a line problem stands for at least one line above the line limit (8 KiB at the least),
/// so a
/// file holds at most its size / 8 KiB of them (20 B each, well below 1 % of the file); the window problems need
/// <c>off</c> and at least 1 GiB of file each.
/// </remarks>
internal readonly record struct AscScanProblem(int BeforeFrame, AscScanProblemKind Kind, long Offset, long Value,
    LimitValue LineLimit = default);

/// <summary>
/// The problem sentences of the ASC readers, the one home of the texts that <see cref="AscSource"/> (memory and disk)
/// and
/// <see cref="AscStreamSource"/> report, so the same line gives the same sentence in every reader. Stateless;
/// thread-safe.
/// </summary>
/// <remarks>
/// A limit hit is built with <see cref="CoreLimitPolicy.HitMessage"/>, so it names the measured value, the limit in
/// effect,
/// its key, and how to change it with <c>ni</c>.
/// </remarks>
/// <seealso cref="AscSource.MaxLineLengthLimit"/>
/// <seealso cref="AscSource.MaxEthernetRecordSizeLimit"/>
internal static class AscReadProblems
{
    #region Scan problems

    /// <summary>The <see cref="FrameReadErrorKind"/> a scan problem is reported with.</summary>
    /// <param name="kind">The problem.</param>
    /// <returns>
    /// <see cref="FrameReadErrorKind.MalformedHeader"/> for a file without data, else
    /// <see cref="FrameReadErrorKind.Other"/>.
    /// </returns>
    internal static FrameReadErrorKind Kind(AscScanProblemKind kind) => kind == AscScanProblemKind.NoDataLine
        ? FrameReadErrorKind.MalformedHeader
        : FrameReadErrorKind.Other;

    /// <summary>Whether a scan problem stands for a skipped item (counted in <c>SkippedFrameCount</c>) or an
    /// error.</summary>
    /// <param name="kind">The problem.</param>
    /// <returns><see langword="false"/> for <see cref="AscScanProblemKind.NoDataLine"/> (nothing was skipped) and for
    /// <see cref="AscScanProblemKind.RecordBeyondWindow"/> (its frame is counted when it fails).</returns>
    internal static bool CountsAsSkip(AscScanProblemKind kind) =>
        kind is not (AscScanProblemKind.NoDataLine or AscScanProblemKind.RecordBeyondWindow);

    /// <summary>The sentence of one scan problem.</summary>
    /// <param name="problem">The problem.</param>
    /// <returns>One sentence; a limit hit ends with the change hint of <c>ni</c>.</returns>
    internal static string Message(in AscScanProblem problem) => problem.Kind switch
    {
        AscScanProblemKind.LineLimit => LineTooLong(problem.Offset, problem.Value, problem.LineLimit),
        AscScanProblemKind.LineBeyondBuffer => LineBeyondBuffer(problem.Offset),
        AscScanProblemKind.LineBeyondWindow => Invariant(
            $"ASC line at offset {problem.Offset} spans {problem.Value} bytes, more than the largest read window ")
            + Invariant($"of the disk index ({AscFrameIndex.MaxWindow} bytes), and was skipped."),
        AscScanProblemKind.RecordBeyondWindow => Invariant(
            $"Ethernet packet at offset {problem.Offset} spans at least {problem.Value} bytes, more than the largest read ")
            + Invariant($"window of the disk index ({AscFrameIndex.MaxWindow} bytes); it cannot be read back from disk."),
        _ => "The ASC file has no data line: every line was read as a header line, so it holds no frame.",
    };

    #endregion

    #region Limit hits

    /// <summary>
    /// The summary sentence that replaces reports beyond <see cref="AscSource.MaxReportedSkipsLimit"/>.
    /// </summary>
    /// <param name="reportLimit">The configured report limit in effect.</param>
    /// <returns>The hit sentence.</returns>
    internal static string ReportLimitMessage(LimitValue reportLimit) => AscSource.MaxReportedSkipsLimit.HitMessage(
        Invariant($"The reader found more than {reportLimit.Ceiling} problems; later problems are counted but not reported one by one"),
        reportLimit);

    /// <summary>The sentence of a line above <see cref="AscSource.MaxLineLengthLimit"/>.</summary>
    /// <param name="offset">File or stream offset of the line.</param>
    /// <param name="length">Length of the line without its line end.</param>
    /// <param name="maxLineLength">The limit in effect.</param>
    /// <returns>The hit sentence.</returns>
    internal static string LineTooLong(long offset, long length, LimitValue maxLineLength) =>
        AscSource.MaxLineLengthLimit.HitMessage(
            Invariant($"ASC line at offset {offset} has {_Bytes(length)} and was skipped"), maxLineLength);

    /// <summary>The sentence of a line that outgrew the largest buffer (only with the line limit off).</summary>
    /// <param name="offset">File or stream offset of the line.</param>
    /// <returns>A plain sentence (no limit was in effect).</returns>
    internal static string LineBeyondBuffer(long offset) => Invariant(
        $"ASC line at offset {offset} has more than {Array.MaxLength} bytes, more than one buffer holds, and was skipped.");

    /// <summary>The sentence of an Ethernet packet above <see cref="AscSource.MaxEthernetRecordSizeLimit"/>.</summary>
    /// <param name="offset">File or stream offset of the packet line.</param>
    /// <param name="size">
    /// The record size at the first line that crossed the limit (packet line plus continuation lines, joined by one
    /// line feed
    /// each, without carriage returns): every reader stops counting there, so every reader names the same number.
    /// </param>
    /// <param name="maxRecordSize">The limit in effect.</param>
    /// <returns>The hit sentence.</returns>
    internal static string RecordTooLarge(long offset, long size, LimitValue maxRecordSize) =>
        AscSource.MaxEthernetRecordSizeLimit.HitMessage(
            Invariant($"Ethernet packet at offset {offset} reaches {_Bytes(size)} of text with its continuation lines ")
                + "and was skipped",
            maxRecordSize);

    /// <summary>The sentence of a packet that outgrew the largest buffer of the stream reader while its limit is
    /// off.</summary>
    /// <param name="offset">Stream offset of the packet line.</param>
    /// <returns>A plain sentence (no limit was in effect).</returns>
    internal static string RecordBeyondBuffer(long offset) => Invariant(
        $"Ethernet packet at offset {offset} has more than {Array.MaxLength} bytes of text, more than one buffer holds, ")
        + "and was skipped.";

    /// <summary>A byte count in the unit form of the ASC limits (<c>70000 B</c>, <c>64 KiB</c>).</summary>
    /// <param name="bytes">A non-negative byte count.</param>
    /// <returns>The text.</returns>
    private static string _Bytes(long bytes) => AscSource.MaxLineLengthLimit.Format(LimitValue.Of(Math.Max(0, bytes)));

    #endregion

    #region Frame problems

    /// <summary>The sentence of a frame line whose clock cannot be used.</summary>
    /// <param name="lineType">The line type.</param>
    /// <param name="offset">File or stream offset of the line.</param>
    /// <param name="frameIndex">The frame id the line has (or would have had).</param>
    /// <returns>One sentence.</returns>
    internal static string UnusableClock(AscLineType lineType, long offset, int frameIndex) => Invariant(
        $"The {lineType} line at offset {offset} has no usable timestamp: it does not parse, or the clock lies outside ")
        + Invariant($"the range of a timestamp (frame {frameIndex}).");

    /// <summary>The sentence of a frame line that names no channel the bus allows.</summary>
    /// <param name="lineType">The line type.</param>
    /// <param name="offset">File or stream offset of the line.</param>
    /// <param name="frameIndex">The frame id the line has (or would have had).</param>
    /// <param name="channel">The number the channel token holds, or <see langword="null"/> when it is no
    /// number.</param>
    /// <returns>One sentence that names the allowed range of the bus.</returns>
    internal static string InvalidChannel(AscLineType lineType, long offset, int frameIndex, long? channel)
    {
        string range = lineType switch
        {
            AscLineType.EthernetPacket => "1..255",
            AscLineType.LinMessage => "Li or L2..L255",
            _ => Invariant($"1..{AscCanParser.MaxChannel}"),
        };
        return channel.HasValue
            ? Invariant($"The {lineType} line at offset {offset} names channel {channel.Value}, outside {range}; ")
                + Invariant($"the frame was skipped (frame {frameIndex}).")
            : Invariant($"The {lineType} line at offset {offset} has no valid channel number ({range}); ")
                + Invariant($"the frame was skipped (frame {frameIndex}).");
    }

    /// <summary>The sentence of a frame line that does not parse for another reason.</summary>
    /// <param name="lineType">The line type.</param>
    /// <param name="offset">File or stream offset of the line.</param>
    /// <param name="frameIndex">The frame id the line has (or would have had).</param>
    /// <returns>One sentence.</returns>
    internal static string ParseFailed(AscLineType lineType, long offset, int frameIndex) =>
        Invariant($"Failed to parse {lineType} at offset {offset} (frame {frameIndex}).");

    #endregion
}
