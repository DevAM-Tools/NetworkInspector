# Frame Builder

The frame builder (`NetworkInspector.FrameBuilder`) lets a frame author build synthetic network and bus frames: valid
frames for positive tests and deliberately malformed frames for negative tests. A **frame author** is a developer or a
test that calls the library. A **stack** is the ordered list of layers of one frame, outermost first; a **prepared
stack** is one the author composes once and builds many frames from. A **derived field** is a header field whose value
follows from the rest of the frame: a length, a checksum or CRC, a next-protocol value, a protected identifier, a DLC.
A frame "decodes cleanly" when the Network Inspector protocol parsers read it without a problem mark and the
**reference dissector** (the external packet dissector the frame builder tests already run as a contained child
process) reads it without a malformed mark.

### Every builder

- **REQ-FRAME-REJECT-UNFIT** — The frame builder shall reject a value that its wire field cannot hold (a length, count, identifier, or bit field beyond the field's width or the protocol's range) with an error that names the field, and shall never shorten, mask, or wrap such a value.
  - **Done when:** A frame author passes a DNS label of 64 bytes, a CAN identifier of 0x800 without the extended flag, and a PDU length of 300 into a 1-byte length field; each call fails with an error that names the field; no frame is built.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-DETERMINISTIC** — The frame builder shall exhibit identical frame bytes for identical inputs on every supported operating system and processor, and no byte that neither the frame author nor the protocol determined.
  - **Done when:** A frame author builds a CAN FD frame with 3 data bytes, a padded Ethernet frame, and a float signal message twice in one process after filling the stack with garbage in between; both runs give identical bytes, every padding byte is zero, and the bytes equal stored expected bytes on x64 and ARM64.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

### Prepared stacks and single frames

- **REQ-FRAME-SINGLE** — The frame builder shall build exactly one frame from a prepared stack and a payload, either into a caller buffer or as a new byte array, with every header, payload, and trailer byte included.
  - **Done when:** A frame author prepares Ethernet, IPv4, UDP with an Ethernet FCS trailer, builds one frame with a 10-byte payload in one call, receives header bytes plus 10 plus 4 bytes, and the frame decodes cleanly with a valid FCS.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-SINGLE-TOO-SMALL** — The frame builder shall not write a frame into a caller buffer that is too small or above the stack's frame bound; it shall report which of the two applies and shall not write outside the given buffer.
  - **Done when:** A frame author passes a buffer one byte short and gets the "destination too small" result; with a payload above the bound gets the "payload too large" result; no exception is thrown.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-MAX-SIZE** — The frame builder shall report the largest frame a stack can produce, trailer included, only when a layer of the stack bounds it, and shall report "unbounded" otherwise.
  - **Done when:** A frame author asks an Ethernet, ARP stack for its largest frame and is told it is unbounded; asks an Ethernet, IPv4 stack with a 1500-byte MTU and an FCS trailer and gets 1518.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-HANDLE** — The frame builder shall let a frame author keep a prepared stack in a field, pass it to a method, and hold stacks of different layer composition in one collection, without naming the stack's layer types.
  - **Done when:** A frame author stores an Ethernet-UDP, an Ethernet-TCP, and a CAN stack in one list, builds one frame from each in a loop, and all three decode cleanly.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-ZERO-ALLOC** — The frame builder shall exhibit zero heap allocations per built frame on a prepared typed stack after the first frame, for single frames, fragment sequences, and stateful sessions.
  - **Done when:** A frame author builds 1000 frames from a prepared typed stack after one warm-up frame and the runtime allocation counter of the thread does not change.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-SHARED-STACK** — A prepared stateless stack shall build correct frames when several threads use it at the same time.
  - **Done when:** A frame author builds 10 000 frames from one prepared stack on 8 threads at once with per-thread payloads; every frame equals the frame built for the same payload on one thread.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

### Stateful sessions

- **REQ-FRAME-SESSION-TRAILER** — A stateful session shall emit frames with a trailer such as the Ethernet FCS.
  - **Done when:** A frame author opens a session over Ethernet, IPv4 with automatic identification, UDP with an FCS trailer, emits three frames, and each decodes cleanly with a valid FCS and increasing IPv4 identification.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-TCP-CARRIER** — A TCP connection shall run over a carrier stack that holds stateful layers and a trailer.
  - **Done when:** A frame author opens a TCP connection over Ethernet, IPv4 with automatic identification, and an FCS trailer, runs handshake, one data exchange, and close; every segment decodes cleanly, IPv4 identifications increase, and every FCS is valid.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-LAYER-STATE** — Each stateful layer of a stack shall keep its own state, separate from every other layer of the same stack, also from a layer of the same kind; a frame author's own stateful layer shall get state of its own.
  - **Done when:** A frame author builds an outer IPv4 with automatic identification starting at 100 around an inner IPv4 with automatic identification starting at 5000, emits three frames, and sees outer 100, 101, 102 and inner 5000, 5001, 5002; a custom stateful layer counts its own frames from 0.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

### Header fields and malformed frames

- **REQ-FRAME-FIELD-SET** — The frame builder shall let a frame author choose every header field that the Network Inspector parsers read for Ethernet, VLAN, IPv4, IPv6 and its extension headers, UDP, TCP, DHCPv4, and SOME/IP, with the protocol's standard value as the default.
  - **Done when:** A frame author sets IPv4 DSCP 46 and ECN 1, the IPv4 reserved flag, IPv6 traffic class 0xB8 and flow label 0x12345, a VLAN tag with TPID 0x88A8, TCP NS flag and reserved bits, a DHCPv4 client hardware address, and IPv6 destination options; the parsers show each chosen value; a stack built without choices still has the standard values.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-DERIVED-PIN** — The frame builder shall let a frame author fix any derived field (a length, a checksum, a CRC, a protected identifier, a DLC, a next-protocol value) to an explicit value, and shall compute it from the frame when the author does not fix it.
  - **Done when:** A frame author builds IPv4 with total length 20 over a 30-byte payload and header checksum 0xBEEF, and UDP with length 4; the parser reports the length mismatch and the bad checksum; the same stack without fixed values decodes cleanly.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-LONE-FRAGMENT** — The frame builder shall build one IPv4 or IPv6 fragment with a chosen fragment offset and more-fragments flag as a single frame.
  - **Done when:** A frame author builds an IPv4 frame with offset 185 units and more-fragments set, and an IPv6 frame with a fragment header at offset 0 with more-fragments set; the parsers report each as a fragment with those values.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-ETH-LENGTH** — An Ethernet header over an LLC header without SNAP shall carry the IEEE 802.3 length of its content, and the frame author may pad a frame with FCS to the 60-byte minimum.
  - **Done when:** A frame author builds Ethernet, LLC with a 20-byte payload and padding on; the type/length field holds 23, the frame is 64 bytes with FCS, and it decodes cleanly.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

### Bus frames

- **REQ-FRAME-BUS-CARRY** — CAN, CAN FD, CAN XL, LIN, and FlexRay frames shall carry an inner signal message or PDU transport layer built in the same stack, with the bus length field computed from the inner content.
  - **Done when:** A frame author stacks a signal message on CAN, a PDU transport layer on CAN FD, SOME/IP on CAN XL, a signal message on LIN, and a PDU transport layer on FlexRay; each frame decodes cleanly down to the inner layer.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-BUS-OVERSIZE** — The frame builder shall not build a bus frame whose inner content exceeds the bus's data maximum (8 bytes CAN and LIN, 64 bytes CAN FD, 2048 bytes CAN XL, 254 bytes or an odd length on FlexRay); it shall report the cause and shall never shorten the content.
  - **Done when:** A frame author stacks a 9-byte signal message on CAN and a 3-byte payload on FlexRay; each build reports "payload too large" or "invalid layer state", no exception is thrown, and no frame is emitted.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-BUS-CHECKS** — The frame builder shall compute the LIN protected identifier, the LIN classic or enhanced checksum, and the FlexRay header CRC when the frame author does not fix them.
  - **Done when:** A frame author builds LIN frame identifier 0x3C with enhanced checksum and a FlexRay frame with identifier 0x123 and 8 data bytes without fixed values; the parsers report a valid protected identifier, checksum, and header CRC.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-BUS-KINDS** — The frame builder shall build CAN remote requests with a chosen DLC, CAN error frames, CAN XL frames with remote request substitution, priority, and virtual CAN identifier, LIN event-triggered frames, and FlexRay symbol frames.
  - **Done when:** A frame author builds each listed kind; the parsers report the kind and every chosen value.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

### Decoding and rebuilding

- **REQ-FRAME-NO-CORE** — The frame builder shall exhibit no dependency on any Network Inspector package except the value types package.
  - **Done when:** The reference check of the frame builder assembly lists only the value types package among Network Inspector assemblies.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-DECODE** — The frame builder shall read a wire frame of a named link type into its layer values and its innermost payload, for every layer the frame builder can build, without changing the input bytes.
  - **Done when:** A frame author reads an Ethernet, VLAN, IPv4, UDP frame and a CAN frame; the result lists the layers in wire order with their field values and the payload bytes; the input bytes are unchanged.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-DECODE-REJECT** — The frame builder shall reject a truncated or inconsistent wire frame with a result that names the layer and the cause, shall not throw, and shall not read outside the input.
  - **Done when:** A frame author reads an IPv4 frame cut inside its header, one whose header length is 3 words, and one whose total length exceeds the input; each result names IPv4 and the cause, and no exception is thrown.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-DECODE-BOUNDS** — When reading, the frame builder shall reject a frame with more than 32 layers and a DNS name whose compression pointer does not point strictly backward, naming the layer and the cause, with fixed bounds that need no setting ([decision](../../docs/decisions/framebuilder-decode-bounds.md)).
  - **Done when:** A frame author reads a frame of 33 nested IPv6-in-IPv6 layers and a DNS response whose name pointer points to itself; each result names the layer and the cause; no exception is thrown and the read ends.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-DECODE-UNKNOWN** — When reading reaches a protocol the frame builder cannot build, the frame builder shall stop there and return the layers read so far and the remaining bytes as payload.
  - **Done when:** A frame author reads an Ethernet frame with EtherType 0x88B5 and an IPv4 frame with protocol 253; the results hold Ethernet, and Ethernet and IPv4, each with the rest as payload; rebuilding each gives the same bytes.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-REBUILD** — The frame builder shall build a new frame from read layer values, changed field values, an added or removed layer, and a changed payload, computing every derived field anew; it shall split the result into fragments when it no longer fits the MTU; it shall never change the frame it read.
  - **Done when:** A frame author reads a 1500-byte IPv4 UDP frame, swaps the addresses, inserts a VLAN tag, adds one payload byte, and builds anew; the result is two IPv4 fragments that decode cleanly with the new addresses, the VLAN tag, valid checksums, and valid FCS; the original bytes are unchanged.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-REBUILD-PIN** — The frame builder shall offer a read mode that keeps the wire values of derived fields, so a rebuilt frame repeats them even when they are wrong.
  - **Done when:** A frame author reads an IPv4 frame with a bad header checksum in that mode and rebuilds it; the new frame carries the same bad checksum; in the default mode the rebuilt checksum is valid.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

### HTTP/1, JSON, text, and TCP streams

- **REQ-FRAME-HTTP1** — The frame builder shall build HTTP/1.0 and HTTP/1.1 requests and responses with a body framed by Content-Length or chunked transfer coding, and a body compressed with gzip, deflate, or Brotli.
  - **Done when:** A frame author builds a POST request with a gzip JSON body and a chunked 200 response with a text body over TCP; the parsers show method, target, status, headers, the decompressed body, and the inner JSON and text.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-HTTP1-INJECT** — The frame builder shall reject an HTTP/1 method, target, version, header name, or header value that contains a line break or a character the HTTP grammar forbids there, naming the part.
  - **Done when:** A frame author passes a header value with CR LF and a method with a space; each call fails with an error that names the part; no message is built.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-WS-UPGRADE** — The frame builder shall build the WebSocket upgrade request and its 101 response on one TCP connection, followed by WebSocket frames on the same connection.
  - **Done when:** A frame author runs upgrade request, 101 response, and two text frames on one TCP connection; the parsers show HTTP for the first two messages and WebSocket for the frames.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-JSON-TEXT** — The frame builder shall build UTF-8 JSON documents and UTF-8 text with chosen line endings as payload layers.
  - **Done when:** A frame author builds a JSON object over UDP and three text lines with LF endings over TCP; the parsers show the JSON members and the three lines.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-TCP-STREAM** — TLS records, HTTP/2 frames, DNS messages with their two-byte length prefix, SOME/IP messages, HTTP/1 messages, JSON, and text shall stream over a TCP connection across segment boundaries.
  - **Done when:** A frame author writes each kind on a TCP connection with an MSS of 100 bytes and a message larger than the MSS; the parsers reassemble each message across the segments.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

### ICMP

- **REQ-FRAME-ICMPV6-ERRORS** — The frame builder shall build ICMPv6 destination unreachable, packet too big, time exceeded, parameter problem, and redirect messages, each with a quoted inner packet built in the same stack.
  - **Done when:** A frame author builds each type with a quoted IPv6, UDP packet; the parsers show type, code, the type-specific field, and the quoted packet's layers; checksums are valid.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-MLD** — The frame builder shall build MLDv1 query, report, and done messages, and MLDv2 queries and reports with source lists and multicast address records.
  - **Done when:** A frame author builds each message, an MLDv2 query with two sources, and an MLDv2 report with two records; the parsers show every field.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-NDP-OPTIONS** — The frame builder shall build every NDP option the Network Inspector parser reads and attach them to the four NDP messages and to redirects, and shall set the router preference and the home agent and proxy flags of a router advertisement.
  - **Done when:** A frame author attaches each option type once to a router advertisement with preference high and both flags; the parser shows each option and flag.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-ICMPV4-TYPES** — The frame builder shall build ICMPv4 parameter problem, timestamp request and reply, address mask request and reply, router advertisement and solicitation, and the RFC 4884 length of destination unreachable and time exceeded, with a quoted inner packet built in the same stack.
  - **Done when:** A frame author builds each type; the parsers show every field and the quoted packet's layers.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

### SOME/IP

- **REQ-FRAME-SOMEIP-SD** — The frame builder shall build SOME/IP service discovery messages with service and eventgroup entries and endpoint, multicast, SD endpoint, configuration, and load-balancing options, with the option references of each entry computed.
  - **Done when:** A frame author builds an offer with an IPv4 endpoint option and a subscribe with an IPv6 multicast option; the parser shows each entry with its resolved options.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-SOMEIP-E2E** — The frame builder shall protect a SOME/IP payload with AUTOSAR E2E profiles 04, 44, and 08, compute the CRC unless the frame author fixes it, and count the E2E counter per frame in a session.
  - **Done when:** A frame author builds one message per profile and one per profile with a fixed wrong CRC; the parser reports the CRC valid for the first three and invalid for the others; a session of three frames shows counters 0, 1, 2.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-SOMEIP-PAYLOAD** — The frame builder shall encode structured SOME/IP payloads: primitives in either byte order, strings in UTF-8 and UTF-16 with BOM, terminator, and length prefix, fixed and dynamic arrays, structs with a length field, unions, and TLV members.
  - **Done when:** A frame author encodes one value of each kind against a payload profile; the parser decodes each value equal to the input.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

### Link and network sub-protocols

- **REQ-FRAME-ARP-VARIANTS** — The frame builder shall build RARP and InARP messages, ARP with any hardware and protocol address lengths, and ATMARP messages.
  - **Done when:** A frame author builds an RARP request, an InARP reply, an ARP with 8-byte hardware addresses, and an ATMARP request with ATM number and subaddress; the parser shows every field.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-IP-OPTIONS** — The frame builder shall build each IPv4 option and each IPv6 hop-by-hop and destination option that the Network Inspector parsers read, padding the option area to its alignment.
  - **Done when:** A frame author builds IPv4 with router alert, record route, and timestamp options and IPv6 with router alert, jumbo payload, and PadN; the parsers show each option.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-SRV6** — The frame builder shall build an IPv6 segment routing header with a segment list and TLVs, using the final segment for the upper-layer checksum.
  - **Done when:** A frame author builds an SRH with three segments and segments-left 2 over UDP; the parser shows the segments and a valid UDP checksum.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-IPSEC** — The frame builder shall build IP authentication headers and encapsulating security payload headers over IPv4 and IPv6.
  - **Done when:** A frame author builds AH over IPv4 with a 12-byte ICV and ESP over IPv6; the parsers show SPI, sequence number, and lengths.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

### DHCP and DNS

- **REQ-FRAME-DHCP-OPTIONS** — The frame builder shall build each DHCPv4 and DHCPv6 option the Network Inspector parsers name, from typed values.
  - **Done when:** A frame author builds a DHCPv4 offer and a DHCPv6 reply with each named option; the parsers show each option with its typed value.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-DHCPV6-RELAY** — The frame builder shall build DHCPv6 relay-forward and relay-reply messages that carry a nested DHCPv6 message.
  - **Done when:** A frame author builds a relay-forward around a solicit; the parser shows hop count, link and peer address, and the nested solicit.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-DNS-SECTIONS** — The frame builder shall build DNS messages with several questions and answer, authority, and additional records, and with name compression on request.
  - **Done when:** A frame author builds a response with two questions, one record per section, and compression on; the parser shows each record and resolves each compressed name.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-DNS-RECORDS** — The frame builder shall build the EDNS0 OPT record and the record data of A, AAAA, CNAME, NS, PTR, SOA, MX, SRV, SVCB, HTTPS, DS, RRSIG, NSEC, and DNSKEY.
  - **Done when:** A frame author builds one record of each type and an OPT record with DNSSEC OK; the parser shows each record's fields.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

### TLS, DTLS, HTTP/2, WebSocket

- **REQ-FRAME-TLS-HANDSHAKE** — The frame builder shall build TLS ServerHello and Certificate handshake messages and the supported groups, signature algorithms, key share, and server supported-versions extensions.
  - **Done when:** A frame author builds a TLS 1.3 ServerHello with key share and supported versions and a TLS 1.2 Certificate with two certificates; the parser shows every field.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-DTLS-RECORDS** — The frame builder shall build fragmented DTLS handshake messages and DTLS records with a connection identifier.
  - **Done when:** A frame author builds a ClientHello in two fragments and one CID record; the parser reassembles the handshake and shows the connection identifier.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-HTTP2-FRAMES** — The frame builder shall build the HTTP/2 connection preface, padded DATA and HEADERS frames, and PRIORITY, PUSH_PROMISE, and CONTINUATION frames.
  - **Done when:** A frame author builds the preface and one frame of each kind on one TCP connection; the parser shows each frame with its fields and padding.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-HPACK** — The frame builder shall encode HTTP/2 header fields as indexed, literal, and Huffman-coded HPACK representations.
  - **Done when:** A frame author encodes a header list with one of each representation; the parser decodes the same header list.
  - **State:** active · **Met:** ⬜
  - **Proof:** test

- **REQ-FRAME-WS-CLOSE-DEFLATE** — The frame builder shall build WebSocket close payloads with status code and reason, and messages compressed with permessage-deflate.
  - **Done when:** A frame author builds a close frame with 1001 and "bye" and a compressed text message; the parser shows the status and reason and the decompressed text.
  - **State:** active · **Met:** ⬜
  - **Proof:** test
