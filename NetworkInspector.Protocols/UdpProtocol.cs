// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Protocols;

/// <summary>
/// User Datagram Protocol (RFC 768) parser with checksum validation.
/// <para>Field tree structure:</para>
/// <code>
/// udp.stream: 0                                [eager, always present when IP layer exists]
/// udp: User Datagram Protocol, Src Port: 12345, Dst Port: 53
/// ├── udp.srcport: 12345
/// ├── udp.dstport: 53
/// ├── udp.length: 30
/// ├── udp.checksum: 0xabcd
/// ├── udp.checksum.status: [Good] / [Bad]  [optional, when verification enabled]
/// └── udp.payload: (22 bytes)              [optional]
/// </code>
/// </summary>
/// <remarks>
/// <para><b>Thread safety:</b> The first parse of a packet id mutates <see cref="UdpStreamTracker"/>
/// and must therefore stay ordered and single-threaded (the session guarantees this under its parse
/// lock). Every later parse of an already-parsed id is a replay: it only reads the protocol-owned
/// effect store and is safe to run on any number of threads concurrently, including while further
/// packets are being parsed for the first time. The watermark <see cref="_Gate"/>
/// separates both paths without any caller-supplied mode flag.</para>
/// </remarks>
[Protocol("udp", "User Datagram Protocol", Description = "UDP (RFC 768)")]
[RegisterAtTable(IPv4Protocol.IpProtoTableName, IpProtoKey)]
public sealed partial class UdpProtocol : IProtocol
{
    #region Table Key Constants

    /// <summary>IP protocol number for UDP (17).</summary>
    public const ulong IpProtoKey = 17;

    /// <summary>IP protocol number value for pseudo-header computation.</summary>
    private const byte _UdpProtocolNumber = 17;

    #endregion

    #region Table Name Constants

    /// <summary>Dispatch table name for UDP port-based protocol lookup.</summary>
    public const string PortTableName = "udp.port";

    /// <summary>
    /// Heuristic table that is tried after no port parser consumed the payload. UDP finds it by this name when the
    /// stack
    /// starts (the source generator does not support heuristic table attributes), like TCP does with
    /// <c>tcp.heuristic</c>.
    /// </summary>
    public const string HeuristicTableName = "udp.heuristic";

    #endregion

    #region Index Group Constants

    /// <summary>Index group for always-present UDP fields.</summary>
    private const string _UdpIndexGroup = "udp";

    #endregion

    #region Fields

    // BytesField container carries header byte range for UI highlighting
    [BytesField("udp", "UDP", IndexGroup = _UdpIndexGroup)]
    private FieldId _ProtocolFieldId;

    [U64Field("udp.srcport", "Source Port", IndexGroup = _UdpIndexGroup)]
    private FieldId _SrcPortFieldId;

    [U64Field("udp.dstport", "Destination Port", IndexGroup = _UdpIndexGroup)]
    private FieldId _DstPortFieldId;

    [U64Field("udp.length", "Length", IndexGroup = _UdpIndexGroup)]
    private FieldId _LengthFieldId;

    [U64Field("udp.checksum", "Checksum", IndexGroup = _UdpIndexGroup)]
    private FieldId _ChecksumFieldId;

    // Checksum validation status (optional, only when verification is enabled and the datagram carries a checksum)
    [StringField("udp.checksum.status", "Checksum Status", IndexGroup = "udp.checksum.status")]
    private FieldId _ChecksumStatusFieldId;

    // Field alias group ID assigned in _RegisterFieldsCustom for "udp.port" -> { udp.srcport, udp.dstport }.
    // Independent of the protocol table also named "udp.port" (PortTableName) — alias / field /
    // table namespaces do not collide. The alias name is metadata-only and never resolves
    // through GetFieldId, and no udp.port node is appended to the parse tree.
    private FieldAliasGroupId _PortAliasGroupId;

    #endregion

    #region Stream identity (eagerly appended: udp.stream when tracked, otherwise one error field)

    /// <summary>Conversation index identifying the UDP "stream" (unique 4-tuple).</summary>
    [U64Field("udp.stream", "Stream index", IndexGroup = "udp.stream")]
    private FieldId _StreamFieldId;

    // Optional payload field
    [BytesField("udp.payload", "Payload", IndexGroup = "udp.payload")]
    private FieldId _PayloadFieldId;

    // Warning field appended when no enclosing IP layer is found (tunnel misconfiguration, etc.)
    [StringField("udp.error.no_ip", "No enclosing IP layer", IndexGroup = "udp.error")]
    private FieldId _NoIpLayerFieldId;

    // Reported when the UDP length field is below the 8-byte header size.
    [StringField("udp.error.bad_length", "Bad UDP length", IndexGroup = "udp.error")]
    private FieldId _BadLengthFieldId;

    // Reported when the stream table is full (see udp.max_tracked_streams): no udp.stream is assigned for a new tuple.
    [StringField("udp.error.stream_limit", "UDP stream limit reached", IndexGroup = "udp.error")]
    private FieldId _StreamLimitFieldId;

    // A re-parse found no effect recorded for this layer, so its stream index is unknown
    // (TransportStreamState.NotRecorded).
    [StringField("udp.error.stream_unknown", "Stream index unknown", IndexGroup = "udp.error")]
    private FieldId _StreamUnknownFieldId;

    // Port dispatch table
    [ProtocolTableU64(PortTableName, "UDP Port")]
    private ProtocolTableId _PortTableId;

    // Content-based fallback table, resolved by name in _OnStartCustom; invalid when the stack registered none.
    private HeuristicProtocolTableId _HeuristicTableId;

    // Runtime setting for checksum verification. Off by default: verification costs one pass over the datagram per
    // packet
    // and needs the enclosing IP addresses for the pseudo-header.
    [BoolSetting("udp.verify_checksum", "Verify Checksum", "udp", Default = false)]
    private bool _VerifyChecksum;

    // Limit: number of UDP conversations (4-tuples) the tracker keeps. Value: default 10000; values at or above
    // int.MaxValue are
    // clamped to int.MaxValue in _TryAppendUdpStream. Threat: every distinct tuple adds a dictionary entry that lives
    // as long as
    // this protocol instance (the stack), so a scan or flood of distinct tuples would otherwise grow memory without
    // bound.
    // Configurable (setting, changed by the operator/user), not a constant, because the right size depends on the host
    // and the
    // capture. Posture: secure by default (tight default, raising it is opt-in), because the input comes from untrusted
    // networks. Exceeding it is an expected failure, reported per packet as udp.error.stream_limit, never a silent
    // drop; the
    // datagram itself is still parsed and dispatched, only the stream index is not assigned. Same rules as
    // tcp.max_tracked_streams.
    [U64Setting("udp.max_tracked_streams", "Maximum tracked UDP streams", "udp", Default = 10000,
        Description = "Upper bound for the number of tracked UDP conversations. A new conversation beyond it gets no stream index "
            + "and is flagged; raising the value lets a flood of distinct address/port pairs use more memory.")]
    private ulong _MaxTrackedStreams;

    #endregion

    #region Cross-Protocol Field References
    /// <summary>
    /// IP field ids for the tree fallback of <see cref="EnclosingIp.TryGet"/>, resolved in OnStart. The enclosing IP
    /// layer
    /// (stream key, checksum pseudo header) is read through <see cref="EnclosingIp"/> during Parse only.
    /// </summary>
    private IpTreeFieldIds _IpTreeIds;

    /// <summary>
    /// ProtocolId of the IPv6 protocol ("ipv6"), resolved at startup. <see cref="IPv6Protocol.UdpTransportLength"/>
    /// (the
    /// jumbogram length) describes the IPv6 payload itself, so it applies only when IPv6 dispatched this datagram
    /// directly.
    /// </summary>
    private ProtocolId _Ipv6ProtocolId;

    #endregion

    #region Stream tracking

    /// <summary>
    /// Tracks UDP conversations and assigns monotonic stream indices. Mutable cross-packet state: only the ordered
    /// first-parse path may call it (see the class remarks); replays use the recorded <see cref="StreamEffect"/>.
    /// </summary>
    private readonly UdpStreamTracker _StreamTracker = new();

    /// <summary>
    /// The shared rule that shows the stream identity (<c>udp.stream</c> or one of the three stream error fields), the
    /// same
    /// one TCP uses. Built in <see cref="_OnStartCustom"/>, after field registration.
    /// </summary>
    private TransportStreamFields _StreamFields = null!;

    /// <summary>
    /// Resolves cross-protocol field IDs for checksum computation and stream tracking and builds the stream field rule.
    /// </summary>
    partial void _OnStartCustom(Stack stack)
    {
        _IpTreeIds = IpTreeFieldIds.Resolve(stack);
        _Ipv6ProtocolId = stack.GetProtocolId("ipv6") ?? ProtocolId.Invalid;
        _HeuristicTableId = stack.GetHeuristicProtocolTableId(HeuristicTableName) ?? HeuristicProtocolTableId.Invalid;
        _StreamFields = new TransportStreamFields(
            _StreamFieldId,
            _UdpStreamGroupId,
            _StreamLimitFieldId,
            "UDP stream table is full (setting udp.max_tracked_streams); no stream index assigned",
            _NoIpLayerFieldId,
            _StreamUnknownFieldId,
            _UdpErrorGroupId);
    }

    /// <summary>
    /// Registers protocol-owned alias groups. Adds "udp.port" -> { udp.srcport, udp.dstport }
    /// as metadata; the alias is reachable only via the alias-group APIs on IStack and is
    /// independent of the dispatch table also named "udp.port".
    /// </summary>
    partial void _RegisterFieldsCustom(IStackBuilder builder, ProtocolId protocolId)
    {
        _PortAliasGroupId = builder.RegisterFieldAliasGroup(
            protocolId,
            "udp.port",
            "Any-match alias for source/destination UDP ports.",
            [_SrcPortFieldId, _DstPortFieldId]);
    }

    #endregion

    #region Parse

    /// <summary>
    /// Parses a Udp protocol unit from the supplied <paramref name="data"/> buffer,
    /// appending decoded fields under <paramref name="parentField"/> and dispatching any
    /// payload via the surrounding <paramref name="context"/>.
    /// <para>
    /// The first parse of a packet id draws stream indices from <see cref="UdpStreamTracker"/> and
    /// records them; every later parse of that id replays the recorded assignment and never touches
    /// the tracker. Both paths are separated by the watermark — see <see cref="_Gate"/>.
    /// </para>
    /// </summary>
    /// <param name="parentField">Parent field that receives the decoded protocol container and child fields.</param>
    /// <param name="data">Raw protocol bytes starting at this protocol's first header byte.</param>
    /// <param name="context">Owning stack used to dispatch the next-protocol payload (when applicable).</param>
    /// <returns>Number of bytes consumed, or a <see cref="ParseError"/> describing the failure.</returns>
    public ParseResult Parse(in MutField parentField, ReadOnlyMemory<byte> data, in ParseContext context)
    {
        Packet packet = parentField.Packet;

        // The effect store is keyed by (packet id, buffer location of this layer's data); a slice outside the packet's
        // buffers cannot be keyed, so ingest and replay would disagree: reject it.
        if (!parentField.TryGetEffectLayerKey(data, out ulong layerKey))
        {
            return ParseError.Custom(ProtocolName, "Parse data is not a slice of this packet's buffers.");
        }

        // First parse or replay is decided only by the ingest gate (no caller-supplied mode flag). Only the outermost
        // scope raises the watermark, so nested UDP layers of one packet are all first parses. A replay holds the inert
        // default scope.
        bool isReplay = _Gate.IsReplay(in context, packet.Id);
        IngestScope scope = isReplay
            ? default
            : _Gate.Enter(in context, packet.Id);

        // The scope ends in finally, also after errors and exceptions, so a later parse of this id can never
        // re-enter the first-parse path and draw a second stream index from the tracker.
        try
        {
            return _ParseBody(in parentField, data, in context, layerKey, isReplay);
        }
        finally
        {
            scope.Dispose();
        }
    }

    /// <summary>
    /// Parse body. <paramref name="layerKey"/> is <see cref="MutField.TryGetEffectLayerKey"/> at the parse call and
    /// <paramref name="isReplay"/> selects effect replay over tracker mutation.
    /// </summary>
    private ParseResult _ParseBody(
        in MutField parentField,
        ReadOnlyMemory<byte> data,
        in ParseContext context,
        ulong layerKey,
        bool isReplay)
    {
        if (data.Length < UdpHeader.HeaderSize)
        {
            return ParseError.InsufficientDataWithInfo(ProtocolName, UdpHeader.HeaderSize, (ulong)data.Length);
        }

        ReadOnlySpan<byte> span = data.Span;

        if (!UdpHeader.TryParse(span, out UdpHeader header))
        {
            return ParseError.InsufficientDataWithInfo(ProtocolName, UdpHeader.HeaderSize, (ulong)data.Length);
        }

        context.RecordProtocolPresence(_ProtocolId);
        context.RecordGroupPresence(_UdpGroupId);
        ushort srcPort = header.SrcPort;
        ushort dstPort = header.DstPort;
        ushort length = header.Length;
        ushort checksum = header.Checksum;

        // Compute payload bounds (guard against negative). The payload ends at the smaller of the UDP length field and
        // the
        // available data: the length field is attacker-controlled and may claim more than was captured, or (invalid)
        // less
        // than the header, and trailing bytes beyond it are not payload.
        uint effectiveLength = length;
        if (length == 0 && context.Dispatch.HasDispatch && context.Dispatch.CallerProtocolId == _Ipv6ProtocolId
            && IPv6Protocol.UdpTransportLength >= UdpHeader.HeaderSize)
        {
            effectiveLength = IPv6Protocol.UdpTransportLength;
        }
        int capturedLength = (int)Math.Min(effectiveLength, (uint)data.Length);
        int payloadLen = Math.Max(0, capturedLength - UdpHeader.HeaderSize);
        ReadOnlyMemory<byte> payloadData = data.Slice(UdpHeader.HeaderSize, payloadLen);

        // Record optional payload group if payload exists
        if (payloadLen > 0)
        {
            context.RecordGroupPresence(_UdpPayloadGroupId);
        }

        // ── Stream tracking and checksum pre-computation ──────────────────────────────────────────
        // The enclosing IP layer, by the one rule every transport uses (EnclosingIp: the innermost active IP parse, the
        // field
        // tree as fallback). It is looked up once and serves the stream key here and the checksum pseudo header below.
        bool ipFound = EnclosingIp.TryGet(in parentField, in _IpTreeIds, out EnclosingIpLayer ipLayer);

        // Whether the enclosing layer is IPv6. It decides how a zero checksum is read.
        bool enclosedByIpv6 = ipFound && ipLayer.IsIpv6;

        // The stream identity is shown by the rule TCP uses too (TransportStreamFields): udp.stream for a tracked
        // layer, one
        // named error field otherwise (no IP layer, as with misconfigured tunnels or unusual link-layer encapsulations;
        // full
        // table; replay without a recorded effect). The layer and its payload dispatch continue in every state: the
        // payload
        // dispatch is stateless, so DNS or SOME/IP above stay visible even when the stream index is unknown.
        TransportStream stream = ipFound
            ? _ResolveUdpStream(parentField.Packet.Id, in ipLayer, srcPort, dstPort, layerKey, isReplay)
            : TransportStream.NoIpLayer;
        _StreamFields.Append(in parentField, in context, stream);

        // Checksum verification is decided here, after the enclosing layer is known (needed for index group recording;
        // the
        // status field itself is appended further below once the UDP container exists, so the result is computed once).
        // A zero checksum means "not computed" over IPv4 (RFC 768), so there is nothing to verify and no status field.
        // Over
        // IPv6 the checksum is mandatory (RFC 8200 section 8.1) and a zero is invalid, so it is verified and reported
        // as bad
        // instead of being silently treated as "not computed".
        bool checksumVerified = _VerifyChecksum && (checksum != 0 || enclosedByIpv6);
        if (checksumVerified)
        {
            context.RecordGroupPresence(_UdpChecksumStatusGroupId);
        }

        // A length below the 8-byte header cannot be right (RFC 768). It is reported by name instead of being accepted
        // as
        // "no payload" without a sign.
        bool lengthBelowHeader = effectiveLength < UdpHeader.HeaderSize;
        if (lengthBelowHeader)
        {
            context.RecordGroupPresence(_UdpErrorGroupId);
        }

        // Packet info is deferred: only the value-typed ports are captured (one state box, a static lambda, no closure)
        // and the
        // text is built if the info column is read.
        // Set packet info so the info column reflects the transport layer ports.
        // Higher-level protocols (DNS, HTTP, etc.) can overwrite this later.
        parentField.SetPacketInfo(LazyString.FormatLazy(
            (srcPort, dstPort),
            static s => string.Create(CultureInfo.InvariantCulture, $"Src Port: {s.srcPort}, Dst Port: {s.dstPort}")));

        // The stream index, packet summary and presence groups have already been recorded. Header fields and checksum
        // calculation are only consumed by a field tree, a value cache or a field observer.
        if (parentField.HasFieldConsumers)
        {
            // Store the full UDP datagram (header + payload) in the field value (a slice, no copy).
            // The CustomRepresentation still shows "8 bytes" (the header size) to the user; it is a constant string, so
            // creating the LazyString allocates nothing.
            FieldValue containerValue = FieldValue.NewBytes(data)
                .WithCustomRepresentation(new LazyString("8 bytes"));
            MutField udpContainer = parentField.AppendWithCustomText(_ProtocolFieldId, containerValue, "User Datagram Protocol, Src Port: ", srcPort, ", Dst Port: ",
                dstPort);

            // UDP is fully eager: every descriptive field is appended during Parse() so that
            // index group recording and downstream filtering never depend on materialisation.
            // The any-match name "udp.port" is exposed via the alias group registered in
            // _RegisterFieldsCustom; no duplicate udp.port field node is appended.
            udpContainer.Append(_SrcPortFieldId, FieldValue.NewU64(srcPort));
            udpContainer.Append(_DstPortFieldId, FieldValue.NewU64(dstPort));

            string csumText = DisplayTables.FormatHexU16(checksum);
            udpContainer.AppendWithCustomText(_ChecksumFieldId, FieldValue.NewU64(checksum), csumText);

            if (checksumVerified)
            {
                TransportChecksum verdict = _DecideChecksum(ipFound, in ipLayer, data.Span, effectiveLength);
                string statusText = verdict switch
                {
                    TransportChecksum.Good => "[Good]",
                    TransportChecksum.Bad => "[Bad]",
                    _ => "[Unverified]",
                };
                udpContainer.Append(_ChecksumStatusFieldId, FieldValue.NewString(statusText));
            }

            udpContainer.Append(_LengthFieldId, FieldValue.NewU64(length));

            if (payloadLen > 0)
            {
                udpContainer.Append(_PayloadFieldId, FieldValue.NewBytes(payloadData));
            }
        }

        if (lengthBelowHeader)
        {
            parentField.Append(_BadLengthFieldId,
                FieldValue.NewString("UDP length is smaller than the 8-byte UDP header"));
        }

        // Dispatch by port on parentField (sibling dispatch — reuse payloadData, no copy). The lower port is tried
        // first
        // (the server side is usually the well-known, lower port); the higher port is only tried if the lower one
        // consumed
        // nothing. Unlike TCP there is no connection state, hence no learned server port and no reassembly; the
        // dispatch is
        // stateless, so replays need no recorded dispatch decision. The optional heuristic table runs last.
        if (payloadLen > 0)
        {
            ushort lowPort = Math.Min(srcPort, dstPort);
            ushort highPort = Math.Max(srcPort, dstPort);

            // Publish the ports for a parser reached through the heuristic table (it gets no dispatch key). Same
            // thread, same
            // packet; withdrawn in the finally below so no later parser can mistake it for its own packet's ports.
            TransportPorts enclosingPorts = TransportPorts.Current;
            TransportPorts.Current = new(parentField.Packet, parentField.Packet.Id, 17, srcPort, dstPort);
            try
            {
                ParseResult result = parentField.TryCallNextProtocolU64(_PortTableId, lowPort, payloadData, in context);
                if (result.TryPropagateError(out ParseResult error))
                {
                    return error;
                }

                bool consumed = result.TryGetConsumed(out _);
                if (!consumed && lowPort != highPort)
                {
                    ParseResult highResult = parentField.TryCallNextProtocolU64(_PortTableId, highPort, payloadData,
                        in context);
                    if (highResult.TryPropagateError(out ParseResult highError))
                    {
                        return highError;
                    }

                    consumed = highResult.TryGetConsumed(out _);
                }

                // Content-based fallback, like TCP: only when no port parser consumed anything. Stateless (UDP keeps no
                // connection state), so a replay runs the same test and reaches the same parser; a callee that keeps
                // its
                // own cross-packet state records its own replay effects.
                if (!consumed && _HeuristicTableId.IsValid)
                {
                    ParseResult heuristic = parentField.TryCallHeuristicProtocol(_HeuristicTableId, payloadData,
                        in context);
                    if (heuristic.TryPropagateError(out ParseResult heuristicError))
                    {
                        return heuristicError;
                    }
                }
            }
            finally
            {
                TransportPorts.Current = enclosingPorts;
            }
        }

        // Consumed bytes: the declared UDP length, capped to what was captured, but never less than the header that was
        // read:
        // a bogus length below 8 must not be reported as fewer consumed bytes than the header itself occupies.
        return Math.Max(capturedLength, UdpHeader.HeaderSize);
    }

    /// <summary>
    /// Decides the UDP checksum verdict (RFC 768: the ones' complement sum over the pseudo header, header and data is
    /// zero
    /// for a valid datagram) from the enclosing IP layer that <c>_ParseBody</c> looked up.
    /// </summary>
    /// <param name="found">Whether <paramref name="layer"/> was found.</param>
    /// <param name="layer">The enclosing IP layer from <see cref="EnclosingIp.TryGet"/>.</param>
    /// <param name="udpSpan">The datagram bytes starting at the UDP header, as captured.</param>
    /// <param name="udpLength">The UDP length field; used for the pseudo header and to bound the summed bytes.</param>
    /// <returns>
    /// <see cref="TransportChecksum.Unverified"/> without an enclosing IP layer or when the enclosing header declares
    /// more
    /// bytes than were captured; otherwise <see cref="TransportChecksum.Good"/> or <see cref="TransportChecksum.Bad"/>.
    /// </returns>
    /// <remarks>
    /// Same lookup and the same cut rule as TCP and ICMPv6 (Sync: TCP <c>_DecideChecksum</c>, ICMPv6
    /// <c>_DecideChecksum</c>). A UDP length field larger than the captured bytes of an uncut datagram is malformed and
    /// sums
    /// as bad. Cost: one pass over the datagram; no allocation.
    /// </remarks>
    private static TransportChecksum _DecideChecksum(
        bool found, in EnclosingIpLayer layer, ReadOnlySpan<byte> udpSpan, uint udpLength)
    {
        if (!found || layer.IsCut(udpSpan.Length))
        {
            return TransportChecksum.Unverified;
        }

        // Over IPv6 a zero checksum is invalid (RFC 8200 section 8.1; only IPv4 allows "not computed"), so it is bad
        // without
        // summing: a coincidental sum of zero must not turn it into [Good].
        if (layer.IsIpv6 && BinaryPrimitives.ReadUInt16BigEndian(udpSpan[6..]) == 0)
        {
            return TransportChecksum.Bad;
        }

        // Pseudo header with the UDP length field (not the captured length), then the datagram up to that length.
        int segmentLen = (int)Math.Min(udpLength, (uint)udpSpan.Length);
        return EnclosingIp.Verify(in layer, udpSpan[..segmentLen], _UdpProtocolNumber, udpLength);
    }

    #endregion

    #region Stream tracking helpers

    /// <summary>
    /// Resolves the stream identity of this UDP layer. On a first parse the index comes from the stream tracker and the
    /// outcome (index or full table) is recorded for this layer; on a replay it comes from the recorded effect and the
    /// tracker stays untouched. A replay without a recorded effect yields <see cref="TransportStream.NotRecorded"/>
    /// instead of
    /// a tracker mutation on a reader thread.
    /// </summary>
    /// <param name="id">The packet being parsed.</param>
    /// <param name="ipLayer">The enclosing IP layer; its addresses and the ports form the connection key.</param>
    /// <param name="srcPort">UDP source port.</param>
    /// <param name="dstPort">UDP destination port.</param>
    /// <param name="layerKey">Effect layer key of this UDP layer.</param>
    /// <param name="isReplay">Whether the ingest gate classified this parse as a replay.</param>
    /// <returns>The tracked index, <see cref="TransportStream.TableFull"/> or
    /// <see cref="TransportStream.NotRecorded"/>.</returns>
    private TransportStream _ResolveUdpStream(
        PacketId id,
        in EnclosingIpLayer ipLayer,
        ushort srcPort,
        ushort dstPort,
        ulong layerKey,
        bool isReplay)
    {
        // Replay: only the recorded effect answers; the connection key is not needed.
        if (isReplay)
        {
            if (!_TryGetStreamEffect(id, layerKey, out StreamEffect recorded))
            {
                return TransportStream.NotRecorded;
            }

            return recorded.IsLimitReached
                ? TransportStream.TableFull
                : TransportStream.Tracked(recorded.StreamIndex);
        }

        // First parse: the key normalizes the two directions of one tuple, so both share one stream index.
        UdpConnectionKey connKey = ipLayer.IsIpv6
            ? new(
                new UInt128(ipLayer.Ipv6Source.High, ipLayer.Ipv6Source.Low),
                new UInt128(ipLayer.Ipv6Destination.High, ipLayer.Ipv6Destination.Low),
                srcPort,
                dstPort)
            : UdpConnectionKey.FromIPv4(
                ipLayer.Ipv4Source.RawValue, ipLayer.Ipv4Destination.RawValue, srcPort, dstPort);

        // The setting is a ulong while the tracker compares against a Dictionary count (int), so values from
        // int.MaxValue up
        // are clamped instead of overflowing the cast.
        int maxStreams = _MaxTrackedStreams >= int.MaxValue
            ? int.MaxValue
            : (int)_MaxTrackedStreams;

        // A full table is an expected failure: the datagram is still parsed, but it gets no stream index. The outcome
        // is
        // recorded like an index, so a replay reproduces it even if the table had room later.
        if (!_StreamTracker.TryGetOrCreateStreamIndex(in connKey, maxStreams, out uint streamIndex))
        {
            _RecordStreamEffect(id, layerKey, StreamEffect.LimitReached);
            return TransportStream.TableFull;
        }

        _RecordStreamEffect(id, layerKey, new StreamEffect(streamIndex));
        return TransportStream.Tracked(streamIndex);
    }

    #endregion
}

/// <summary>
/// UDP header (8 bytes).
/// <code>
///  0                   1                   2                   3
///  0 1 2 3 4 5 6 7 8 9 0 1 2 3 4 5 6 7 8 9 0 1 2 3 4 5 6 7 8 9 0 1
/// +-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+
/// |          Source Port          |       Destination Port        |
/// +-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+
/// |            Length             |           Checksum            |
/// +-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+
/// </code>
/// </summary>
/// <remarks>
/// Decoded by hand (one length check, fixed-offset reads with <see cref="BinaryPrimitives"/>) instead of a generated
/// parser, so the JIT elides the per-read bounds checks and the dissector gets plain integers; declaration order
/// mirrors the wire layout for readability only. Thread safety: immutable value type.
/// </remarks>
internal readonly struct UdpHeader
{
    /// <summary>Source port number (bytes 0..1).</summary>
    public ushort SrcPort
    {
        get; init;
    }

    /// <summary>Destination port number (bytes 2..3).</summary>
    public ushort DstPort
    {
        get; init;
    }

    /// <summary>Length of the UDP datagram (header + payload) in bytes (bytes 4..5).</summary>
    public ushort Length
    {
        get; init;
    }

    /// <summary>One's complement checksum over pseudo-header, header, and payload (bytes 6..7).</summary>
    public ushort Checksum
    {
        get; init;
    }

    /// <summary>Serialized header size in bytes (8).</summary>
    internal const int HeaderSize = 8;

    /// <summary>
    /// Decodes the 8-byte header. Returns <see langword="false"/> with a default value when fewer than
    /// <see cref="HeaderSize"/> bytes are present. Longer input is accepted; only the first 8 bytes are read.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool TryParse(ReadOnlySpan<byte> source, out UdpHeader value)
    {
        // One length check up front; a short datagram is an expected failure, not an exception.
        if (source.Length < HeaderSize)
        {
            value = default;
            return false;
        }

        // Exact-size slice: after this the JIT knows every index below is in range and drops the bounds checks.
        ReadOnlySpan<byte> h = source[..HeaderSize];
        value = new UdpHeader
        {
            SrcPort = BinaryPrimitives.ReadUInt16BigEndian(h),          // 0..2
            DstPort = BinaryPrimitives.ReadUInt16BigEndian(h[2..]),     // 2..4
            Length = BinaryPrimitives.ReadUInt16BigEndian(h[4..]),      // 4..6
            Checksum = BinaryPrimitives.ReadUInt16BigEndian(h[6..]),    // 6..8
        };
        return true;
    }
}
