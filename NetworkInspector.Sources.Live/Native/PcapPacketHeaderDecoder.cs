// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Live.Native;

/// <summary>Binary layout of <c>struct pcap_pkthdr</c> on the active 64-bit operating system.</summary>
internal enum PcapHeaderLayout : byte
{
    /// <summary>Windows LLP64: 32-bit <c>tv_sec</c> (0), 32-bit <c>tv_usec</c> (4), 32-bit <c>caplen</c> (8), 32-bit
    /// <c>len</c> (12).</summary>
    WindowsLlp64,

    /// <summary>Linux LP64: 64-bit <c>tv_sec</c> (0), 64-bit <c>tv_usec</c> (8), 32-bit <c>caplen</c> (16), 32-bit
    /// <c>len</c> (20).</summary>
    LinuxLp64,

    /// <summary>macOS LP64: 64-bit <c>tv_sec</c> (0), 32-bit <c>tv_usec</c> (8), 4-byte pad (12), 32-bit <c>caplen</c>
    /// (16), 32-bit <c>len</c> (20).</summary>
    MacOsDarwinLp64,
}

/// <summary>Decodes native <c>pcap_pkthdr</c> records without heap allocation or padding-byte reads. Stateless;
/// thread-safe.</summary>
/// <remarks>Domain rules: <c>docs/domain/live-capture.md</c> § pcap_pkthdr binary layout.</remarks>
internal static class PcapPacketHeaderDecoder
{
    #region Header decoding

    /// <summary>Minimum byte size of a Windows LLP64 <c>pcap_pkthdr</c>. Format fact.</summary>
    internal const int WindowsHeaderSize = 16;

    /// <summary>Minimum byte size of a Linux or macOS LP64 <c>pcap_pkthdr</c>. Format fact.</summary>
    internal const int Unix64HeaderSize = 24;

    /// <summary>Selects the binary layout of the current operating system.</summary>
    internal static PcapHeaderLayout HostLayout { get; } = OperatingSystem.IsWindows()
        ? PcapHeaderLayout.WindowsLlp64
        : OperatingSystem.IsMacOS()
            ? PcapHeaderLayout.MacOsDarwinLp64
            : PcapHeaderLayout.LinuxLp64;

    /// <summary>Returns the required header byte length for <paramref name="layout"/>.</summary>
    /// <param name="layout">Target OS C ABI layout.</param>
    /// <returns>16 for Windows LLP64; 24 for Linux and macOS LP64.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int HeaderSize(PcapHeaderLayout layout) => layout == PcapHeaderLayout.WindowsLlp64
        ? WindowsHeaderSize
        : Unix64HeaderSize;

    /// <summary>Decodes one native <c>pcap_pkthdr</c> buffer into UTC nanoseconds and byte lengths.</summary>
    /// <param name="headerBytes">Raw bytes pointed to by <c>pcap_next_ex</c>.</param>
    /// <param name="layout">OS C ABI layout of <c>struct pcap_pkthdr</c>.</param>
    /// <param name="nanoPrecision">Whether <c>tv_usec</c> holds nanoseconds (<c>0..999_999_999</c>) instead of
    /// microseconds (<c>0..999_999</c>).</param>
    /// <param name="timestamp">Decoded UTC timestamp when returning <see langword="true"/>.</param>
    /// <param name="capturedLength">Captured byte length (<c>caplen</c>) when returning <see langword="true"/>.</param>
    /// <param name="originalLength">On-wire original length (<c>len</c>) when returning <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the header is valid and fits in <see cref="Timestamp"/>;
    /// <see langword="false"/> otherwise.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool TryDecode(
        ReadOnlySpan<byte> headerBytes,
        PcapHeaderLayout layout,
        bool nanoPrecision,
        out Timestamp timestamp,
        out int capturedLength,
        out int originalLength)
    {
        timestamp = default;
        capturedLength = 0;
        originalLength = 0;

        long seconds;
        long subseconds;
        uint rawCapLen;
        uint rawOrigLen;

        // Read each field at its exact C ABI offset. Perf: MemoryMarshal reads compile to unaligned scalar loads.
        if (layout == PcapHeaderLayout.WindowsLlp64)
        {
            if (headerBytes.Length < WindowsHeaderSize)
            {
                return false;
            }

            seconds = MemoryMarshal.Read<int>(headerBytes);
            subseconds = MemoryMarshal.Read<int>(headerBytes[4..]);
            rawCapLen = MemoryMarshal.Read<uint>(headerBytes[8..]);
            rawOrigLen = MemoryMarshal.Read<uint>(headerBytes[12..]);
        }
        else
        {
            if (headerBytes.Length < Unix64HeaderSize)
            {
                return false;
            }

            seconds = MemoryMarshal.Read<long>(headerBytes);
            // Security: Threat = reading 64-bit tv_usec on macOS Darwin LP64 ingests 4 uninitialized padding bytes at
            // offset 12..15, corrupting every timestamp. Mitigation = read exact int32 at offset 8 for MacOsDarwinLp64.
            // Rejected alternative = Marshal.PtrToStructure<Timeval> (allocates and fails across OS ABIs). Residual
            // risk = none.
            subseconds = layout == PcapHeaderLayout.MacOsDarwinLp64
                ? MemoryMarshal.Read<int>(headerBytes[8..])
                : MemoryMarshal.Read<long>(headerBytes[8..]);
            rawCapLen = MemoryMarshal.Read<uint>(headerBytes[16..]);
            rawOrigLen = MemoryMarshal.Read<uint>(headerBytes[20..]);
        }

        long subsecondLimit = nanoPrecision
            ? 1_000_000_000L
            : 1_000_000L;
        if (seconds < 0
            || subseconds < 0
            || subseconds >= subsecondLimit
            || rawCapLen > int.MaxValue
            || rawOrigLen > int.MaxValue)
        {
            return false;
        }

        long subsecondNanos = nanoPrecision
            ? subseconds
            : subseconds * 1_000L;
        if (seconds > (long.MaxValue - subsecondNanos) / 1_000_000_000L)
        {
            return false;
        }

        timestamp = new Timestamp((seconds * 1_000_000_000L) + subsecondNanos);
        capturedLength = (int)rawCapLen;
        originalLength = (int)rawOrigLen;
        return true;
    }

    #endregion
}
