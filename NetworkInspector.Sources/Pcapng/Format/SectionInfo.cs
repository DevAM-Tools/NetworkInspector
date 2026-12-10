// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Pcapng.Format;

/// <summary>
/// Metadata about a PCAPNG section (started by a Section Header Block).
/// A file may contain multiple sections, each with its own byte order and interfaces.
/// </summary>
/// <remarks>
/// <b>Thread-safety:</b> the SHB fields are set before the section is published (<see cref="PcapNgFormat.AddSection"/>)
/// and never change afterwards. The interface list has a single writer (the scanner, <see cref="AddInterface"/>);
/// <see cref="Interface"/> and <see cref="InterfaceCount"/> are lock-free on any thread. An
/// <see cref="InterfaceInfo"/> is fully configured before it is added and immutable afterwards.
/// </remarks>
internal sealed class SectionInfo
{
    #region Constants

    /// <summary>Number of interfaces a section can address: frame entries store the index as
    /// <see cref="ushort"/>.</summary>
    internal const int MaxInterfaceCount = ushort.MaxValue + 1;

    #endregion

    #region Properties

    /// <summary>Whether this section uses swapped byte order (big-endian file on LE host, or vice versa).</summary>
    internal bool ByteSwapped
    {
        get;
    }

    /// <summary>
    /// Interfaces declared in this section, indexed by their IDB order. Single writer (scanner); reference slots are
    /// published lock-free, so <c>FrameById</c> may read them during a lazy scan. Grow-only: an interface, once added,
    /// is never moved or removed, which is what lets readers hold an <see cref="InterfaceInfo"/> reference for good.
    /// Chunks of 16 interfaces (shift 4): a typical section declares one or a few interfaces, so it allocates one small
    /// chunk, while a section with thousands of interfaces still grows without copying existing slots.
    /// </summary>
    private readonly ChunkedGrowOnlyStore<InterfaceInfo> _Interfaces = new(chunkShift: 4);

    /// <summary>Section length in bytes from the SHB, or -1 if unspecified.</summary>
    internal long SectionLength
    {
        get;
    }

    /// <summary>Hardware description from SHB option.</summary>
    internal string? Hardware
    {
        get; private set;
    }

    /// <summary>Operating system from SHB option.</summary>
    internal string? Os
    {
        get; private set;
    }

    /// <summary>User application from SHB option.</summary>
    internal string? UserApplication
    {
        get; private set;
    }

    /// <summary>File offset where this section starts (the SHB position).</summary>
    internal long StartOffset
    {
        get;
    }

    /// <summary>Number of interfaces in this section.</summary>
    internal int InterfaceCount => _Interfaces.Count;

    #endregion

    #region Constructors

    /// <summary>Creates a new section with the given byte order, section length, and file offset.</summary>
    internal SectionInfo(bool byteSwapped, long sectionLength, long startOffset)
    {
        ByteSwapped = byteSwapped;
        SectionLength = sectionLength;
        StartOffset = startOffset;
    }

    #endregion

    #region Internal API

    /// <summary>
    /// Adds an interface to this section. Returns the zero-based interface index, or -1 when the section
    /// already holds <see cref="MaxInterfaceCount"/> interfaces (the IDB is then ignored).
    /// </summary>
    internal int AddInterface(InterfaceInfo info)
    {
        // Frame index entries store the interface index as ushort; a 65 537th interface would wrap
        // onto interface 0 and misattribute its packets, so it is not added at all.
        if (_Interfaces.Count >= MaxInterfaceCount)
        {
            return -1;
        }

        int index = _Interfaces.Count;
        _Interfaces.Append(info);
        return index;
    }

    /// <summary>Retrieves the interface at the given index, or null if out of range or not published yet. Any
    /// thread.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal InterfaceInfo? Interface(int id) => _Interfaces.Get(id);

    /// <summary>
    /// Parses the options area of a Section Header Block and applies recognized options.
    /// </summary>
    /// <remarks>
    /// Must run before the section is published (see the type remarks): it writes the plain properties without
    /// synchronization. Unknown options are skipped. A repeated option keeps the last value: the section keeps it for
    /// the
    /// life of the source, and the registry properties of its interfaces keep it too
    /// (<see cref="PcapInterfaceProperties.ForPcapng"/>). Each text is bounded by the u16 option length (at most 64
    /// KiB, about
    /// 128 KiB as UTF-16), one value per known option, so a section retains at most a few such strings; decoding the
    /// rest
    /// costs time linear in the option bytes, which <c>pcapng.maxBlockSize</c> bounds.
    /// </remarks>
    internal void ParseShbOptions(ReadOnlySpan<byte> optionData)
    {
        PcapOptionIterator iter = new(optionData, ByteSwapped);
        while (iter.TryGetNext(out RawOption option))
        {
            switch (option.Code)
            {
                case PcapConstants.OptShbHardware:
                    Hardware = Encoding.UTF8.GetString(option.Value);
                    break;
                case PcapConstants.OptShbOs:
                    Os = Encoding.UTF8.GetString(option.Value);
                    break;
                case PcapConstants.OptShbUserAppl:
                    UserApplication = Encoding.UTF8.GetString(option.Value);
                    break;
            }
        }
    }

    /// <summary>
    /// Parses the options area of an Interface Description Block and builds an InterfaceInfo.
    /// </summary>
    /// <remarks>
    /// The returned interface is fully configured here, before the caller adds it to the section
    /// (<see cref="AddInterface"/>); it is immutable from then on. Options with an unexpected value size are ignored
    /// rather than failing the block: option metadata must never make the packets of the interface unreadable. The one
    /// exception with an effect is an unsupported <c>if_tsresol</c>, which marks the interface so its packets are
    /// skipped (see <see cref="InterfaceInfo.HasSupportedTimestampResolution"/>).
    /// </remarks>
    internal InterfaceInfo ParseIdbOptions(ushort rawLinkType, uint snapLength, ReadOnlySpan<byte> optionData)
    {
        InterfaceInfo info = new(rawLinkType, snapLength);
        EndianReader reader = new(ByteSwapped);

        PcapOptionIterator iter = new(optionData, ByteSwapped);
        while (iter.TryGetNext(out RawOption option))
        {
            switch (option.Code)
            {
                case PcapConstants.OptIfName when option.Value.Length > 0:
                    info.SetName(Encoding.UTF8.GetString(option.Value));
                    break;
                case PcapConstants.OptIfDescription when option.Value.Length > 0:
                    info.SetDescription(Encoding.UTF8.GetString(option.Value));
                    break;
                case PcapConstants.OptIfTsResol when option.Value.Length == 1:
                    // An unsupported exponent is recorded on the interface itself (HasSupportedTimestampResolution);
                    // the packet readers skip such packets, so the result needs no handling here.
                    _ = info.TrySetTimestampResolution(option.Value[0]);
                    break;
                case PcapConstants.OptIfFcsLen when option.Value.Length == 1:
                    info.SetFcsLength(option.Value[0]);
                    break;
                case PcapConstants.OptIfTsOffset when option.Value.Length == 8:
                    info.SetTimestampOffset(reader.ReadI64(option.Value));
                    break;
                default:
                    // Speed, filter, OS, hardware, TX / RX speed: one table shared with the PCAPNG exporter.
                    _TryApplyTableOption(info, option, reader);
                    break;
            }
        }

        return info;
    }

    /// <summary>
    /// Decodes an IDB option that <see cref="PcapInterfacePropertyKeys.InterfaceOptions"/> lists and stores it on
    /// <paramref name="info"/>. Options of the wrong size (an 8-byte speed that is not 8 bytes, an empty text) are
    /// ignored like any other malformed option.
    /// </summary>
    private static void _TryApplyTableOption(InterfaceInfo info, RawOption option, EndianReader reader)
    {
        foreach (PcapInterfaceOption entry in PcapInterfacePropertyKeys.InterfaceOptions)
        {
            if (entry.Code != option.Code)
            {
                continue;
            }

            switch (entry.Kind)
            {
                case PcapOptionValueKind.UInt64 when option.Value.Length == 8:
                    info.SetOptionProperty(entry.Key, reader.ReadU64(option.Value));
                    break;
                case PcapOptionValueKind.Utf8 when option.Value.Length > 0:
                    info.SetOptionProperty(entry.Key, Encoding.UTF8.GetString(option.Value));
                    break;
                case PcapOptionValueKind.Filter when option.Value.Length > 1 && option.Value[0] == 0:
                    // Filter kind 0 is UTF-8 filter text; non-zero filter kinds (for example BPF bytecode) are binary.
                    info.SetOptionProperty(entry.Key, Encoding.UTF8.GetString(option.Value[1..]));
                    break;
            }

            return;
        }
    }

    #endregion
}
