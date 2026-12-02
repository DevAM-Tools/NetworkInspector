# State

Status: building
Position: frame-handle · Stage 3 — starts after the Closing Review of the defect batch (reviews/review_framebuilder_2.md Track A); earlier: REQ-APP-STOP-SIGNAL Met waits for the owner's Ctrl+C demo
Gates: spec, release
Builder: none — gemini 4 neon not available here
Run: slice
Queue:
- ⬜ frame-handle — REQ-FRAME-REJECT-UNFIT, REQ-FRAME-DETERMINISTIC, REQ-FRAME-SINGLE, REQ-FRAME-SINGLE-TOO-SMALL, REQ-FRAME-MAX-SIZE, REQ-FRAME-HANDLE, REQ-FRAME-ZERO-ALLOC, REQ-FRAME-SHARED-STACK
- ⬜ stateful-sessions — REQ-FRAME-SESSION-TRAILER, REQ-FRAME-TCP-CARRIER, REQ-FRAME-LAYER-STATE — depends on frame-handle
- ⬜ header-fields — REQ-FRAME-FIELD-SET, REQ-FRAME-DERIVED-PIN, REQ-FRAME-LONE-FRAGMENT, REQ-FRAME-ETH-LENGTH — depends on frame-handle
- ⬜ bus-frames — REQ-FRAME-BUS-CARRY, REQ-FRAME-BUS-OVERSIZE, REQ-FRAME-BUS-CHECKS, REQ-FRAME-BUS-KINDS — depends on header-fields
- ⬜ decode-rebuild — REQ-FRAME-NO-CORE, REQ-FRAME-DECODE, REQ-FRAME-DECODE-REJECT, REQ-FRAME-DECODE-BOUNDS, REQ-FRAME-DECODE-UNKNOWN, REQ-FRAME-REBUILD, REQ-FRAME-REBUILD-PIN — depends on header-fields, bus-frames
- ⬜ http1-streams — REQ-FRAME-HTTP1, REQ-FRAME-HTTP1-INJECT, REQ-FRAME-WS-UPGRADE, REQ-FRAME-JSON-TEXT, REQ-FRAME-TCP-STREAM — depends on stateful-sessions
- ⬜ icmp — REQ-FRAME-ICMPV6-ERRORS, REQ-FRAME-MLD, REQ-FRAME-NDP-OPTIONS, REQ-FRAME-ICMPV4-TYPES — depends on frame-handle
- ⬜ someip — REQ-FRAME-SOMEIP-SD, REQ-FRAME-SOMEIP-E2E, REQ-FRAME-SOMEIP-PAYLOAD — depends on stateful-sessions
- ⬜ link-network — REQ-FRAME-ARP-VARIANTS, REQ-FRAME-IP-OPTIONS, REQ-FRAME-SRV6, REQ-FRAME-IPSEC — depends on header-fields
- ⬜ dhcp-dns — REQ-FRAME-DHCP-OPTIONS, REQ-FRAME-DHCPV6-RELAY, REQ-FRAME-DNS-SECTIONS, REQ-FRAME-DNS-RECORDS — depends on frame-handle
- ⬜ tls-http2-ws — REQ-FRAME-TLS-HANDSHAKE, REQ-FRAME-DTLS-RECORDS, REQ-FRAME-HTTP2-FRAMES, REQ-FRAME-HPACK, REQ-FRAME-WS-CLOSE-DEFLATE — depends on http1-streams
Batch: slices 0 · production lines 0 · since last Gate B
Last dream: 3343fe8 (touched, 2026-11-30, live-cli-stop-any-stdout: app, live, cli) · full: none
