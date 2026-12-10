// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using IO = System.IO;

namespace NetworkInspector.Protocols;

/// <summary>
/// HTTP/1.x protocol parser (RFC 7230-7235).
/// Parses HTTP request and response messages from TCP stream data.
/// <para>
/// HTTP scans its headers during ingest to record presence and dispatch a decoded body with the active parse context.
/// Each valid message has an ordinary <c>http</c> field and a value-less <c>http.details</c> child. A dispatched
/// decoder
/// is attached before the details as their sibling. Opening either subtree leaves the other deferred, unless HTTP
/// itself was parsed below a lazy field, where the packet fills both subtrees immediately.
/// </para>
/// <para>Example field tree for a JSON response:</para>
/// <code>
/// http: HTTP/1.1 200 OK
/// ├── json                              [when a body decoder is selected]
/// └── http.details
///     ├── http.response: true
///     ├── http.response.version: "HTTP/1.1"
///     ├── http.response.code: 200
///     ├── http.response.phrase: "OK"
///     ├── http.header: "Content-Type: application/json" (repeated)
///     │   ├── http.header.name: "Content-Type"
///     │   └── http.header.value: "application/json"
///     ├── http.content_type_value: "application/json"
///     ├── http.content_length: 1234
///     ├── http.payload: (body bytes)
///     └── http.payload.decoded: (decoded body bytes) [if chunked/compressed]
/// </code>
/// </summary>
/// <remarks>
/// <para><b>Thread safety:</b> instances are immutable after registration completes.
/// All mutable state is initialised inside <c>RegisterFieldsCustom</c> / <c>_OnStartCustom</c>
/// (single-threaded build phase) and is read-only thereafter, so <see cref="IProtocol.Parse"/> may
/// be invoked concurrently from any number of threads on the same instance without external
/// synchronisation. Per-thread caches (when present) are stored in <c>[ThreadStatic]</c> fields.</para>
/// </remarks>
[Protocol("http", "Hypertext Transfer Protocol", Description = "HTTP/1.x (RFC 7230-7235)")]
[RegisterAtTable(TcpProtocol.PortTableName, TcpPort80)]
[RegisterAtTable(TcpProtocol.PortTableName, TcpPort8080)]
public sealed partial class HttpProtocol : IProtocol
{
    #region Constants

    /// <summary>Standard HTTP port.</summary>
    public const ulong TcpPort80 = 80;

    /// <summary>Common alternate HTTP port.</summary>
    public const ulong TcpPort8080 = 8080;

    /// <summary>Index group for always-present HTTP fields.</summary>
    private const string _HttpIndexGroup = "http";

    /// <summary>Protocol table name for content-type–based dispatch.</summary>
    public const string ContentTypeTableName = "http.content_type";

    /// <summary>
    /// Maximum number of headers to parse (DoS protection).
    /// Value: 256. Threat: a header flood making the eager scan and the field tree arbitrarily large. Constant, not
    /// configurable (a protocol-sized safety bound, no host dependence); secure by default (fixed), because the input
    /// comes from untrusted peers. Applies identically to the eager scan and the populator, which share one header
    /// walk.
    /// Exceeding it is an expected failure: the walk stops, the remaining header lines are shown as payload bytes, and
    /// the
    /// <c>http.error.header_limit</c> field names the limit.
    /// </summary>
    private const int _MaxHeaders = 256;

    /// <summary>
    /// Maximum header line length in bytes (DoS protection).
    /// Value: 8192. Threat: an endless unterminated line making each scan cost grow with the packet. Constant, not
    /// configurable; secure by default (fixed). A longer line stops the header walk exactly like the header count limit
    /// and is reported through the <c>http.error.header_limit</c> field.
    /// </summary>
    private const int _MaxLineLength = 8192;

    /// <summary>Protocol table name for HTTP Upgrade dispatch (e.g., WebSocket).</summary>
    public const string UpgradeTableName = "http.upgrade";

    /// <summary>Status code for 101 Switching Protocols.</summary>
    private const ushort _SwitchingProtocolsCode = 101;

    /// <summary>
    /// Error text for a decoded body that cannot be handed on because the packet's table of bound buffers is full.
    /// Limit: 255 additional buffers per packet (a constant of the packet's effect keys, not configurable); secure by
    /// default. Exceeding it is an expected failure that is named, not a silent drop.
    /// </summary>
    /// <seealso cref="IPv4Protocol"/>
    /// <remarks>
    /// The IPv4, IPv6, TCP, and SOME/IP-TP binders report their reassembled bytes with the same wording pattern.
    /// Sync: <c>WebSocketProtocol._BoundBufferLimitMessage</c> (the WebSocket text of the same limit).
    /// </remarks>
    private const string _BoundBufferLimitMessage =
        "Decoded HTTP body cannot be parsed further: a packet can hold at most 255 additional buffers";

    #endregion

    #region Protocol container

    /// <summary>Id of the <c>http</c> field ("Hypertext Transfer Protocol", bytes); set by the generated
    /// registration.</summary>
    [BytesField("http", "Hypertext Transfer Protocol", IndexGroup = _HttpIndexGroup)]
    private FieldId _ProtocolFieldId;

    #endregion

    #region Dispatch table — dispatches by Content-Type to sub-protocols (JSON, Text, etc.)

    /// <summary>
    /// Id of the string-keyed table <c>http.content_type</c> ("HTTP Content-Type"): the body is dispatched to the
    /// protocol
    /// registered for its media type.
    /// </summary>
    [ProtocolTableString(ContentTypeTableName, "HTTP Content-Type")]
    private ProtocolTableId _ContentTypeTableId;

    #endregion

    #region Dispatch table — dispatches by Upgrade header value (e.g., "websocket")

    /// <summary>
    /// Id of the string-keyed table <c>http.upgrade</c> ("HTTP Upgrade"): the data behind a 101 response is dispatched
    /// to the
    /// protocol registered for the Upgrade value.
    /// </summary>
    [ProtocolTableString(UpgradeTableName, "HTTP Upgrade")]
    private ProtocolTableId _UpgradeTableId;

    #endregion

    #region Request fields

    /// <summary>Id of the <c>http.request</c> field ("Request", a boolean); set by the generated
    /// registration.</summary>
    [BoolField("http.request", "Request", IndexGroup = "http.request")]
    private FieldId _RequestFieldId;

    /// <summary>Id of the <c>http.request.method</c> field ("Method", a string); set by the generated
    /// registration.</summary>
    [StringField("http.request.method", "Method", IndexGroup = "http.request")]
    private FieldId _RequestMethodFieldId;

    /// <summary>Id of the <c>http.request.uri</c> field ("URI", a string); set by the generated registration.</summary>
    [StringField("http.request.uri", "URI", IndexGroup = "http.request")]
    private FieldId _RequestUriFieldId;

    /// <summary>Id of the <c>http.request.version</c> field ("Version", a string); set by the generated
    /// registration.</summary>
    [StringField("http.request.version", "Version", IndexGroup = "http.request")]
    private FieldId _RequestVersionFieldId;

    #endregion

    #region Response fields

    /// <summary>Id of the <c>http.response</c> field ("Response", a boolean); set by the generated
    /// registration.</summary>
    [BoolField("http.response", "Response", IndexGroup = "http.response")]
    private FieldId _ResponseFieldId;

    /// <summary>Id of the <c>http.response.code</c> field ("Status Code", an unsigned integer); set by the generated
    /// registration.</summary>
    [U64Field("http.response.code", "Status Code", IndexGroup = "http.response")]
    private FieldId _ResponseCodeFieldId;

    /// <summary>Id of the <c>http.response.phrase</c> field ("Reason Phrase", a string); set by the generated
    /// registration.</summary>
    [StringField("http.response.phrase", "Reason Phrase", IndexGroup = "http.response")]
    private FieldId _ResponsePhraseFieldId;

    /// <summary>Id of the <c>http.response.version</c> field ("Version", a string); set by the generated
    /// registration.</summary>
    [StringField("http.response.version", "Version", IndexGroup = "http.response")]
    private FieldId _ResponseVersionFieldId;

    #endregion

    #region Header fields

    /// <summary>Id of the <c>http.header</c> field ("Header", a container without a value); set by the generated
    /// registration.</summary>
    [NoneField("http.header", "Header", IndexGroup = _HttpIndexGroup)]
    private FieldId _HeaderFieldId;

    /// <summary>Id of the <c>http.header.name</c> field ("Name", a string); set by the generated
    /// registration.</summary>
    [StringField("http.header.name", "Name", IndexGroup = _HttpIndexGroup)]
    private FieldId _HeaderNameFieldId;

    /// <summary>Id of the <c>http.header.value</c> field ("Value", a string); set by the generated
    /// registration.</summary>
    [StringField("http.header.value", "Value", IndexGroup = _HttpIndexGroup)]
    private FieldId _HeaderValueFieldId;

    #endregion

    #region Well-known header value fields

    /// <summary>Id of the <c>http.content_type_value</c> field ("Content-Type", a string); set by the generated
    /// registration.</summary>
    [StringField("http.content_type_value", "Content-Type", IndexGroup = "http.content_type")]
    private FieldId _ContentTypeFieldId;

    /// <summary>Id of the <c>http.content_length</c> field ("Content-Length", an unsigned integer); set by the
    /// generated registration.</summary>
    [U64Field("http.content_length", "Content-Length", IndexGroup = "http.content_length")]
    private FieldId _ContentLengthFieldId;

    /// <summary>Id of the <c>http.host</c> field ("Host", a string); set by the generated registration.</summary>
    [StringField("http.host", "Host", IndexGroup = "http.host")]
    private FieldId _HostFieldId;

    /// <summary>Id of the <c>http.user_agent</c> field ("User-Agent", a string); set by the generated
    /// registration.</summary>
    [StringField("http.user_agent", "User-Agent", IndexGroup = "http.user_agent")]
    private FieldId _UserAgentFieldId;

    /// <summary>Id of the <c>http.transfer_encoding</c> field ("Transfer-Encoding", a string); set by the generated
    /// registration.</summary>
    [StringField("http.transfer_encoding", "Transfer-Encoding", IndexGroup = "http.transfer_encoding")]
    private FieldId _TransferEncodingFieldId;

    /// <summary>Id of the <c>http.content_encoding</c> field ("Content-Encoding", a string); set by the generated
    /// registration.</summary>
    [StringField("http.content_encoding", "Content-Encoding", IndexGroup = "http.content_encoding")]
    private FieldId _ContentEncodingFieldId;

    /// <summary>Id of the <c>http.upgrade</c> field ("Upgrade", a string); set by the generated registration.</summary>
    [StringField("http.upgrade", "Upgrade", IndexGroup = "http.upgrade")]
    private FieldId _UpgradeFieldId;

    /// <summary>Id of the <c>http.connection</c> field ("Connection", a string); set by the generated
    /// registration.</summary>
    [StringField("http.connection", "Connection", IndexGroup = "http.connection")]
    private FieldId _ConnectionFieldId;

    #endregion

    #region Payload

    /// <summary>Id of the <c>http.payload</c> field ("Payload", bytes); set by the generated registration.</summary>
    [BytesField("http.payload", "Payload", IndexGroup = "http.payload")]
    private FieldId _PayloadFieldId;

    /// <summary>Id of the <c>http.payload.decoded</c> field ("Decoded Payload", bytes); set by the generated
    /// registration.</summary>
    [BytesField("http.payload.decoded", "Decoded Payload", IndexGroup = "http.payload.decoded")]
    private FieldId _DecodedPayloadFieldId;

    /// <summary>Id of the <c>http.error.not_http</c> field ("Not HTTP", a string); set by the generated
    /// registration.</summary>
    [StringField("http.error.not_http", "Not HTTP", IndexGroup = "http.error")]
    private FieldId _NotHttpFieldId;

    /// <summary>Reported when the header walk stopped at a fixed limit (header count or line length).</summary>
    [StringField("http.error.header_limit", "Header Limit Reached", IndexGroup = "http.error")]
    private FieldId _HeaderLimitFieldId;

    /// <summary>Reported when decompressing the body stopped at <c>http.max_decompressed_bytes</c>.</summary>
    [StringField("http.error.decompress_limit", "Decompression Limit Reached", IndexGroup = "http.error")]
    private FieldId _DecompressLimitFieldId;

    /// <summary>Owns the deferred HTTP start line, header, payload and limit fields. Its parent already holds the
    /// message bytes.</summary>
    [NoneField("http.details", "HTTP Details", IndexGroup = _HttpIndexGroup)]
    private FieldId _DetailsFieldId;

    #endregion

    #region Settings

    // Limit: largest decompressed HTTP body in bytes (Content-Encoding gzip, deflate, br).
    // Value: default 67108864 (64 MiB), allowed 1024 (1 KiB) to 137438953472 (128 GiB); a value outside the range is
    // rejected by
    // the settings layer and the default stays. Threat: decompression bomb, a few kilobytes expanding to gigabytes of
    // memory.
    // Configurable (setting, changed by the operator or user), not a constant, because the right size depends on the
    // host and
    // on the traffic; it is not a protocol fact. Posture: secure by default, because HTTP bodies come from untrusted
    // peers;
    // raising it is opt-in. Rejected alternative: a fixed constant (cripples hosts that inspect large downloads).
    // Exceeding it is an expected failure: inflating stops at the limit, the body stays undecoded (never truncated) and
    // the
    // http.error.decompress_limit field names this setting. Residual risk: a value near the maximum lets one body use
    // that
    // much memory (and time); in addition one array holds the result, so about 2 GiB is the hard bound whatever is
    // configured.
    [U64Setting("http.max_decompressed_bytes", "Maximum decompressed HTTP body size (bytes)", "http",
        Default = 67108864, HasMin = true, Min = 1024, HasMax = true, Max = 137438953472,
        Description = "Upper bound for a decompressed HTTP body in bytes (1 KiB to 128 GiB). A larger body is left undecoded and flagged. "
            + "Raising the value lets a small hostile body use more memory.")]
    private ulong _MaxDecompressedBytes;

    // Limit: most bytes bound to ONE packet in total when HTTP binds a decoded (dechunked and/or inflated) body, all
    // messages of
    // the packet together; the per-body limit above bounds one body only. The packet keeps one sum for all protocols,
    // so the bytes
    // that another protocol or the TCP transport bound count too (accepted: the total bounds the memory the packet
    // pins).
    // Value: default 268435456 (256 MiB, four times the per-body default), allowed 2048 (2 KiB) to 137438953472 (128
    // GiB), the range
    // of DerivedBytesLimit; a value outside the range is rejected by the settings layer and the default stays. Threat:
    // the bound
    // bodies stay referenced until the packet is recycled, and one TCP segment can complete many messages (a burst of
    // reordered
    // gzip responses released by one packet), so without a total one packet pins up to 255 bodies of the per-body limit
    // (16 GiB
    // at the defaults, deflate expands about 1000 to 1).
    // Configurable (setting, changed by the operator or user), not a constant, because the right size depends on the
    // host and
    // the traffic. Posture: secure by default, because the bodies come from untrusted peers, but relaxed on purpose
    // (owner
    // decision): four per-body maxima fit in one packet, far above what real traffic completes in one segment, and the
    // worst
    // case is 4 times the per-body limit instead of 255 times. Raising it is opt-in. Rejected alternatives: a total
    // equal to the
    // per-body limit (refuses the second of two ordinary large bodies in one segment), a fixed constant (cripples hosts
    // that
    // inspect large downloads), no total (the exposure above).
    // Exceeding it is an expected failure, not a truncation: the body that would pass the total is not bound or parsed,
    // the
    // packet reports a parse error that names this setting and the total (like the 255-buffer limit), and the bodies
    // bound before
    // it stay parsed. The HTTP fields of the message are still shown. Residual risk: the body that fails the check was
    // already
    // inflated (at most the per-body limit, freed at once), so the peak is the total plus one body; a value near the
    // maximum lets
    // one packet pin that much memory.
    [U64Setting("http.max_derived_bytes_per_packet", "Maximum decoded HTTP bytes per packet (bytes)", "http",
        Default = 268435456, HasMin = true, Min = 2048, HasMax = true, Max = 137438953472,
        Description = "Upper bound for all bytes bound to one packet when HTTP binds a decoded (dechunked or decompressed) body, in bytes "
            + "(2 KiB to 128 GiB); the bytes of other protocols and the TCP PDUs of the packet count too. "
            + "A body that would pass it is not parsed further and the packet reports an error that names this setting. "
            + "A value below http.max_decompressed_bytes also limits a single body. Raising the value lets one packet "
            + "that completes many messages use more memory.")]
    private ulong _MaxDerivedBytesPerPacket;

    #endregion

    #region Runtime state

    /// <summary>
    /// Lazy populator delegate for deferred field tree construction. Created once at stack start: converting the
    /// instance method <c>_PopulateHttpFields</c> per packet would allocate a delegate on every parse.
    /// </summary>
    private LazyPopulator _Populator = null!;

    /// <summary>
    /// Per-packet decoded body state passed through <see cref="LazyContext.Shared"/> when <see cref="Parse"/> decoded
    /// the body
    /// or hit the decompression limit. Absent for a body that has nothing to show (plain, failed, or refused).
    /// </summary>
    /// <param name="Decoding">Admitted decoded body bytes and limit flags.</param>
    private sealed record HttpBodyState(BodyDecoding Decoding);

    /// <summary>Cached protocol ID for JSON sub-protocol (resolved at startup).</summary>
    private ProtocolId _JsonProtocolId;

    private readonly HashSet<uint> _UpgradedStreams = [];
    private readonly EffectStore<bool> _WebSocketUnits = new();

    /// <summary>Cached protocol ID for Text sub-protocol (resolved at startup).</summary>
    private ProtocolId _TextProtocolId;

    /// <summary>The populator emits fields owned by this protocol, so unrelated projections can leave it
    /// unopened.</summary>
    partial void _RegisterFieldsCustom(IStackBuilder builder, ProtocolId protocolId)
    {
        builder.DeclareProtocolLocalLazyContainer(_DetailsFieldId);
    }

    /// <summary>
    /// Resolves sub-protocol IDs for content-type dispatch.
    /// </summary>
    partial void _OnStartCustom(Stack stack)
    {
        _Populator = _PopulateHttpFields;
        _JsonProtocolId = stack.GetProtocolId("json") ?? ProtocolId.Invalid;
        _TextProtocolId = stack.GetProtocolId("text") ?? ProtocolId.Invalid;
    }

    /// <summary>
    /// Parses an HTTP/1.x message from TCP stream data.
    /// Uses lazy population for the header/body field tree. Eagerly it parses the first line for the summary,
    /// scans the headers for index groups and dispatch values, and decodes and binds the body on every parse, whatever
    /// the
    /// parse mode, so the effect layer keys of later layers in the same packet do not depend on it. Sub-protocol
    /// dispatch
    /// (content-type, JSON/Text fallback and the HTTP Upgrade table) is performed <b>eagerly</b> here with the real
    /// index-carrying <see cref="ParseContext"/> so dispatched sub-protocols record their index groups during
    /// the capture/index phase (the lazy populator no longer dispatches).
    /// </summary>
    /// <param name="parentField">The parent field that receives the HTTP container.</param>
    /// <param name="data">One reassembled HTTP/1 message, or a TCP payload that may not be HTTP.</param>
    /// <param name="context">The parse context used to record presence and to dispatch sub-protocols.</param>
    /// <returns>
    /// The number of bytes consumed (all of <paramref name="data"/>); an insufficient-data error when the buffer
    /// has no complete first line but could still become an HTTP start line; a dispatch error from a sub-protocol; or a
    /// parse error that names the limit (255 buffers, or <c>http.max_derived_bytes_per_packet</c> in total) when a
    /// decoded body
    /// cannot be bound to the packet (nothing is dispatched then).
    /// A payload that is not HTTP is consumed whole and flagged with the <c>http.error.not_http</c> field.
    /// </returns>
    public ParseResult Parse(in MutField parentField, ReadOnlyMemory<byte> data, in ParseContext context)
    {
        ReadOnlySpan<byte> span = data.Span;

        bool tracked = TcpProtocol.TryGetCurrentStream(parentField.Packet.Id, out uint stream, out bool forward,
            out bool replay);
        if (tracked && parentField.TryGetEffectLayerKey(data, out ulong key))
        {
            int packetId = parentField.Packet.Id.Value;
            bool upgraded = replay ? _WebSocketUnits.TryGet(packetId, key, out _) : _UpgradedStreams.Contains(stream);
            if (upgraded)
            {
                if (!replay)
                {
                    _WebSocketUnits.Record(packetId, key, true);
                }
                return parentField.TryCallNextProtocolString(_UpgradeTableId, "websocket", data, in context);
            }
        }

        // Find the first line (request line or status line). Without a line end the bytes either still look like the
        // start of an HTTP message (ask for more data) or are not HTTP (flagged below, consumed whole).
        int firstLineEnd = _FindLineEnd(span);
        if (firstLineEnd < 0)
        {
            if (Http1MessageDetector.CouldBeHttpPrefix(span))
            {
                return ParseError.InsufficientDataWithInfo(ProtocolName, 1, (ulong)data.Length);
            }

            context.RecordProtocolPresence(_ProtocolId);
            context.RecordGroupPresence(_HttpErrorGroupId);
            parentField.Append(_NotHttpFieldId, FieldValue.NewString("Payload is not an HTTP/1 start line"));
            return data.Length;
        }

        ReadOnlySpan<byte> firstLine = span[..firstLineEnd];

        // Determine if this is a request or response
        bool isResponse = firstLine.StartsWith("HTTP/"u8);
        string? method = isResponse ? null : _ReadMethod(firstLine);
        bool isRequest = method is not null;

        if (!isRequest && !isResponse)
        {
            context.RecordProtocolPresence(_ProtocolId);
            context.RecordGroupPresence(_HttpErrorGroupId);
            parentField.Append(_NotHttpFieldId, FieldValue.NewString("Payload is not an HTTP/1 start line"));
            return data.Length;
        }

        context.RecordProtocolPresence(_ProtocolId);
        context.RecordGroupPresence(_HttpGroupId);

        if (isRequest)
        {
            context.RecordGroupPresence(_HttpRequestGroupId);
        }
        else
        {
            context.RecordGroupPresence(_HttpResponseGroupId);
        }

        // Build summary from first line. Non-ASCII bytes become '?' (the line is display text only). The first line
        // is not length-limited here; it is bounded by the size of the message handed in.
        string firstLineText = Encoding.ASCII.GetString(firstLine);
        LazyString summary = new(firstLineText);

        // Set packet info
        parentField.SetPacketInfo(summary);

        // Scan once for the actual dispatch key and index groups. Descriptive fields are produced on demand.
        int bodyOffset = _SkipPastCrLf(span, firstLineEnd);
        HttpDispatchScan scan = _ScanHeadersCore(span, ref bodyOffset, context.HasIndex);
        if (context.HasIndex)
        {
            _RecordHeaderGroups(in context, in scan);
        }
        string? baseType = bodyOffset < data.Length && scan.ContentType is not null
            ? _ExtractBaseContentType(scan.ContentType)
            : null;
        bool upgrade = isResponse && scan.Upgrade is not null
            && _ParseStatusCodeFromLine(firstLine) == _SwitchingProtocolsCode
            && scan.ConnectionUpgrade;
        if (tracked && !replay && upgrade && string.Equals(scan.Upgrade?.Trim(), "websocket", StringComparison
            .OrdinalIgnoreCase))
        {
            _UpgradedStreams.Add(stream);
            if (scan.WebSocketExtensions is { } extensions && context.Stack is { } stack)
            {
                WebSocketProtocol.Negotiate(stack, stream, forward, extensions);
            }
        }
        if (upgrade)
        {
            baseType = null;
            // Bytes after a 101 start the upgraded protocol directly.
            scan.IsChunked = false;
            scan.ContentEncoding = null;
        }

        // Invariant: the body is decoded, and its decoded bytes are bound to the packet, on every parse of the message,
        // whatever the parse mode (field tree, skip, index, consumers). Bound buffers number the effect layer keys of
        // every
        // layer parsed after this message in the same packet (TCP binds the next reassembled PDU behind it), so a bind
        // that
        // depended on the mode would shift those keys between the first parse and a replay: a later HTTP or WebSocket
        // layer
        // would then miss its own record or find another layer's. TcpProtocol replays PDUs in recorded order and relies
        // on it.
        // Perf: an unindexed Skip parse without body dispatch or http.details consumers decodes too, bounded per body
        // by
        // http.max_decompressed_bytes. Rejected: decoding only when someone wants the body (mode-dependent layer keys).
        // Security: threat — a single TCP segment carrying many pipelined compressed responses could exceed
        // http.max_derived_bytes_per_packet if bodies were decoded after Packet.Seal (post-seal cursors cannot bind
        // buffers).
        // Mitigation — every decoded body is bound here, before seal, under that per-packet total, and the populator
        // never
        // decodes: it shows only what this parse admitted. Rejected: deferring DerivedBytesLimit to _PopulateHttpFields
        // (impossible after seal). Residual risk: none beyond the two limits.
        ProtocolId bodyFallback = _GetBodyFallback(baseType);
        bool dispatchBody = upgrade
            || _HasBodyDispatchTarget(baseType, bodyFallback, context.Stack);
        ParseError? bodyError = _PrepareBody(
            in parentField, data, bodyOffset, in scan, in context, out BodyDecoding bodyDecoding);

        MutField container = parentField.AppendWithCustomText(_ProtocolFieldId, FieldValue.NewBytes(data), summary);
        if (bodyError is null && !bodyDecoding.Bytes.IsEmpty && dispatchBody)
        {
            string? upgradeTarget = upgrade
                ? scan.Upgrade
                : null;
            ParseResult dispatched = _DispatchHttpBody(
                in container, bodyDecoding.Bytes, baseType, bodyFallback, upgradeTarget, in context);
            if (dispatched.TryGetError(out ParseError decoderError))
            {
                // Field observers can call other parsers and replace the thread-local error.
                bodyError = decoderError;
            }
        }

        // The details show what this parse admitted: a decoded body, or the decompression limit. A body that was not
        // decoded
        // (plain, failed, or refused by the per-packet total) has nothing to show, so no state is allocated for it.
        if (container.HasFieldConsumers)
        {
            HttpBodyState? body = bodyDecoding.Decoded || bodyDecoding.LimitExceeded
                ? new HttpBodyState(bodyDecoding)
                : null;
            container.AppendLazy(_DetailsFieldId, FieldValue.None, _Populator, FieldValue.NewBytes(data), body);
        }

        if (bodyError is { } failure)
        {
            return failure;
        }
        return data.Length;
    }

    /// <summary>
    /// Scans headers to select a body decoder and collect header presence flags without recording index groups or
    /// building fields.
    /// </summary>
    /// <param name="span">The complete HTTP message.</param>
    /// <param name="offset">First header on entry and first body byte on return.</param>
    /// <param name="hasIndex">Whether header-derived presence flags needed only by <see cref="PacketIndex"/> must be
    /// evaluated.</param>
    /// <returns>The header values and stop reason gathered in one pass.</returns>
    private static HttpDispatchScan _ScanHeadersCore(ReadOnlySpan<byte> span, ref int offset, bool hasIndex = false)
    {
        HttpDispatchScan scan = default;

        // A header-only message has neither a decoder to select nor a body to decompress. Without an index
        // the header values are only needed by the details callback. Confirm the end with the same bounded
        // iterator: a body can itself end in a blank line, and a header limit can leave bytes for the body.
        if (!span.StartsWith("HTTP/"u8) && !hasIndex && span.EndsWith("\r\n\r\n"u8))
        {
            int end = offset;
            int lines = 0;
            while (_NextHeaderStep(span, ref end, lines, out _) == _HeaderStep.Line)
            {
                lines++;
            }
            if (end == span.Length)
            {
                offset = end;
                scan.StopStep = _HeaderStep.End;
                return scan;
            }
        }

        // This loop must stop at exactly the same header as the loop in _AppendHttpFields. Both take their steps from
        // _NextHeaderStep, so the limits and the end-of-headers test cannot drift apart (the recorded index groups and
        // the
        // materialized fields would diverge). When a limit stops the walk, offset stays inside the header block and the
        // remaining bytes count as body.
        int headerCount = 0;
        _HeaderStep step;
        while ((step = _NextHeaderStep(span, ref offset, headerCount, out ReadOnlySpan<byte> headerLine)) == _HeaderStep
            .Line)
        {
            _ScanHeaderLineForDispatch(headerLine, ref scan, hasIndex);
            headerCount++;
        }

        scan.StopStep = step;
        return scan;
    }

    /// <summary>Records header-derived presence groups from a completed <see cref="HttpDispatchScan"/>.</summary>
    /// <param name="context">Active parse context carrying the <see cref="PacketIndex"/>.</param>
    /// <param name="scan">Header scan result produced by <see cref="_ScanHeadersCore"/>.</param>
    private void _RecordHeaderGroups(in ParseContext context, in HttpDispatchScan scan)
    {
        // The populator emits http.error.header_limit exactly when the walk stopped at a limit.
        if (scan.StopStep is _HeaderStep.TooManyHeaders or _HeaderStep.LineTooLong)
        {
            context.RecordGroupPresence(_HttpErrorGroupId);
        }

        // Record header-derived index groups before any body handling so they are present even for
        // header-only messages (no body).
        if (scan.ContentType is not null)
        {
            context.RecordGroupPresence(_HttpContent_typeGroupId);
        }
        if (scan.HasContentLength)
        {
            context.RecordGroupPresence(_HttpContent_lengthGroupId);
        }
        if (scan.HasHost)
        {
            context.RecordGroupPresence(_HttpHostGroupId);
        }
        if (scan.HasUserAgent)
        {
            context.RecordGroupPresence(_HttpUser_agentGroupId);
        }
        if (scan.HasTransferEncoding)
        {
            context.RecordGroupPresence(_HttpTransfer_encodingGroupId);
        }
        if (scan.ContentEncoding is not null)
        {
            context.RecordGroupPresence(_HttpContent_encodingGroupId);
        }
        if (scan.Upgrade is not null)
        {
            context.RecordGroupPresence(_HttpUpgradeGroupId);
        }
        if (scan.HasConnection)
        {
            context.RecordGroupPresence(_HttpConnectionGroupId);
        }
    }

    /// <summary>
    /// Returns whether <paramref name="baseType"/> resolves to a built-in fallback dissector or a protocol registered
    /// in the
    /// <c>http.content_type</c> dispatch table.
    /// </summary>
    /// <param name="baseType">Normalized media type without parameters, or <see langword="null"/>.</param>
    /// <param name="fallback">Pre-resolved built-in fallback protocol id (JSON or Text).</param>
    /// <param name="stack">Owning protocol stack, or <see langword="null"/> when none is attached.</param>
    /// <returns><see langword="true"/> when at least one sub-protocol is registered for the body.</returns>
    private bool _HasBodyDispatchTarget(string? baseType, ProtocolId fallback, Stack? stack)
    {
        if (baseType is null)
        {
            return false;
        }

        if (fallback.IsValid)
        {
            return true;
        }

        return stack is not null
            && _ContentTypeTableId.IsValid
            && !stack.GetProtocolsFromStringProtocolTable(_ContentTypeTableId, baseType).IsEmpty;
    }

    /// <summary>
    /// Decodes an HTTP body during every parse and binds the decoded bytes to the packet under
    /// <c>http.max_derived_bytes_per_packet</c>, independent of the parse mode, so the buffer list (and with it the
    /// effect
    /// layer keys of later layers) is the same on a first parse and on every replay.
    /// </summary>
    /// <param name="parent">Parent cursor whose packet receives bound decoded buffers.</param>
    /// <param name="data">Complete HTTP message bytes.</param>
    /// <param name="offset">Start offset of the HTTP body inside <paramref name="data"/>.</param>
    /// <param name="scan">Header values gathered by <see cref="_ScanHeadersCore"/>.</param>
    /// <param name="context">Parse context for index group recording.</param>
    /// <param name="decoding">Resulting body slice and decode flags.</param>
    /// <returns>A limit parse error when binding fails; <see langword="null"/> otherwise.</returns>
    private ParseError? _PrepareBody(
        in MutField parent,
        ReadOnlyMemory<byte> data,
        int offset,
        in HttpDispatchScan scan,
        in ParseContext context,
        out BodyDecoding decoding)
    {
        decoding = default;
        if (offset >= data.Length)
        {
            return null;
        }

        context.RecordGroupPresence(_HttpPayloadGroupId);
        decoding = _DecodeBody(data[offset..], scan.IsChunked, scan.ContentEncoding);
        if (decoding.LimitExceeded)
        {
            context.RecordGroupPresence(_HttpErrorGroupId);
        }
        if (!decoding.Decoded)
        {
            return null;
        }

        // A decoded empty body has a display field and no bytes to dispatch. Every non-empty decoded representation is
        // bound,
        // in every parse mode, so the effect layer keys of later layers do not depend on the mode (see Parse) and the
        // total
        // retained data stays within the packet's derived-byte budget.
        if (!decoding.Bytes.IsEmpty
            && !DerivedBytesLimit.TryBind(in parent, decoding.Bytes, _MaxDerivedBytesPerPacket, out _,
                out DerivedBytesFailure failure))
        {
            decoding = new BodyDecoding(default, false, decoding.LimitExceeded, Refused: true);
            string errorMessage = failure == DerivedBytesFailure.TotalExceeded
                ? DerivedBytesLimit.Text("Decoded HTTP bodies", _MaxDerivedBytesPerPacket, "http.max_derived_bytes_per_packet")
                : _BoundBufferLimitMessage;
            return ParseError.Custom(ProtocolName, errorMessage);
        }
        context.RecordGroupPresence(_HttpPayloadDecodedGroupId);
        return null;
    }

    /// <summary>Dispatches the admitted packet slice by media type, built-in JSON/text fallback or negotiated
    /// upgrade.</summary>
    private ParseResult _DispatchHttpBody(
        in MutField container, ReadOnlyMemory<byte> dispatchBody, string? baseType, ProtocolId fallback,
            string? upgrade, in ParseContext context)
    {
        bool dispatched = false;
        if (baseType is not null)
        {
            ParseResult dispatchResult = container.TryCallNextProtocolString(
                _ContentTypeTableId, baseType, dispatchBody, in context);
            if (dispatchResult.TryPropagateError(out ParseResult error))
            {
                return error;
            }
            dispatched = dispatchResult.TryGetConsumed(out int consumed) && consumed > 0;

            // Fallback: dispatch known content types to built-in protocols. An error of the built-in protocol leaves
            // like the
            // error of the content-type table above, so it reaches packet.error and the upgrade branch below never runs
            // on a
            // body that failed.
            if (!dispatched && fallback.IsValid)
            {
                ParseResult fallbackResult = container.CallProtocol(fallback, dispatchBody, in context);
                if (fallbackResult.TryPropagateError(out ParseResult fallbackError))
                {
                    return fallbackError;
                }
                dispatched = fallbackResult.TryGetConsumed(out int fallbackConsumed) && fallbackConsumed > 0;
            }
        }

        // Handle HTTP 101 Switching Protocols — dispatch remaining data via upgrade table
        if (!dispatched && upgrade is not null)
        {
            // Dispatch the body (if any) to the upgraded protocol via http.upgrade table.
            // Use lowercase key to match registration (e.g., "websocket" per RFC 6455).
#pragma warning disable CA1308 // Normalize strings to uppercase — protocol table keys are lowercase by convention
            string upgradeKey = upgrade.Trim().ToLowerInvariant();
#pragma warning restore CA1308
            ParseResult upgradeResult = container.TryCallNextProtocolString(
                _UpgradeTableId, upgradeKey, dispatchBody, in context);
            if (upgradeResult.TryPropagateError(out ParseResult upgradeError))
            {
                return upgradeError;
            }
        }

        return 0;
    }

    /// <summary>
    /// Extracts the HTTP status code from a status line (e.g. <c>HTTP/1.1 200 OK</c>) without
    /// building any field. Returns 0 when the line cannot be parsed.
    /// </summary>
    /// <param name="line">The status line without its line ending.</param>
    /// <returns>The status code, or 0 when it cannot be parsed (0 never matches the 101 check).</returns>
    private static ushort _ParseStatusCodeFromLine(ReadOnlySpan<byte> line)
    {
        int firstSpace = line.IndexOf((byte)' ');
        if (firstSpace < 0)
        {
            return 0;
        }

        ReadOnlySpan<byte> rest = line[(firstSpace + 1)..].TrimStart(" \t"u8);
        int secondSpace = rest.IndexOfAny((byte)' ', (byte)'\t');
        ReadOnlySpan<byte> codeSpan;
        if (secondSpace < 0)
        {
            codeSpan = rest;
        }
        else
        {
            codeSpan = rest[..secondSpace];
        }

        if (_TryParseStatusCode(codeSpan, out ushort code))
        {
            return code;
        }

        return 0;
    }

    /// <summary>
    /// Scans a single HTTP header line for the values that drive sub-protocol dispatch and the
    /// header-derived index groups, without appending any field. Used by the eager dispatch path
    /// in <see cref="IProtocol.Parse"/>. The presence flags mirror the populator's emission conditions so the
    /// index records http.content_type / .content_length / .host / .user_agent / .transfer_encoding
    /// / .content_encoding / .upgrade / .connection exactly when the populator emits the field.
    /// </summary>
    /// <param name="line">One header line without its line ending.</param>
    /// <param name="scan">The scratch that collects the values; a later header of the same name overwrites an earlier
    /// one.</param>
    /// <param name="indexed">Whether valid Content-Length presence is needed before materialization.</param>
    /// <remarks>
    /// Must stay in step with <c>_ParseHeaderLine</c>. Content-Length is read by the same helper
    /// (<c>_TryParseContentLength</c>) in both, so the index group and the materialized field always agree.
    /// </remarks>
    private static void _ScanHeaderLineForDispatch(ReadOnlySpan<byte> line, ref HttpDispatchScan scan, bool indexed)
    {
        if (!Http1MessageDetector.SplitHeader(line, out ReadOnlySpan<byte> name, out ReadOnlySpan<byte> value))
        {
            return;
        }
        switch (_KnownHeaderName(name))
        {
            case "Content-Type":
                scan.ContentType = _ReadContentType(value);
                break;
            case "Content-Length":
                // Multiple lines imply presence if any one of them parses.
                scan.HasContentLength |= indexed && _TryParseContentLength(value, out _);
                break;
            case "Host":
                scan.HasHost = true;
                break;
            case "User-Agent":
                scan.HasUserAgent = true;
                break;
            case "Transfer-Encoding":
                scan.HasTransferEncoding = true;
                scan.IsChunked |= Http1MessageDetector.HasToken(value, "chunked"u8);
                break;
            case "Content-Encoding":
                scan.ContentEncoding = _ReadContentEncoding(value);
                break;
            case "Sec-WebSocket-Extensions":
                scan.WebSocketExtensions = Encoding.ASCII.GetString(value);
                break;
            case "Upgrade":
                scan.Upgrade = Ascii.EqualsIgnoreCase(value, "websocket"u8)
                    ? "websocket"
                    : Encoding.ASCII.GetString(value);
                break;
            case "Connection":
                scan.HasConnection = true;
                scan.ConnectionUpgrade |= Http1MessageDetector.HasToken(value, "upgrade"u8);
                break;
        }
    }

    /// <summary>Recognizes the protocol's fixed vocabulary without allocating or interning input from the
    /// capture.</summary>
    private static string? _KnownHeaderName(ReadOnlySpan<byte> name) => name.Length switch
    {
        24 when System.Text.Ascii.EqualsIgnoreCase(name, "Sec-WebSocket-Extensions"u8) => "Sec-WebSocket-Extensions",
        4 when System.Text.Ascii.EqualsIgnoreCase(name, "Host"u8) => "Host",
        7 when System.Text.Ascii.EqualsIgnoreCase(name, "Upgrade"u8) => "Upgrade",
        10 when System.Text.Ascii.EqualsIgnoreCase(name, "Connection"u8) => "Connection",
        10 when System.Text.Ascii.EqualsIgnoreCase(name, "User-Agent"u8) => "User-Agent",
        12 when System.Text.Ascii.EqualsIgnoreCase(name, "Content-Type"u8) => "Content-Type",
        14 when System.Text.Ascii.EqualsIgnoreCase(name, "Content-Length"u8) => "Content-Length",
        16 when System.Text.Ascii.EqualsIgnoreCase(name, "Content-Encoding"u8) => "Content-Encoding",
        17 when System.Text.Ascii.EqualsIgnoreCase(name, "Transfer-Encoding"u8) => "Transfer-Encoding",
        _ => null
    };

    /// <summary>Reuses the exact spelling of common media types. Parameters and other spellings remain visible as
    /// sent.</summary>
    /// <param name="value">Trimmed <c>Content-Type</c> header value bytes.</param>
    /// <returns>Shared literal for common media types, or a newly decoded ASCII string.</returns>
    private static string _ReadContentType(ReadOnlySpan<byte> value) => value.Length switch
    {
        9 when value.SequenceEqual("text/html"u8) => "text/html",
        10 when value.SequenceEqual("text/plain"u8) => "text/plain",
        16 when value.SequenceEqual("application/json"u8) => "application/json",
        24 when value.SequenceEqual("application/octet-stream"u8) => "application/octet-stream",
        _ => Encoding.ASCII.GetString(value),
    };

    /// <summary>Reuses canonical literals for standard content codings so unindexed scans allocate no string.</summary>
    /// <param name="value">Trimmed <c>Content-Encoding</c> header value bytes.</param>
    /// <returns>Shared literal for <c>br</c>, <c>gzip</c>, or <c>deflate</c>, or a newly decoded ASCII
    /// string.</returns>
    private static string _ReadContentEncoding(ReadOnlySpan<byte> value) => value.Length switch
    {
        2 when Ascii.EqualsIgnoreCase(value, "br"u8) => "br",
        4 when Ascii.EqualsIgnoreCase(value, "gzip"u8) => "gzip",
        7 when Ascii.EqualsIgnoreCase(value, "deflate"u8) => "deflate",
        _ => Encoding.ASCII.GetString(value),
    };

    /// <summary>
    /// Mutable scratch holding the header-derived values gathered during the header scan.
    /// Carries both the values that drive sub-protocol dispatch and decoding (content type, transfer/content
    /// encoding, upgrade, connection) and the presence flags used to record header-derived index
    /// groups, so the scan decides both in a single header walk.
    /// A mutable struct passed by <see langword="ref"/>: it lives on the stack of <see cref="_ScanHeadersCore"/>, so
    /// the scan
    /// allocates no scratch object; it must never be copied while it is being filled.
    /// </summary>
    private struct HttpDispatchScan
    {
        /// <summary>Value of the last <c>Content-Type</c> header (parameters included); <see langword="null"/> when
        /// none was seen.</summary>
        public string? ContentType;

        /// <summary>Whether a <c>Content-Length</c> header with a valid non-negative number was seen (the field is
        /// emitted only then).</summary>
        public bool HasContentLength;

        /// <summary>Whether a <c>Host</c> header was seen.</summary>
        public bool HasHost;

        /// <summary>Whether a <c>User-Agent</c> header was seen.</summary>
        public bool HasUserAgent;

        /// <summary>Whether a <c>Transfer-Encoding</c> header was seen.</summary>
        public bool HasTransferEncoding;

        /// <summary>Whether the <c>Transfer-Encoding</c> value contains <c>chunked</c> (case-insensitive); the body is
        /// then dechunked.</summary>
        public bool IsChunked;

        /// <summary>Value of the last <c>Content-Encoding</c> header; <see langword="null"/> when none was
        /// seen.</summary>
        public string? ContentEncoding;

        /// <summary>Value of the last <c>Upgrade</c> header, the key of the upgrade dispatch table;
        /// <see langword="null"/> when none was seen.</summary>
        public string? Upgrade;

        /// <summary>Value of the last <c>Sec-WebSocket-Extensions</c> header; <see langword="null"/> when none was
        /// seen.</summary>
        public string? WebSocketExtensions;

        /// <summary>Whether at least one <c>Connection</c> header was seen.</summary>
        public bool HasConnection;

        /// <summary>Whether a <c>Connection</c> header carried the <c>upgrade</c> token.</summary>
        public bool ConnectionUpgrade;

        /// <summary>Step that ended the header walk (<see cref="_HeaderStep.End"/> or a header limit/unterminated
        /// stop).</summary>
        public _HeaderStep StopStep;
    }

    /// <summary>Builds details from the original message and the body state <see cref="Parse"/> admitted; it never
    /// decodes.</summary>
    /// <param name="context">Lazy expansion context holding the container, raw HTTP message bytes, and optional shared
    /// body state.</param>
    /// <returns>Zero on success, or a parse error when the input does not hold HTTP message bytes.</returns>
    private ParseResult _PopulateHttpFields(in LazyContext context)
    {
        if (!context.Input.Data.TryGetAsBytes(out ReadOnlyMemory<byte> data))
        {
            return ParseError.InvalidData(ProtocolName, "HTTP details require message bytes");
        }

        // Invariant: Parse decodes every body (see Parse), so an absent state means "nothing to show", never "not
        // decoded yet".
        BodyDecoding decoding = context.Shared is HttpBodyState state
            ? state.Decoding
            : default;
        return _PopulateHttpFields(context.Container, data, decoding);
    }

    /// <summary>Emits HTTP description fields with the body state <see cref="Parse"/> admitted.</summary>
    /// <param name="container">Destination <c>http.details</c> container.</param>
    /// <param name="httpData">Complete HTTP message bytes.</param>
    /// <param name="decoding">
    /// Decoded body state from <see cref="Parse"/>, or <see langword="default"/> when the body has nothing to show.
    /// </param>
    /// <returns>Zero on success, or an insufficient-data error when no first line exists.</returns>
    private ParseResult _PopulateHttpFields(in MutField container, ReadOnlyMemory<byte> httpData, BodyDecoding decoding)
    {
        int firstLineEnd = _FindLineEnd(httpData.Span);
        if (firstLineEnd < 0)
        {
            return ParseError.InsufficientDataWithInfo(ProtocolName, 1, 0);
        }
        ReadOnlySpan<byte> firstLine = httpData.Span[..firstLineEnd];
        bool isResponse = firstLine.StartsWith("HTTP/"u8);
        string? method = isResponse
            ? null
            : _ReadMethod(firstLine);

        _AppendHttpFields(in container, httpData, decoding, firstLineEnd, isResponse, method);
        return 0;
    }

    /// <summary>Builds HTTP detail fields from the message supplied to the executing populator.</summary>
    /// <param name="container">HTTP Details group for the start line, headers and body fields.</param>
    /// <param name="httpData">The original complete HTTP message.</param>
    /// <param name="decoding">The result of admission during parse, including when this is a later lazy read.</param>
    /// <param name="firstLineEnd">Position of the first line ending, already located by the caller.</param>
    /// <param name="isResponse">Whether the first line is an HTTP status line.</param>
    /// <param name="method">The recognized HTTP method for a request, which can be shared with its field.</param>
    private void _AppendHttpFields(
        in MutField container, ReadOnlyMemory<byte> httpData, BodyDecoding decoding, int firstLineEnd, bool isResponse,
            string? method)
    {
        ReadOnlySpan<byte> span = httpData.Span;
        ReadOnlySpan<byte> firstLine = span[..firstLineEnd];

        // Parse and append first line fields
        if (isResponse)
        {
            _ParseStatusLine(in container, firstLine);
        }
        else
        {
            _ParseRequestLine(in container, firstLine, method);
        }

        // Move past the first line + CRLF
        int offset = _SkipPastCrLf(span, firstLineEnd);

        // Parse headers. The walk, its limits, and its end-of-headers test must match the eager dispatch scan.
        string? contentType = null;
        long contentLength = -1;

        int headerCount = 0;
        _HeaderStep step;
        while ((step = _NextHeaderStep(span, ref offset, headerCount, out ReadOnlySpan<byte> headerLine)) == _HeaderStep
            .Line)
        {
            _ParseHeaderLine(in container, headerLine, ref contentType, ref contentLength);
            headerCount++;
        }

        // A fixed limit ended the walk: say so instead of silently showing the rest of the header block as payload.
        if (step == _HeaderStep.TooManyHeaders)
        {
            string limitText = string.Create(
                CultureInfo.InvariantCulture,
                $"More than {_MaxHeaders} header lines; header parsing stopped, the remaining lines are shown as payload");
            container.Append(_HeaderLimitFieldId, FieldValue.NewString(limitText));
        }
        else if (step == _HeaderStep.LineTooLong)
        {
            string limitText = string.Create(
                CultureInfo.InvariantCulture,
                $"A header line is longer than {_MaxLineLength} bytes; header parsing stopped, the remaining lines are shown as payload");
            container.Append(_HeaderLimitFieldId, FieldValue.NewString(limitText));
        }

        // Append well-known header fields that are derived from the whole header block (the others, such as Host, are
        // appended while their header line is parsed)
        if (contentType is not null)
        {
            container.Append(_ContentTypeFieldId, FieldValue.NewString(contentType));
        }
        if (contentLength >= 0)
        {
            container.Append(_ContentLengthFieldId, FieldValue.NewU64((ulong)contentLength));
        }

        // Handle payload/body
        if (offset < span.Length)
        {
            ReadOnlyMemory<byte> body = httpData[offset..];

            if (decoding.LimitExceeded)
            {
                ulong effectiveLimit = Math.Min(_MaxDecompressedBytes, (ulong)Array.MaxLength);
                string limitText = string.Create(
                    CultureInfo.InvariantCulture,
                    $"Decompressed body is larger than {effectiveLimit} bytes (setting http.max_decompressed_bytes); not decoded");
                container.Append(_DecompressLimitFieldId, FieldValue.NewString(limitText));
            }

            // Always store raw payload
            container.Append(_PayloadFieldId, FieldValue.NewBytes(body));

            // If body was decoded, store the decoded version
            if (decoding.Decoded)
            {
                container.Append(_DecodedPayloadFieldId, FieldValue.NewBytes(decoding.Bytes));
            }

            // Sub-protocol dispatch (content-type table, JSON/Text fallback and the HTTP
            // Upgrade table) is performed eagerly in Parse() with the real index-carrying
            // context, so dispatched sub-protocols record their index groups during the index
            // phase. The lazy populator only builds the descriptive HTTP field tree.
        }
    }

    /// <summary>
    /// Parses an HTTP request line: METHOD SP URI SP VERSION.
    /// </summary>
    private void _ParseRequestLine(in MutField container, ReadOnlySpan<byte> line, string? method)
    {
        container.Append(_RequestFieldId, FieldValue.NewBool(true));

        // Split by spaces: METHOD URI VERSION
        int firstSpace = method?.Length ?? line.IndexOf((byte)' ');
        if (firstSpace < 0)
        {
            return;
        }

        method ??= Encoding.ASCII.GetString(line[..firstSpace]);
        container.Append(_RequestMethodFieldId, FieldValue.NewString(method));

        ReadOnlySpan<byte> rest = line[(firstSpace + 1)..];
        int secondSpace = rest.IndexOf((byte)' ');
        if (secondSpace < 0)
        {
            // Just URI, no version
            string uri = Encoding.ASCII.GetString(rest);
            container.Append(_RequestUriFieldId, FieldValue.NewString(uri));
            return;
        }

        string requestUri = Encoding.ASCII.GetString(rest[..secondSpace]);
        container.Append(_RequestUriFieldId, FieldValue.NewString(requestUri));

        string version = _ReadVersion(rest[(secondSpace + 1)..].Trim(" \t"u8));
        container.Append(_RequestVersionFieldId, FieldValue.NewString(version));
    }

    /// <summary>
    /// Parses an HTTP status line: VERSION SP STATUS SP REASON and appends the response fields.
    /// </summary>
    private void _ParseStatusLine(in MutField container, ReadOnlySpan<byte> line)
    {
        container.Append(_ResponseFieldId, FieldValue.NewBool(true));

        // Split: HTTP/1.1 200 OK
        int firstSpace = line.IndexOf((byte)' ');
        if (firstSpace < 0)
        {
            return;
        }

        string version = _ReadVersion(line[..firstSpace]);
        container.Append(_ResponseVersionFieldId, FieldValue.NewString(version));

        ReadOnlySpan<byte> rest = line[(firstSpace + 1)..];
        int secondSpace = rest.IndexOf((byte)' ');

        if (secondSpace < 0)
        {
            // Status code only, no reason phrase
            if (_TryParseStatusCode(rest, out ushort code))
            {
                container.Append(_ResponseCodeFieldId, FieldValue.NewU64(code));
            }
            return;
        }

        if (_TryParseStatusCode(rest[..secondSpace], out ushort statusCode))
        {
            container.Append(_ResponseCodeFieldId, FieldValue.NewU64(statusCode));
        }

        string phrase = Encoding.ASCII.GetString(rest[(secondSpace + 1)..]);
        container.Append(_ResponsePhraseFieldId, FieldValue.NewString(phrase));
    }

    /// <summary>
    /// Parses a single HTTP header line and appends it to the field tree.
    /// Also extracts well-known header values.
    /// </summary>
    private void _ParseHeaderLine(
        in MutField container,
        ReadOnlySpan<byte> line,
        ref string? contentType,
        ref long contentLength)
    {
        if (!Http1MessageDetector.SplitHeader(line, out ReadOnlySpan<byte> wireName, out ReadOnlySpan<byte> valueSpan))
        {
            return;
        }
        string? knownName = _KnownHeaderName(wireName);
        string name = knownName is not null && System.Text.Ascii.Equals(wireName, knownName.AsSpan())
            ? knownName
            : Encoding.ASCII.GetString(wireName);
        string value = knownName == "Content-Type"
            ? _ReadContentType(valueSpan)
            : Encoding.ASCII.GetString(valueSpan);

        // Append header container with display text "Name: Value"
        MutField headerField = container.AppendWithCustomText(
            _HeaderFieldId, FieldValue.None, name, ": ", value);
        headerField.Append(_HeaderNameFieldId, FieldValue.NewString(name));
        headerField.Append(_HeaderValueFieldId, FieldValue.NewString(value));

        // The raw name above keeps its wire spelling. These typed fields use case-insensitive header semantics.
        switch (knownName)
        {
            case "Content-Type":
                contentType = value;
                break;
            case "Content-Length":
                if (_TryParseContentLength(valueSpan, out long len))
                {
                    contentLength = len;
                }
                break;
            case "Host":
                container.Append(_HostFieldId, FieldValue.NewString(value));
                break;
            case "User-Agent":
                container.Append(_UserAgentFieldId, FieldValue.NewString(value));
                break;
            case "Transfer-Encoding":
                container.Append(_TransferEncodingFieldId, FieldValue.NewString(value));
                break;
            case "Content-Encoding":
                container.Append(_ContentEncodingFieldId, FieldValue.NewString(value));
                break;
            case "Upgrade":
                container.Append(_UpgradeFieldId, FieldValue.NewString(value));
                break;
            case "Connection":
                container.Append(_ConnectionFieldId, FieldValue.NewString(value));
                break;
        }
    }

    /// <summary>
    /// Selects the built-in body decoder once. A registered media-type parser always gets the first opportunity to
    /// consume the body.
    /// </summary>
    private ProtocolId _GetBodyFallback(string? baseType)
    {
        if (baseType is not null)
        {
            if (baseType.Equals("application/json", StringComparison.OrdinalIgnoreCase))
            {
                return _JsonProtocolId;
            }
            if (baseType.StartsWith("text/", StringComparison.OrdinalIgnoreCase))
            {
                return _TextProtocolId;
            }
        }
        return ProtocolId.Invalid;
    }

    /// <summary>
    /// Finds the end of the current line (position of CR or LF).
    /// Returns -1 if no line ending is found.
    /// </summary>
    /// <remarks>
    /// Unlike the stream detector, this stops at the first CR or LF, so a bare CR also ends a line. The detector and
    /// this
    /// parser agree on every well-formed message; they can differ on a message with a bare CR.
    /// </remarks>
    private static int _FindLineEnd(ReadOnlySpan<byte> data) => data.IndexOfAny((byte)'\r', (byte)'\n');

    /// <summary>
    /// Advances past CRLF or LF at the given position.
    /// </summary>
    private static int _SkipPastCrLf(ReadOnlySpan<byte> data, int pos)
    {
        if (pos < data.Length && data[pos] == (byte)'\r')
        {
            pos++;
        }
        if (pos < data.Length && data[pos] == (byte)'\n')
        {
            pos++;
        }
        return pos;
    }

    /// <summary>
    /// Reads a recognized HTTP method followed by a space. The field can reuse the recognized token directly.
    /// </summary>
    private static string? _ReadMethod(ReadOnlySpan<byte> line)
    {
        int space = line.IndexOfAny((byte)' ', (byte)'\t');
        if (space < 0)
        {
            return null;
        }
        ReadOnlySpan<byte> method = line[..space];
        return space switch
        {
            3 when method.SequenceEqual("GET"u8) => "GET",
            3 when method.SequenceEqual("PUT"u8) => "PUT",
            4 when method.SequenceEqual("POST"u8) => "POST",
            4 when method.SequenceEqual("HEAD"u8) => "HEAD",
            5 when method.SequenceEqual("PATCH"u8) => "PATCH",
            5 when method.SequenceEqual("TRACE"u8) => "TRACE",
            6 when method.SequenceEqual("DELETE"u8) => "DELETE",
            7 when method.SequenceEqual("OPTIONS"u8) => "OPTIONS",
            7 when method.SequenceEqual("CONNECT"u8) => "CONNECT",
            _ when Http1MessageDetector.IsMethodToken(method) && line.Length - space > 8 && line[^8..].StartsWith("HTTP/1."u8)
                => Encoding.ASCII.GetString(method),
            _ => null
        };
    }

    /// <summary>Reuses common version tokens and preserves any other spelling in the packet.</summary>
    private static string _ReadVersion(ReadOnlySpan<byte> version)
    {
        if (version.SequenceEqual("HTTP/1.1"u8))
        {
            return "HTTP/1.1";
        }
        if (version.SequenceEqual("HTTP/1.0"u8))
        {
            return "HTTP/1.0";
        }
        return Encoding.ASCII.GetString(version);
    }

    /// <summary>
    /// Parses an ASCII status code from the given span.
    /// </summary>
    /// <param name="data">The status code text (normally exactly three digits).</param>
    /// <param name="code">The parsed code, or 0 on failure.</param>
    /// <returns>
    /// <see langword="true"/> when the text is a valid code: three digits starting with 1-5 (the fast path), or 1 to 5
    /// digits with a value up to 65535 (a non-standard code such as "20" or "1000"). Longer tokens and non-digits fail.
    /// </returns>
    private static bool _TryParseStatusCode(ReadOnlySpan<byte> data, out ushort code)
    {
        code = 0;
        if (data.Length != 3)
        {
            // A non-standard code such as "20" or "1000": digits only, at most 5 of them (the longest ushort, "65535").
            // A
            // longer token is rejected as a whole; cutting it to its first 5 digits would show a code that is not on
            // the
            // wire. Parsed by hand, so there is no buffer and no sign or blank handling that a text parser would add.
            if (data.Length == 0 || data.Length > 5)
            {
                return false;
            }

            int value = 0;
            foreach (byte digit in data)
            {
                if (digit < (byte)'0' || digit > (byte)'9')
                {
                    return false;
                }

                value = (value * 10) + (digit - '0');
            }

            if (value > ushort.MaxValue)
            {
                return false;
            }

            code = (ushort)value;
            return true;
        }

        // Fast path for exactly 3 digits: the standard case, parsed without going through ushort.TryParse.
        // The first digit is limited to 1-5 (the status code classes of RFC 7231).
        if (data[0] >= (byte)'1' && data[0] <= (byte)'5' &&
            data[1] >= (byte)'0' && data[1] <= (byte)'9' &&
            data[2] >= (byte)'0' && data[2] <= (byte)'9')
        {
            code = (ushort)((data[0] - '0') * 100 + (data[1] - '0') * 10 + (data[2] - '0'));
            return true;
        }

        return false;
    }

    /// <summary>
    /// Extracts the base content type without parameters.
    /// E.g., "application/json; charset=utf-8" → "application/json".
    /// </summary>
    private static string _ExtractBaseContentType(string contentType)
    {
        int semicolonPos = contentType.IndexOf(';', StringComparison.Ordinal);
        if (semicolonPos >= 0)
        {
            return contentType[..semicolonPos].Trim();
        }
        return contentType.Trim();
    }

    /// <summary>
    /// Dechunks an HTTP chunked transfer-encoded body.
    /// Format: {hex-size}\r\n{data}\r\n ... 0\r\n\r\n
    /// Returns null if the data does not look like valid chunked encoding.
    /// </summary>
    /// <param name="body">The bytes after the header block.</param>
    /// <returns>
    /// The concatenated chunk data (an empty memory for a body of only the terminal chunk), or <see langword="null"/>
    /// when the structure is invalid (including a body cut off inside a chunk) or the decoded size exceeds 16 MiB.
    /// A body that ends cleanly after a complete chunk, without the terminal chunk, is decoded as far as it goes.
    /// A null result makes the caller show the raw body.
    /// </returns>
    /// <remarks>
    /// Limit: the decoded size is capped at 16 MiB. Threat: memory exhaustion by a chunked body that is decoded into
    /// a second copy. Constant, not configurable; secure by default (fixed). A body above the cap is reported as
    /// "not decoded" (null), never truncated. Trailers after the terminal chunk are ignored.
    /// </remarks>
    internal static ReadOnlyMemory<byte>? DechunkBody(ReadOnlyMemory<byte> body)
    {
        ReadOnlySpan<byte> span = body.Span;

        // Pre-scan to compute total decoded size and validate structure.
        // This avoids resizing during the copy pass. The second pass relies on this validation: every chunk
        // that it copies was already checked to lie completely inside the body.
        int scanPos = 0;
        long totalSize = 0;
        while (scanPos < span.Length)
        {
            // Find end of chunk-size line
            int lineEnd = span[scanPos..].IndexOf("\r\n"u8);
            if (lineEnd < 0)
            {
                return null; // Malformed — no CRLF after chunk size
            }

            ReadOnlySpan<byte> sizeLine = span.Slice(scanPos, lineEnd);

            // Strip optional chunk-extension (;ext=value)
            int semiPos = sizeLine.IndexOf((byte)';');
            if (semiPos >= 0)
            {
                sizeLine = sizeLine[..semiPos];
            }

            // Parse hex chunk size
            if (!_TryParseHexChunkSize(sizeLine, out int chunkSize))
            {
                return null; // Not valid hex
            }

            scanPos += lineEnd + 2; // past size line + CRLF

            if (chunkSize == 0)
            {
                break; // Terminal chunk
            }

            totalSize += chunkSize;

            // Guard against unreasonable decoded sizes (16 MB limit)
            if (totalSize > 16 * 1024 * 1024)
            {
                return null;
            }

            scanPos += chunkSize;

            // Expect CRLF after chunk data
            if (scanPos + 2 > span.Length || span[scanPos] != (byte)'\r' || span[scanPos + 1] != (byte)'\n')
            {
                return null;
            }
            scanPos += 2;
        }

        if (totalSize == 0)
        {
            return ReadOnlyMemory<byte>.Empty;
        }

        // Second pass: copy chunk data into result buffer. The array is not zeroed first because every byte that is
        // returned is written by the copy below: the result is cut to writePos, so uninitialized tail bytes (if the
        // loop stopped early) are never exposed.
        byte[] result = GC.AllocateUninitializedArray<byte>((int)totalSize);
        int writePos = 0;
        int readPos = 0;
        while (readPos < span.Length)
        {
            int lineEnd = span[readPos..].IndexOf("\r\n"u8);
            if (lineEnd < 0)
            {
                break;
            }

            ReadOnlySpan<byte> sizeLine = span.Slice(readPos, lineEnd);
            int semiPos = sizeLine.IndexOf((byte)';');
            if (semiPos >= 0)
            {
                sizeLine = sizeLine[..semiPos];
            }

            if (!_TryParseHexChunkSize(sizeLine, out int chunkSize) || chunkSize == 0)
            {
                break;
            }

            readPos += lineEnd + 2;
            span.Slice(readPos, chunkSize).CopyTo(result.AsSpan(writePos));
            writePos += chunkSize;
            readPos += chunkSize + 2; // data + CRLF
        }

        return result.AsMemory(0, writePos);
    }

    /// <summary>
    /// Parses a hexadecimal chunk size from ASCII bytes.
    /// </summary>
    /// <param name="hex">The size text of a chunk-size line (without extensions). Spaces and tabs anywhere in it are
    /// skipped.</param>
    /// <param name="size">The parsed size, or 0 on failure.</param>
    /// <returns>
    /// <see langword="true"/> when the text has 1 to 8 characters, all hex digits or blanks, and the value fits an
    /// <see cref="int"/> (at most 0x7FFFFFFF).
    /// </returns>
    /// <remarks>
    /// The length limit counts blanks as well. A value above <see cref="int.MaxValue"/> is rejected: wrapping it to a
    /// negative size would make the callers slice with a negative length.
    /// </remarks>
    private static bool _TryParseHexChunkSize(ReadOnlySpan<byte> hex, out int size)
    {
        size = 0;
        if (hex.Length == 0 || hex.Length > 8) // max 8 hex digits (32-bit)
        {
            return false;
        }

        foreach (byte b in hex)
        {
            int digit;
            if (b >= (byte)'0' && b <= (byte)'9')
            {
                digit = b - '0';
            }
            else if (b >= (byte)'a' && b <= (byte)'f')
            {
                digit = b - 'a' + 10;
            }
            else if (b >= (byte)'A' && b <= (byte)'F')
            {
                digit = b - 'A' + 10;
            }
            else if (b == (byte)' ' || b == (byte)'\t')
            {
                continue; // Tolerate leading/trailing whitespace
            }
            else
            {
                return false;
            }

            // Reject before shifting: eight digits can reach 0xFFFFFFFF, which does not fit the int result. Written
            // without
            // performing the overflowing operation.
            if (size > (int.MaxValue - digit) / 16)
            {
                size = 0;
                return false;
            }

            size = (size << 4) | digit;
        }
        return true;
    }

    /// <summary>
    /// Parses a Content-Length header value: optional blanks around a non-negative whole number.
    /// </summary>
    /// <param name="value">The header value after the colon (leading blanks may already be removed).</param>
    /// <param name="length">The parsed length, or 0 on failure.</param>
    /// <returns><see langword="true"/> when the whole value (blanks aside) is a non-negative number that fits a
    /// <see cref="long"/>.</returns>
    /// <remarks>
    /// One definition for the eager scan and the populator. Surrounding spaces and tabs (the optional whitespace of
    /// RFC 9110 section 5.6.3) are ignored; any other trailing byte makes the value invalid, never partially accepted.
    /// </remarks>
    private static bool _TryParseContentLength(ReadOnlySpan<byte> value, out long length)
    {
        ReadOnlySpan<byte> trimmed = value.Trim(" \t"u8);
        if (Utf8Parser.TryParse(trimmed, out length, out int consumed)
            && consumed == trimmed.Length
            && length >= 0)
        {
            return true;
        }

        length = 0;
        return false;
    }

    /// <summary>One step of the shared header walk (see <see cref="_NextHeaderStep"/>).</summary>
    private enum _HeaderStep
    {
        /// <summary>A header line was read.</summary>
        Line,

        /// <summary>The empty line (or the end of the data) ended the header block.</summary>
        End,

        /// <summary>The next line has no line ending in the data.</summary>
        Unterminated,

        /// <summary>A further header would exceed <see cref="_MaxHeaders"/>.</summary>
        TooManyHeaders,

        /// <summary>The next header line is longer than <see cref="_MaxLineLength"/>.</summary>
        LineTooLong
    }

    /// <summary>
    /// Reads the next header line of the block. The eager scan and the populator both walk the headers through this one
    /// method, so they stop at exactly the same line.
    /// </summary>
    /// <param name="span">The whole message.</param>
    /// <param name="offset">The position of the next header line; advanced past the line (or past the empty line that
    /// ends the block).</param>
    /// <param name="headerCount">How many header lines were read so far.</param>
    /// <param name="line">The header line without its line ending, for <see cref="_HeaderStep.Line"/>.</param>
    /// <returns>What was found at <paramref name="offset"/>; <paramref name="offset"/> is unchanged for the limit and
    /// unterminated results.</returns>
    private static _HeaderStep _NextHeaderStep(ReadOnlySpan<byte> span, ref int offset, int headerCount,
        out ReadOnlySpan<byte> line)
    {
        line = default;
        if (offset >= span.Length)
        {
            return _HeaderStep.End;
        }

        // An empty line marks the end of the headers. It is checked before the count limit, so a block of exactly
        // _MaxHeaders headers still ends cleanly instead of leaving its empty line to be shown as body.
        if (offset < span.Length - 1 && span[offset] == (byte)'\r' && span[offset + 1] == (byte)'\n')
        {
            offset += 2;
            return _HeaderStep.End;
        }

        if (span[offset] == (byte)'\n')
        {
            offset += 1;
            return _HeaderStep.End;
        }

        if (headerCount >= _MaxHeaders)
        {
            return _HeaderStep.TooManyHeaders;
        }

        int lineEnd = _FindLineEnd(span[offset..]);
        if (lineEnd < 0)
        {
            return _HeaderStep.Unterminated;
        }

        if (lineEnd > _MaxLineLength)
        {
            return _HeaderStep.LineTooLong;
        }

        line = span.Slice(offset, lineEnd);
        offset = _SkipPastCrLf(span, offset + lineEnd);
        return _HeaderStep.Line;
    }

    /// <summary>
    /// Final body bytes, whether a representation was decoded, whether inflation reached
    /// <c>http.max_decompressed_bytes</c>,
    /// and whether binding was refused by the packet's derived-byte budget.
    /// </summary>
    /// <param name="Bytes">Decoded or raw body bytes.</param>
    /// <param name="Decoded">Whether dechunking or decompression produced a decoded body.</param>
    /// <param name="LimitExceeded">Whether decompression stopped at <c>http.max_decompressed_bytes</c>.</param>
    /// <param name="Refused">Whether packet buffer binding refused the decoded bytes.</param>
    private readonly record struct BodyDecoding(ReadOnlyMemory<byte> Bytes, bool Decoded, bool LimitExceeded,
        bool Refused = false);

    /// <summary>Removes the transfer coding first, then the content coding. A failed inflation preserves successful
    /// dechunking.</summary>
    private BodyDecoding _DecodeBody(ReadOnlyMemory<byte> body, bool chunked, string? encoding)
    {
        ReadOnlyMemory<byte>? dechunked = chunked ? DechunkBody(body) : null;
        ReadOnlyMemory<byte> bytes = dechunked.GetValueOrDefault(body);
        if (encoding is null)
        {
            return new BodyDecoding(bytes, dechunked.HasValue, false);
        }
        DecompressionStatus status = _DecompressBody(bytes, encoding, out ReadOnlyMemory<byte> inflated);
        return status == DecompressionStatus.Succeeded
            ? new BodyDecoding(inflated, true, false)
            : new BodyDecoding(bytes, dechunked.HasValue, status == DecompressionStatus.LimitExceeded);
    }

    /// <summary>
    /// Decompresses an HTTP body based on Content-Encoding.
    /// Supports gzip, deflate, and br (Brotli).
    /// </summary>
    /// <param name="body">The (dechunked) compressed body.</param>
    /// <param name="encoding">The Content-Encoding value; a single coding, matched case-insensitively. A list such as
    /// "gzip, br" is unsupported.</param>
    /// <param name="decompressed">The decompressed bytes on success; empty otherwise.</param>
    /// <returns>
    /// <see cref="DecompressionStatus.Succeeded"/>; <see cref="DecompressionStatus.LimitExceeded"/> when the
    /// decompressed
    /// size is above <c>http.max_decompressed_bytes</c> (inflating stopped there, nothing is truncated or returned);
    /// <see cref="DecompressionStatus.Failed"/> for an empty body, an unsupported coding or corrupt data.
    /// </returns>
    /// <remarks>
    /// Security: the decompressed size is bounded by the setting (see <see cref="_MaxDecompressedBytes"/> for the full
    /// limit
    /// record) and inflated through a bounded read buffer, so a decompression bomb costs at most the limit. A decoder
    /// reads an
    /// array-backed input in place. Dispatch and later display share the admitted result, including a lazy HTTP
    /// display.
    /// </remarks>
    private DecompressionStatus _DecompressBody(ReadOnlyMemory<byte> body, string encoding,
        out ReadOnlyMemory<byte> decompressed)
    {
        decompressed = default;
        if (body.Length == 0)
        {
            return DecompressionStatus.Failed;
        }

        // Normalize encoding for comparison (use uppercase per CA1308)
        string normalizedEncoding = encoding.Trim().ToUpperInvariant();
        if (normalizedEncoding is not ("GZIP" or "DEFLATE" or "BR"))
        {
            return DecompressionStatus.Failed;
        }

        // The stream wrappers read from a stream, not a memory. Read the packet memory in place when it is array backed
        // (always, for captured frames); the copy is only the fallback for other memory kinds.
        byte[] array;
        int start;
        int count;
        if (MemoryMarshal.TryGetArray(body, out ArraySegment<byte> segment) && segment.Array is not null)
        {
            array = segment.Array;
            start = segment.Offset;
            count = segment.Count;
        }
        else
        {
            array = body.ToArray();
            start = 0;
            count = array.Length;
        }

        using IO.MemoryStream input = new(array, start, count, writable: false);
        using IO.Stream decompressor = normalizedEncoding switch
        {
            "GZIP" => new GZipStream(input, CompressionMode.Decompress, leaveOpen: true),
            "DEFLATE" => new DeflateStream(input, CompressionMode.Decompress, leaveOpen: true),
            _ => new BrotliStream(input, CompressionMode.Decompress, leaveOpen: true)
        };

        return BoundedDecompressor.TryDecompress(decompressor, _MaxDecompressedBytes, out decompressed);
    }
    #endregion
}
