// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Protocols;

/// <summary>Deployment limits for TCP framing. Wire-format bounds stay with their detectors.</summary>
internal static class StreamProtocolLimits
{
    /// <summary>HTTP/1 messages include the header block and body.</summary>
    internal static LimitDefinition HttpMessage { get; } = _Message("http.maxStreamPduSize", "HTTP/1", 16 << 20);

    /// <summary>Outstanding HTTP/1 bytes per connection direction.</summary>
    internal static LimitDefinition HttpBuffer { get; } = _Buffer("http.maxStreamBufferSize", "HTTP/1", 16 << 20);

    /// <summary>One TLS framing unit can comprise several records of the same handshake.</summary>
    internal static LimitDefinition TlsMessage { get; } = _Message("tls.maxStreamPduSize", "TLS", 2 << 20);

    /// <summary>Outstanding TLS bytes per connection direction.</summary>
    internal static LimitDefinition TlsBuffer { get; } = _Buffer("tls.maxStreamBufferSize", "TLS", 4 << 20);

    /// <summary>Default HTTP/2 retention fits one maximum-size frame including its nine-byte header.</summary>
    internal static LimitDefinition Http2Buffer { get; } = _Buffer(
        "http2.maxStreamBufferSize", "HTTP/2", Http2FrameHeader.Size + Http2FrameDetector.AbsoluteMaxFrameSize);

    internal static LimitDefinition Http2Headers { get; } = new(
        "http2.maxPendingHeaderBlock", LimitUnits.Bytes, 262144, 1024, 67108864, new LimitTexts(
            "Maximum pending HPACK block", "Bytes retained while awaiting END_HEADERS in one direction.",
            "Continuation frames may accumulate across many TCP segments.", "A discarded block is reported on the completing packet.",
            "At 1 KiB a 2 KiB fragmented block is dropped.", "At 64 MiB larger blocks can be decoded.",
            "Pending blocks may grow to the maximum supported array size."));

    /// <summary>The registered protocol limits, in deterministic registration order.</summary>
    internal static ReadOnlySpan<LimitDefinition> All => _Definitions;

    private static readonly LimitDefinition[] _Definitions = [HttpMessage, HttpBuffer, TlsMessage, TlsBuffer,
        Http2Buffer, Http2Headers];

    /// <summary>Declares the per-message protection for one protocol.</summary>
    private static LimitDefinition _Message(string key, string protocol, int defaultSize) =>
        new(key, LimitUnits.Bytes, defaultSize, 1024, 1L << 30, new LimitTexts(
            string.Concat("Largest ", protocol, " stream message"),
            string.Concat("Maximum bytes of one complete ", protocol, " message reconstructed from TCP."),
            "An announced length can cause a connection to accumulate data while it waits for the rest of a message.",
            "A complete oversized unit is reported before its payload is copied or passed to the application parser.",
            "At 64 KiB, a 100 KiB message exceeds this policy.",
            "At 64 MiB, larger messages may be reconstructed if they fit the stream buffer.",
            "The protocol imposes no message-size policy. The global override and the buffer budget still apply."));

    /// <summary>Declares the retention protection for one protocol and connection direction.</summary>
    private static LimitDefinition _Buffer(string key, string protocol, int defaultSize) =>
        new(key, LimitUnits.Bytes, defaultSize, 4096, 1L << 30, new LimitTexts(
            string.Concat("Largest ", protocol, " stream buffer"),
            string.Concat("Maximum bytes one direction of a TCP connection retains while waiting for ", protocol, " data."),
            "Missing segments and incomplete units can keep arriving data in memory.",
            "A stalled direction releases its bounded buffer and records the loss.",
            "At 64 KiB, an incomplete 100 KiB message can exhaust the buffer.",
            "At 64 MiB, each active direction may retain up to 64 MiB of captured data.",
            "The protocol imposes no retention budget. A global override and the host's address space still apply."));
}
