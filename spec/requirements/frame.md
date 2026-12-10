# Frame Builder

This planned draft specification for `NetworkInspector.FrameBuilder` was retired before implementation so a future
redesign starts from a fresh specification.

## Retired

- **REQ-FRAME-REJECT-UNFIT** — The frame builder shall reject a value that its wire field cannot hold (a length, count, identifier, or bit field beyond the field's width or the protocol's range) with an error that names the field, and shall never shorten, mask, or wrap such a value.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-DETERMINISTIC** — The frame builder shall exhibit identical frame bytes for identical inputs on every supported operating system and processor, and no byte that neither the frame author nor the protocol determined.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-SINGLE** — The frame builder shall build exactly one frame from a prepared stack and a payload, either into a caller buffer or as a new byte array, with every header, payload, and trailer byte included.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-SINGLE-TOO-SMALL** — The frame builder shall not write a frame into a caller buffer that is too small or above the stack's frame bound; it shall report which of the two applies and shall not write outside the given buffer.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-MAX-SIZE** — The frame builder shall report the largest frame a stack can produce, trailer included, only when a layer of the stack bounds it, and shall report "unbounded" otherwise.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-HANDLE** — The frame builder shall let a frame author keep a prepared stack in a field, pass it to a method, and hold stacks of different layer composition in one collection, without naming the stack's layer types.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-ZERO-ALLOC** — The frame builder shall exhibit zero heap allocations per built frame on a prepared typed stack after the first frame, for single frames, fragment sequences, and stateful sessions.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-SHARED-STACK** — A prepared stateless stack shall build correct frames when several threads use it at the same time.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-SESSION-TRAILER** — A stateful session shall emit frames with a trailer such as the Ethernet FCS.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-TCP-CARRIER** — A TCP connection shall run over a carrier stack that holds stateful layers and a trailer.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-LAYER-STATE** — Each stateful layer of a stack shall keep its own state, separate from every other layer of the same stack, also from a layer of the same kind; a frame author's own stateful layer shall get state of its own.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-FIELD-SET** — The frame builder shall let a frame author choose every header field that the Network Inspector parsers read for Ethernet, VLAN, IPv4, IPv6 and its extension headers, UDP, TCP, DHCPv4, and SOME/IP, with the protocol's standard value as the default.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-DERIVED-PIN** — The frame builder shall let a frame author fix any derived field (a length, a checksum, a CRC, a protected identifier, a DLC, a next-protocol value) to an explicit value, and shall compute it from the frame when the author does not fix it.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-LONE-FRAGMENT** — The frame builder shall build one IPv4 or IPv6 fragment with a chosen fragment offset and more-fragments flag as a single frame.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-ETH-LENGTH** — An Ethernet header over an LLC header without SNAP shall carry the IEEE 802.3 length of its content, and the frame author may pad a frame with FCS to the 60-byte minimum.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-BUS-CARRY** — CAN, CAN FD, CAN XL, LIN, and FlexRay frames shall carry an inner signal message or PDU transport layer built in the same stack, with the bus length field computed from the inner content.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-BUS-OVERSIZE** — The frame builder shall not build a bus frame whose inner content exceeds the bus's data maximum (8 bytes CAN and LIN, 64 bytes CAN FD, 2048 bytes CAN XL, 254 bytes or an odd length on FlexRay); it shall report the cause and shall never shorten the content.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-BUS-CHECKS** — The frame builder shall compute the LIN protected identifier, the LIN classic or enhanced checksum, and the FlexRay header CRC when the frame author does not fix them.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-BUS-KINDS** — The frame builder shall build CAN remote requests with a chosen DLC, CAN error frames, CAN XL frames with remote request substitution, priority, and virtual CAN identifier, LIN event-triggered frames, and FlexRay symbol frames.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-NO-CORE** — The frame builder shall exhibit no dependency on any Network Inspector package except the value types package.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-DECODE** — The frame builder shall read a wire frame of a named link type into its layer values and its innermost payload, for every layer the frame builder can build, without changing the input bytes.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-DECODE-REJECT** — The frame builder shall reject a truncated or inconsistent wire frame with a result that names the layer and the cause, shall not throw, and shall not read outside the input.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-DECODE-BOUNDS** — When reading, the frame builder shall reject a frame with more than 32 layers and a DNS name whose compression pointer does not point strictly backward, naming the layer and the cause, with fixed bounds that need no setting ([decision](../../docs/decisions/framebuilder-decode-bounds.md)).
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-DECODE-UNKNOWN** — When reading reaches a protocol the frame builder cannot build, the frame builder shall stop there and return the layers read so far and the remaining bytes as payload.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-REBUILD** — The frame builder shall build a new frame from read layer values, changed field values, an added or removed layer, and a changed payload, computing every derived field anew; it shall split the result into fragments when it no longer fits the MTU; it shall never change the frame it read.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-REBUILD-PIN** — The frame builder shall offer a read mode that keeps the wire values of derived fields, so a rebuilt frame repeats them even when they are wrong.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-HTTP1** — The frame builder shall build HTTP/1.0 and HTTP/1.1 requests and responses with a body framed by Content-Length or chunked transfer coding, and a body compressed with gzip, deflate, or Brotli.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-HTTP1-INJECT** — The frame builder shall reject an HTTP/1 method, target, version, header name, or header value that contains a line break or a character the HTTP grammar forbids there, naming the part.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-WS-UPGRADE** — The frame builder shall build the WebSocket upgrade request and its 101 response on one TCP connection, followed by WebSocket frames on the same connection.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-JSON-TEXT** — The frame builder shall build UTF-8 JSON documents and UTF-8 text with chosen line endings as payload layers.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-TCP-STREAM** — TLS records, HTTP/2 frames, DNS messages with their two-byte length prefix, SOME/IP messages, HTTP/1 messages, JSON, and text shall stream over a TCP connection across segment boundaries.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-ICMPV6-ERRORS** — The frame builder shall build ICMPv6 destination unreachable, packet too big, time exceeded, parameter problem, and redirect messages, each with a quoted inner packet built in the same stack.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-MLD** — The frame builder shall build MLDv1 query, report, and done messages, and MLDv2 queries and reports with source lists and multicast address records.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-NDP-OPTIONS** — The frame builder shall build every NDP option the Network Inspector parser reads and attach them to the four NDP messages and to redirects, and shall set the router preference and the home agent and proxy flags of a router advertisement.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-ICMPV4-TYPES** — The frame builder shall build ICMPv4 parameter problem, timestamp request and reply, address mask request and reply, router advertisement and solicitation, and the RFC 4884 length of destination unreachable and time exceeded, with a quoted inner packet built in the same stack.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-SOMEIP-SD** — The frame builder shall build SOME/IP service discovery messages with service and eventgroup entries and endpoint, multicast, SD endpoint, configuration, and load-balancing options, with the option references of each entry computed.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-SOMEIP-E2E** — The frame builder shall protect a SOME/IP payload with AUTOSAR E2E profiles 04, 44, and 08, compute the CRC unless the frame author fixes it, and count the E2E counter per frame in a session.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-SOMEIP-PAYLOAD** — The frame builder shall encode structured SOME/IP payloads: primitives in either byte order, strings in UTF-8 and UTF-16 with BOM, terminator, and length prefix, fixed and dynamic arrays, structs with a length field, unions, and TLV members.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-ARP-VARIANTS** — The frame builder shall build RARP and InARP messages, ARP with any hardware and protocol address lengths, and ATMARP messages.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-IP-OPTIONS** — The frame builder shall build each IPv4 option and each IPv6 hop-by-hop and destination option that the Network Inspector parsers read, padding the option area to its alignment.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-SRV6** — The frame builder shall build an IPv6 segment routing header with a segment list and TLVs, using the final segment for the upper-layer checksum.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-IPSEC** — The frame builder shall build IP authentication headers and encapsulating security payload headers over IPv4 and IPv6.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-DHCP-OPTIONS** — The frame builder shall build each DHCPv4 and DHCPv6 option the Network Inspector parsers name, from typed values.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-DHCPV6-RELAY** — The frame builder shall build DHCPv6 relay-forward and relay-reply messages that carry a nested DHCPv6 message.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-DNS-SECTIONS** — The frame builder shall build DNS messages with several questions and answer, authority, and additional records, and with name compression on request.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-DNS-RECORDS** — The frame builder shall build the EDNS0 OPT record and the record data of A, AAAA, CNAME, NS, PTR, SOA, MX, SRV, SVCB, HTTPS, DS, RRSIG, NSEC, and DNSKEY.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-TLS-HANDSHAKE** — The frame builder shall build TLS ServerHello and Certificate handshake messages and the supported groups, signature algorithms, key share, and server supported-versions extensions.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-DTLS-RECORDS** — The frame builder shall build fragmented DTLS handshake messages and DTLS records with a connection identifier.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-HTTP2-FRAMES** — The frame builder shall build the HTTP/2 connection preface, padded DATA and HEADERS frames, and PRIORITY, PUSH_PROMISE, and CONTINUATION frames.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-HPACK** — The frame builder shall encode HTTP/2 header fields as indexed, literal, and Huffman-coded HPACK representations.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch

- **REQ-FRAME-WS-CLOSE-DEFLATE** — The frame builder shall build WebSocket close payloads with status code and reason, and messages compressed with permessage-deflate.
  - **State:** retired · **Replaced by:** none · **Why:** unbuilt planned draft retired so a future FrameBuilder redesign starts from scratch
