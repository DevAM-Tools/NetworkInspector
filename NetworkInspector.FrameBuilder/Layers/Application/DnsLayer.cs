// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// DNS application-layer for the <see cref="FrameStack"/> API.
/// Produces a complete DNS wire-format message (RFC 1035) from static factory methods.
/// </summary>
/// <remarks>
/// <para>DNS wire format (RFC 1035 §4):</para>
/// <code>
/// Bytes  0-11: DNS header (12 bytes)
///   Bytes 0-1:  ID
///   Bytes 2-3:  Flags
///   Bytes 4-5:  QDCOUNT
///   Bytes 6-7:  ANCOUNT
///   Bytes 8-9:  NSCOUNT
///   Bytes 10-11:ARCOUNT
/// Bytes 12+:   Questions + Resource Records
/// </code>
/// <para>Use the static factory methods <see cref="BuildQuery"/> and
/// <see cref="BuildResponseSingleRR"/> to create instances, or construct
/// one directly with pre-built bytes.</para>
/// <para>
/// Each static <c>Build…</c> or <c>Encode…</c> helper has a <c>Write…</c> twin that appends the same bytes to an
/// <see cref="IBufferWriter{T}"/> and allocates nothing; the factories and helpers themselves allocate only the one
/// array they return or wrap. Every helper validates all of its input before it reserves or advances writer space.
/// </para>
/// <para><b>Capabilities:</b></para>
/// <list type="bullet">
///   <item><see cref="IPayloadLayer"/> — pure payload carrier, no length auto-patching.</item>
///   <item><see cref="IPseudoHeaderIndependent"/> — not an IP transport; no pseudo-header concerns.</item>
/// </list>
/// <para><b>Thread safety:</b> immutable value type; safe for concurrent use after construction. The static helpers
/// keep no state; a writer passed to them must not be shared across threads without caller synchronization.</para>
/// </remarks>
public readonly struct DnsLayer : IFixPhaseParticipant, IStatelessLayer, IPayloadLayer, IPseudoHeaderIndependent
{
    #region Message

    /// <summary>DNS header size in bytes (RFC 1035 §4.1.1).</summary>
    public const int DnsHeaderSize = 12;

    /// <summary>IN (Internet) class code.</summary>
    public const ushort ClassIn = 1;

    /// <summary>Caller-supplied or factory-owned DNS message bytes.</summary>
    private readonly ReadOnlyMemory<byte> _Message;

    /// <summary>Creates a <see cref="DnsLayer"/> from pre-built DNS wire-format bytes.</summary>
    /// <param name="message">Complete DNS message bytes.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public DnsLayer(ReadOnlyMemory<byte> message)
    {
        _Message = message;
    }

    /// <summary>Writes the 12-byte DNS header to <paramref name="dst"/>.</summary>
    /// <param name="dst">Destination of at least 12 bytes.</param>
    /// <param name="id">Transaction identifier.</param>
    /// <param name="flags">DNS flags.</param>
    /// <param name="qdCount">Question count.</param>
    /// <param name="anCount">Answer count.</param>
    /// <param name="nsCount">Authority count.</param>
    /// <param name="arCount">Additional count.</param>
    private static void _WriteDnsHeader(Span<byte> dst, ushort id, ushort flags, ushort qdCount, ushort anCount,
        ushort nsCount, ushort arCount)
    {
        BinaryPrimitives.WriteUInt16BigEndian(dst[0..2], id);
        BinaryPrimitives.WriteUInt16BigEndian(dst[2..4], flags);
        BinaryPrimitives.WriteUInt16BigEndian(dst[4..6], qdCount);
        BinaryPrimitives.WriteUInt16BigEndian(dst[6..8], anCount);
        BinaryPrimitives.WriteUInt16BigEndian(dst[8..10], nsCount);
        BinaryPrimitives.WriteUInt16BigEndian(dst[10..12], arCount);
    }

    #endregion

    #region Query

    /// <summary>
    /// Builds a DNS standard query (single question, flags 0x0100 = RD set).
    /// </summary>
    /// <param name="id">DNS transaction identifier.</param>
    /// <param name="queryName">Fully-qualified domain name (e.g. "example.com"); see <see cref="EncodeName"/>.</param>
    /// <param name="qtype">Query type (see <see cref="DnsType"/>).</param>
    /// <param name="flags">DNS flags (default 0x0100 = standard query with recursion desired).</param>
    /// <returns>A layer that owns the one array holding the message.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="queryName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="queryName"/> breaks an RFC 1035 name rule.</exception>
    public static DnsLayer BuildQuery(ushort id, string queryName, ushort qtype, ushort flags = 0x0100)
    {
        byte[] payload = new byte[_QueryLength(queryName)];
        _WriteQuery(payload, id, queryName, qtype, flags);
        return new DnsLayer(payload);
    }

    /// <summary>Appends a DNS standard query with one question (the bytes of <see cref="BuildQuery"/>).</summary>
    /// <param name="writer">Destination; advanced by the message length. Unchanged when the call throws.</param>
    /// <param name="id">DNS transaction identifier.</param>
    /// <param name="queryName">Fully-qualified domain name; see <see cref="EncodeName"/>.</param>
    /// <param name="qtype">Query type (see <see cref="DnsType"/>).</param>
    /// <param name="flags">DNS flags (default 0x0100 = standard query with recursion desired).</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> or <paramref name="queryName"/> is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="queryName"/> breaks an RFC 1035 name rule.</exception>
    /// <example>
    /// <code>
    /// ArrayBufferWriter&lt;byte&gt; writer = new();
    /// DnsLayer.WriteQuery(writer, 0x1234, "example.com", DnsLayer.DnsType.A);
    /// </code>
    /// </example>
    public static void WriteQuery(IBufferWriter<byte> writer, ushort id, string queryName, ushort qtype, ushort flags =
        0x0100)
    {
        ArgumentNullException.ThrowIfNull(writer);
        int length = _QueryLength(queryName);
        _WriteQuery(writer.GetSpan(length), id, queryName, qtype, flags);
        writer.Advance(length);
    }

    /// <summary>Validates the query name and returns the query message length.</summary>
    /// <param name="queryName">Domain name of the question.</param>
    /// <returns>Header + QNAME + QTYPE and QCLASS.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="queryName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="queryName"/> breaks an RFC 1035 name rule.</exception>
    private static int _QueryLength(string queryName) => DnsHeaderSize + _NameLength(queryName, nameof(queryName)) + 4;

    /// <summary>Writes a validated query message into <paramref name="dst"/>.</summary>
    /// <param name="dst">At least <see cref="_QueryLength"/> bytes.</param>
    /// <param name="id">Transaction identifier.</param>
    /// <param name="queryName">Validated domain name.</param>
    /// <param name="qtype">Query type.</param>
    /// <param name="flags">DNS flags.</param>
    private static void _WriteQuery(Span<byte> dst, ushort id, string queryName, ushort qtype, ushort flags)
    {
        _WriteDnsHeader(dst, id, flags, qdCount: 1, anCount: 0, nsCount: 0, arCount: 0);
        int off = DnsHeaderSize + _WriteName(dst[DnsHeaderSize..], queryName);
        BinaryPrimitives.WriteUInt16BigEndian(dst.Slice(off, 2), qtype);
        BinaryPrimitives.WriteUInt16BigEndian(dst.Slice(off + 2, 2), ClassIn);
    }

    #endregion

    #region Response

    /// <summary>
    /// Builds a DNS response with one question and one answer RR.
    /// The answer name is encoded as a compression pointer (offset 12) back to the question name.
    /// </summary>
    /// <param name="id">DNS transaction identifier.</param>
    /// <param name="queryName">Fully-qualified domain name; see <see cref="EncodeName"/>.</param>
    /// <param name="rrType">Resource record type (see <see cref="DnsType"/>).</param>
    /// <param name="rdata">Resource data bytes.</param>
    /// <param name="ttlSeconds">Time-to-live in seconds.</param>
    /// <param name="flags">DNS flags (default 0x8180 = standard response, recursion available).</param>
    /// <returns>A layer that owns the one array holding the message.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="queryName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="queryName"/> breaks an RFC 1035 name rule.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="rdata"/> length exceeds 65535 bytes (RDLENGTH is a 16-bit field).
    /// </exception>
    public static DnsLayer BuildResponseSingleRR(
        ushort id,
        string queryName,
        ushort rrType,
        ReadOnlySpan<byte> rdata,
        uint ttlSeconds,
        ushort flags = 0x8180)
    {
        byte[] payload = new byte[_ResponseLength(queryName, rdata)];
        _WriteResponse(payload, id, queryName, rrType, rdata, ttlSeconds, flags);
        return new DnsLayer(payload);
    }

    /// <summary>Appends a DNS response with one question and one answer RR (the bytes of
    /// <see cref="BuildResponseSingleRR"/>).</summary>
    /// <param name="writer">Destination; advanced by the message length. Unchanged when the call throws.</param>
    /// <param name="id">DNS transaction identifier.</param>
    /// <param name="queryName">Fully-qualified domain name; see <see cref="EncodeName"/>.</param>
    /// <param name="rrType">Resource record type (see <see cref="DnsType"/>).</param>
    /// <param name="rdata">Resource data bytes.</param>
    /// <param name="ttlSeconds">Time-to-live in seconds.</param>
    /// <param name="flags">DNS flags (default 0x8180 = standard response, recursion available).</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> or <paramref name="queryName"/> is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="queryName"/> breaks an RFC 1035 name rule.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="rdata"/> exceeds 65535 bytes.</exception>
    public static void WriteResponseSingleRR(
        IBufferWriter<byte> writer,
        ushort id,
        string queryName,
        ushort rrType,
        ReadOnlySpan<byte> rdata,
        uint ttlSeconds,
        ushort flags = 0x8180)
    {
        ArgumentNullException.ThrowIfNull(writer);
        int length = _ResponseLength(queryName, rdata);
        _WriteResponse(writer.GetSpan(length), id, queryName, rrType, rdata, ttlSeconds, flags);
        writer.Advance(length);
    }

    /// <summary>Validates the response fields and returns the message length.</summary>
    /// <param name="queryName">Domain name of the question.</param>
    /// <param name="rdata">Answer data.</param>
    /// <returns>Header + question + answer RR with a 2-byte name pointer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="queryName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="queryName"/> breaks an RFC 1035 name rule.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="rdata"/> exceeds 65535 bytes.</exception>
    private static int _ResponseLength(string queryName, ReadOnlySpan<byte> rdata)
    {
        // RFC 1035 §3.2.1: RDLENGTH is an unsigned 16-bit count of the RDATA octets.
        if (rdata.Length > ushort.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(rdata), rdata.Length,
                "DNS RDATA must not exceed 65535 bytes.");
        }

        // header(12) + QNAME + 4(qtype+qclass) + 2(name ptr) + 2(type) + 2(class) + 4(TTL) + 2(RDLENGTH) + RDATA
        return DnsHeaderSize + _NameLength(queryName, nameof(queryName)) + 4 + 2 + 2 + 2 + 4 + 2 + rdata.Length;
    }

    /// <summary>Writes a validated one-answer response into <paramref name="dst"/>.</summary>
    /// <param name="dst">At least <see cref="_ResponseLength"/> bytes.</param>
    /// <param name="id">Transaction identifier.</param>
    /// <param name="queryName">Validated domain name.</param>
    /// <param name="rrType">Question and answer type.</param>
    /// <param name="rdata">Validated answer data.</param>
    /// <param name="ttlSeconds">Time-to-live in seconds.</param>
    /// <param name="flags">DNS flags.</param>
    private static void _WriteResponse(
        Span<byte> dst, ushort id, string queryName, ushort rrType, ReadOnlySpan<byte> rdata, uint ttlSeconds,
            ushort flags)
    {
        // Header and question.
        _WriteDnsHeader(dst, id, flags, qdCount: 1, anCount: 1, nsCount: 0, arCount: 0);
        int off = DnsHeaderSize + _WriteName(dst[DnsHeaderSize..], queryName);
        BinaryPrimitives.WriteUInt16BigEndian(dst.Slice(off, 2), rrType);
        off += 2;
        BinaryPrimitives.WriteUInt16BigEndian(dst.Slice(off, 2), ClassIn);
        off += 2;

        // Answer RR: its owner name is a compression pointer back to the QNAME at offset 12.
        _WritePointer(dst.Slice(off, 2), DnsHeaderSize);
        off += 2;
        BinaryPrimitives.WriteUInt16BigEndian(dst.Slice(off, 2), rrType);
        off += 2;
        BinaryPrimitives.WriteUInt16BigEndian(dst.Slice(off, 2), ClassIn);
        off += 2;
        BinaryPrimitives.WriteUInt32BigEndian(dst.Slice(off, 4), ttlSeconds);
        off += 4;
        BinaryPrimitives.WriteUInt16BigEndian(dst.Slice(off, 2), (ushort)rdata.Length);
        off += 2;
        rdata.CopyTo(dst[off..]);
    }

    #endregion

    #region Names

    /// <summary>Longest domain name on the wire, length octets and root terminator included (RFC 1035
    /// §2.3.4).</summary>
    /// <remarks>FACT: the RFC 1035 name size limit; a longer name is not a valid DNS name.</remarks>
    private const int _MaxWireNameLength = 255;

    /// <summary>Longest label (RFC 1035 §2.3.4); a longer one would collide with the compression pointer
    /// bits.</summary>
    /// <remarks>FACT: the length octet keeps its top two bits for the compression pointer, so 63 is the largest
    /// label.</remarks>
    private const int _MaxLabelLength = 63;

    /// <summary>
    /// Encodes a domain name as a sequence of length-prefixed labels terminated by 0x00 (RFC 1035 §3.1).
    /// </summary>
    /// <param name="name">
    /// Domain name (e.g. "example.com" or "example.com."). Must contain only ASCII characters. Empty or "." encodes the
    /// root name.
    /// </param>
    /// <returns>The encoded name in one array.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// Thrown if the name contains non-ASCII characters or an empty label ("a..b"), any label exceeds 63 octets, or the
    /// encoded name exceeds 255 octets.
    /// </exception>
    public static byte[] EncodeName(string name)
    {
        byte[] buf = new byte[_NameLength(name, nameof(name))];
        _WriteName(buf, name);
        return buf;
    }

    /// <summary>Appends an encoded domain name (the bytes of <see cref="EncodeName"/>) to
    /// <paramref name="writer"/>.</summary>
    /// <param name="writer">Destination; advanced by the encoded length. Unchanged when the call throws.</param>
    /// <param name="name">Domain name; see <see cref="EncodeName"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> or <paramref name="name"/> is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> breaks an RFC 1035 name rule.</exception>
    public static void WriteName(IBufferWriter<byte> writer, string name)
    {
        ArgumentNullException.ThrowIfNull(writer);
        int length = _NameLength(name, nameof(name));
        _WriteName(writer.GetSpan(length), name);
        writer.Advance(length);
    }

    /// <summary>Returns the part of <paramref name="name"/> that holds labels: a trailing root dot is
    /// dropped.</summary>
    /// <param name="name">Non-null domain name.</param>
    /// <returns>The labels separated by dots; empty for the root name.</returns>
    private static ReadOnlySpan<char> _Labels(string name)
    {
        ReadOnlySpan<char> labels = name;
        return labels.EndsWith('.')
            ? labels[..^1]
            : labels;
    }

    /// <summary>Validates a domain name against RFC 1035 §2.3.4 and returns its encoded length.</summary>
    /// <param name="name">Domain name.</param>
    /// <param name="paramName">Parameter name reported in an exception.</param>
    /// <returns>1 for the root name, else the label text length + 2 (one length octet per label and the
    /// terminator).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A non-ASCII character, an empty label, a label over 63 or a name over 255
    /// octets.</exception>
    private static int _NameLength(string name, string paramName)
    {
        ArgumentNullException.ThrowIfNull(name, paramName);
        ReadOnlySpan<char> labels = _Labels(name);
        if (labels.IsEmpty)
        {
            return 1;
        }

        // Perf: a span split walks the labels without a string per label.
        foreach (Range range in labels.Split('.'))
        {
            ReadOnlySpan<char> label = labels[range];

            // An empty label would write a 0x00 length octet, which ends the name in the middle (RFC 1035 §3.1).
            if (label.IsEmpty)
            {
                throw new ArgumentException("Domain name cannot contain empty labels ('..').", paramName);
            }

            int nonAscii = label.IndexOfAnyExceptInRange((char)0, (char)127);
            if (nonAscii >= 0)
            {
                throw new ArgumentException(
                    Invariant($"DNS name contains non-ASCII character U+{(int)label[nonAscii]:X4} in label '{label.ToString()}'. ")
                    + "Use Punycode (IDNA) encoding before calling EncodeName.", paramName);
            }

            if (label.Length > _MaxLabelLength)
            {
                throw new ArgumentException(Invariant($"DNS label too long: '{label.ToString()}'"), paramName);
            }
        }

        // ASCII: one octet per character. Each dot becomes a length octet, plus the first length and the terminator.
        int wireLength = labels.Length + 2;
        if (wireLength > _MaxWireNameLength)
        {
            throw new ArgumentException(
                Invariant($"DNS name needs {wireLength} octets on the wire; RFC 1035 allows at most 255."), paramName);
        }

        return wireLength;
    }

    /// <summary>Writes a validated domain name into <paramref name="dst"/>.</summary>
    /// <param name="dst">At least <see cref="_NameLength"/> bytes.</param>
    /// <param name="name">Name that <see cref="_NameLength"/> accepted.</param>
    /// <returns>The number of bytes written.</returns>
    private static int _WriteName(Span<byte> dst, string name)
    {
        ReadOnlySpan<char> labels = _Labels(name);
        int pos = 0;
        if (!labels.IsEmpty)
        {
            foreach (Range range in labels.Split('.'))
            {
                ReadOnlySpan<char> label = labels[range];
                dst[pos++] = (byte)label.Length;
                pos += Encoding.ASCII.GetBytes(label, dst[pos..]);
            }
        }

        dst[pos++] = 0x00;
        return pos;
    }

    /// <summary>
    /// Encodes a 2-byte compression pointer (top 2 bits set per RFC 1035 §4.1.4).
    /// </summary>
    /// <param name="offsetInPacket">Byte offset within the DNS message (must not exceed 0x3FFF = 16383).</param>
    /// <returns>The two pointer bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="offsetInPacket"/> exceeds 0x3FFF.
    /// </exception>
    public static byte[] EncodeNamePointer(ushort offsetInPacket)
    {
        _CheckPointer(offsetInPacket);
        byte[] ptr = new byte[2];
        _WritePointer(ptr, offsetInPacket);
        return ptr;
    }

    /// <summary>Appends a 2-byte compression pointer (the bytes of <see cref="EncodeNamePointer"/>).</summary>
    /// <param name="writer">Destination; advanced by 2. Unchanged when the call throws.</param>
    /// <param name="offsetInPacket">Byte offset within the DNS message (at most 0x3FFF).</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="offsetInPacket"/> exceeds 0x3FFF.</exception>
    public static void WriteNamePointer(IBufferWriter<byte> writer, ushort offsetInPacket)
    {
        ArgumentNullException.ThrowIfNull(writer);
        _CheckPointer(offsetInPacket);
        _WritePointer(writer.GetSpan(2), offsetInPacket);
        writer.Advance(2);
    }

    /// <summary>Rejects an offset that the 14 offset bits of a pointer cannot hold.</summary>
    /// <param name="offsetInPacket">Byte offset within the DNS message.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="offsetInPacket"/> exceeds 0x3FFF.</exception>
    private static void _CheckPointer(ushort offsetInPacket)
    {
        if (offsetInPacket > 0x3FFF)
        {
            throw new ArgumentOutOfRangeException(nameof(offsetInPacket), offsetInPacket,
                "DNS compression pointer offset must not exceed 0x3FFF (16383).");
        }
    }

    /// <summary>Writes the two pointer bytes for a validated offset.</summary>
    /// <param name="dst">Destination of at least 2 bytes.</param>
    /// <param name="offsetInPacket">Offset of at most 0x3FFF.</param>
    private static void _WritePointer(Span<byte> dst, ushort offsetInPacket)
    {
        dst[0] = (byte)(0xC0 | ((offsetInPacket >> 8) & 0x3F));
        dst[1] = (byte)(offsetInPacket & 0xFF);
    }

    #endregion

    #region Resource data

    /// <summary>Builds the RDATA for an MX record: 2-byte preference + uncompressed mail-exchange name.</summary>
    /// <param name="preference">Preference; lower values are preferred.</param>
    /// <param name="exchange">Mail exchange host name; see <see cref="EncodeName"/>.</param>
    /// <returns>The RDATA in one array.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="exchange"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="exchange"/> breaks an RFC 1035 name rule.</exception>
    public static byte[] BuildMxRdata(ushort preference, string exchange)
    {
        byte[] rdata = new byte[2 + _NameLength(exchange, nameof(exchange))];
        _WriteMx(rdata, preference, exchange);
        return rdata;
    }

    /// <summary>Appends MX RDATA (the bytes of <see cref="BuildMxRdata"/>) to <paramref name="writer"/>.</summary>
    /// <param name="writer">Destination. Unchanged when the call throws.</param>
    /// <param name="preference">Preference; lower values are preferred.</param>
    /// <param name="exchange">Mail exchange host name; see <see cref="EncodeName"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> or <paramref name="exchange"/> is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="exchange"/> breaks an RFC 1035 name rule.</exception>
    public static void WriteMxRdata(IBufferWriter<byte> writer, ushort preference, string exchange)
    {
        ArgumentNullException.ThrowIfNull(writer);
        int length = 2 + _NameLength(exchange, nameof(exchange));
        _WriteMx(writer.GetSpan(length), preference, exchange);
        writer.Advance(length);
    }

    /// <summary>Writes validated MX RDATA.</summary>
    /// <param name="dst">At least 2 + the encoded name length bytes.</param>
    /// <param name="preference">Preference.</param>
    /// <param name="exchange">Validated name.</param>
    private static void _WriteMx(Span<byte> dst, ushort preference, string exchange)
    {
        BinaryPrimitives.WriteUInt16BigEndian(dst[..2], preference);
        _WriteName(dst[2..], exchange);
    }

    /// <summary>Builds the RDATA for an SRV record: priority(2) + weight(2) + port(2) + target name.</summary>
    /// <param name="priority">Priority; lower values are tried first.</param>
    /// <param name="weight">Relative weight among targets of the same priority.</param>
    /// <param name="port">Service port.</param>
    /// <param name="target">Target host name; see <see cref="EncodeName"/>.</param>
    /// <returns>The RDATA in one array.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="target"/> breaks an RFC 1035 name rule.</exception>
    public static byte[] BuildSrvRdata(ushort priority, ushort weight, ushort port, string target)
    {
        byte[] rdata = new byte[6 + _NameLength(target, nameof(target))];
        _WriteSrv(rdata, priority, weight, port, target);
        return rdata;
    }

    /// <summary>Appends SRV RDATA (the bytes of <see cref="BuildSrvRdata"/>) to <paramref name="writer"/>.</summary>
    /// <param name="writer">Destination. Unchanged when the call throws.</param>
    /// <param name="priority">Priority; lower values are tried first.</param>
    /// <param name="weight">Relative weight among targets of the same priority.</param>
    /// <param name="port">Service port.</param>
    /// <param name="target">Target host name; see <see cref="EncodeName"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> or <paramref name="target"/> is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="target"/> breaks an RFC 1035 name rule.</exception>
    public static void WriteSrvRdata(IBufferWriter<byte> writer, ushort priority, ushort weight, ushort port,
        string target)
    {
        ArgumentNullException.ThrowIfNull(writer);
        int length = 6 + _NameLength(target, nameof(target));
        _WriteSrv(writer.GetSpan(length), priority, weight, port, target);
        writer.Advance(length);
    }

    /// <summary>Writes validated SRV RDATA.</summary>
    /// <param name="dst">At least 6 + the encoded name length bytes.</param>
    /// <param name="priority">Priority.</param>
    /// <param name="weight">Weight.</param>
    /// <param name="port">Port.</param>
    /// <param name="target">Validated name.</param>
    private static void _WriteSrv(Span<byte> dst, ushort priority, ushort weight, ushort port, string target)
    {
        BinaryPrimitives.WriteUInt16BigEndian(dst[..2], priority);
        BinaryPrimitives.WriteUInt16BigEndian(dst.Slice(2, 2), weight);
        BinaryPrimitives.WriteUInt16BigEndian(dst.Slice(4, 2), port);
        _WriteName(dst[6..], target);
    }

    /// <summary>Builds the RDATA for a TXT record: one or more length-prefixed character strings.</summary>
    /// <param name="strings">ASCII character strings (U+0000 to U+007F) of at most 255 characters each.</param>
    /// <returns>The RDATA in one array.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="strings"/> or one of its strings is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A string contains a character above U+007F; the message names it and its
    /// index.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when any string's byte length exceeds 255 (TXT character-string 1-byte length prefix), or the RDATA
    /// exceeds 65535 bytes.
    /// </exception>
    public static byte[] BuildTxtRdata(params string[] strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        byte[] rdata = new byte[_TxtLength(strings)];
        _WriteTxt(rdata, strings);
        return rdata;
    }

    /// <summary>Appends TXT RDATA (the bytes of <see cref="BuildTxtRdata"/>) to <paramref name="writer"/>.</summary>
    /// <param name="writer">Destination. Unchanged when the call throws.</param>
    /// <param name="strings">ASCII character strings (U+0000 to U+007F) of at most 255 characters each.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> or a string is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A string contains a character above U+007F.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A string exceeds 255 bytes, or the RDATA exceeds 65535
    /// bytes.</exception>
    public static void WriteTxtRdata(IBufferWriter<byte> writer, params ReadOnlySpan<string> strings)
    {
        ArgumentNullException.ThrowIfNull(writer);
        int length = _TxtLength(strings);
        _WriteTxt(writer.GetSpan(length), strings);
        writer.Advance(length);
    }

    /// <summary>Validates TXT character strings and returns the RDATA length.</summary>
    /// <param name="strings">Character strings.</param>
    /// <returns>The sum of (1 + byte length) over the strings.</returns>
    /// <exception cref="ArgumentNullException">A string is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A string contains a character above U+007F.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A string exceeds 255 bytes, or the RDATA exceeds 65535
    /// bytes.</exception>
    private static int _TxtLength(ReadOnlySpan<string> strings)
    {
        int total = 0;
        foreach (string s in strings)
        {
            ArgumentNullException.ThrowIfNull(s, nameof(strings));

            // The strings are encoded as ASCII, one octet per character.  ASCII encoding would replace any
            // other character with '?', which silently changes the caller's text, so such a string is refused.
            int nonAscii = s.AsSpan().IndexOfAnyExceptInRange((char)0, (char)127);
            if (nonAscii >= 0)
            {
                throw new ArgumentException(
                    Invariant($"TXT character-string contains non-ASCII character U+{(int)s[nonAscii]:X4} at index {nonAscii}."),
                    nameof(strings));
            }

            // RFC 1035 §3.3: <character-string> is a 1-octet length followed by that many octets.
            int len = Encoding.ASCII.GetByteCount(s);
            if (len > byte.MaxValue)
            {
                throw new ArgumentOutOfRangeException(nameof(strings), len,
                    "TXT character-string must not exceed 255 bytes.");
            }

            total = checked(total + 1 + len);
        }

        // RFC 1035 §3.2.1: RDLENGTH is 16 bits, so the RDATA cannot exceed 65535 octets.
        if (total > ushort.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(strings), total,
                "TXT RDATA must not exceed 65535 bytes.");
        }

        return total;
    }

    /// <summary>Writes validated TXT character strings.</summary>
    /// <param name="dst">At least <see cref="_TxtLength"/> bytes.</param>
    /// <param name="strings">Strings that <see cref="_TxtLength"/> accepted.</param>
    private static void _WriteTxt(Span<byte> dst, ReadOnlySpan<string> strings)
    {
        int off = 0;
        foreach (string s in strings)
        {
            int len = Encoding.ASCII.GetBytes(s, dst[(off + 1)..]);
            dst[off] = (byte)len;
            off += 1 + len;
        }
    }

    #endregion

    #region DNS over TCP

    /// <summary>
    /// Returns the DNS message bytes prefixed with a 2-byte length for DNS-over-TCP (RFC 1035 §4.2.2).
    /// </summary>
    /// <returns>The length prefix and the message in one new array.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the DNS message exceeds 65535 bytes and cannot be sent over TCP.
    /// </exception>
    public byte[] ToTcpPayload()
    {
        if (_Message.Length > 65535)
        {
            throw new InvalidOperationException(
                Invariant($"DNS message length {_Message.Length} exceeds the maximum 65535 bytes for DNS-over-TCP."));
        }
        byte[] result = new byte[2 + _Message.Length];
        BinaryPrimitives.WriteUInt16BigEndian(result, (ushort)_Message.Length);
        _Message.Span.CopyTo(result.AsSpan(2));
        return result;
    }

    #endregion

    #region Record types

    /// <summary>QTYPE / RR TYPE constants (subset of IANA DNS parameter registry).</summary>
    public static class DnsType
    {
        /// <summary>A — IPv4 host address.</summary>
        public const ushort A = 1;

        /// <summary>NS — name server.</summary>
        public const ushort NS = 2;

        /// <summary>CNAME — canonical name alias.</summary>
        public const ushort Cname = 5;

        /// <summary>SOA — start of authority.</summary>
        public const ushort Soa = 6;

        /// <summary>PTR — domain name pointer.</summary>
        public const ushort Ptr = 12;

        /// <summary>MX — mail exchange.</summary>
        public const ushort Mx = 15;

        /// <summary>TXT — text record.</summary>
        public const ushort Txt = 16;

        /// <summary>AAAA — IPv6 host address.</summary>
        public const ushort Aaaa = 28;

        /// <summary>SRV — service locator.</summary>
        public const ushort Srv = 33;

        /// <summary>OPT — EDNS0 pseudo-RR.</summary>
        public const ushort Opt = 41;
    }

    #endregion

    #region Layer contract

    /// <inheritdoc />
    public int HeaderSize
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _Message.Length;
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteHeader(scoped Span<byte> dst)
        => _Message.Span.CopyTo(dst);

    /// <summary>Returns the phases in which <see cref="ApplyPostFix"/> acts
    /// (<see cref="IFixPhaseParticipant"/>).</summary>
    /// <returns>Every phase in which <see cref="ApplyPostFix"/> writes a frame byte or a context member.</returns>
    /// <remarks>Sync: <see cref="ApplyPostFix"/> (a phase it starts acting in joins this set).</remarks>
    FixPhaseMask IFixPhaseParticipant.FixPhases() => FixPhaseMask.None;

    /// <inheritdoc />
    /// <remarks>Sync: <see cref="IFixPhaseParticipant.FixPhases"/> (lists every phase this method acts in).</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ApplyPostFix(FixPhase phase, scoped Span<byte> frame, int myOffset, int myLength,
        scoped ref PostFixContext ctx)
    {
        // No post-fix processing needed.
    }

    #endregion
}
