# Frame Builder tests

Every card decodes its frames with the Network Inspector protocol parsers; cards marked "reference dissector" also run
the existing contained reference-dissector check of the frame builder tests.

### TEST-FRAME-REJECT-UNFIT

- **Proves:** REQ-FRAME-REJECT-UNFIT
- **Class:** boundary
- **Layer:** unit
- **Content:** For every fixed-width field a builder takes from the author, the largest fitting value builds and the next value fails with an error that names the field; no frame is emitted. Catches masking, wrapping, and truncation.
- **State:** active · **Status:** ⬜

### TEST-FRAME-DETERMINISTIC

- **Proves:** REQ-FRAME-DETERMINISTIC
- **Class:** boundary
- **Layer:** unit
- **Content:** Build a CAN FD frame with 3 data bytes, a padded Ethernet frame, and a float signal message; fill a large stack-allocated buffer with 0xAA between two builds; both builds equal stored expected bytes, and every padding byte is zero. The stored bytes are the same on every platform the test matrix runs.
- **State:** active · **Status:** ⬜

### TEST-FRAME-SHARED-STACK

- **Proves:** REQ-FRAME-SHARED-STACK
- **Class:** concurrency
- **Layer:** unit
- **Content:** One prepared Ethernet, IPv4, UDP stack; 8 threads build 1250 frames each with a payload holding the thread and frame number; each frame equals the single-thread result for its payload.
- **State:** active · **Status:** ⬜

### TEST-FRAME-DECODE-BOUNDS

- **Proves:** REQ-FRAME-DECODE-BOUNDS
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** Read 32 nested IPv6-in-IPv6 layers (accepted) and 33 (rejected naming depth); read DNS responses whose name pointer points to itself, forward, and backward into a loop-free chain; self and forward are rejected naming the name, the backward chain decodes. No call throws and each call returns.
- **State:** active · **Status:** ⬜

### TEST-FRAME-DECODE-UNKNOWN

- **Proves:** REQ-FRAME-DECODE-UNKNOWN
- **Class:** absence
- **Layer:** unit
- **Content:** Ethernet with EtherType 0x88B5 and IPv4 with protocol 253: the result lists the readable layers and the rest as payload; a rebuild in pinning mode gives the original bytes.
- **State:** active · **Status:** ⬜

### TEST-FRAME-SINGLE

- **Proves:** REQ-FRAME-SINGLE
- **Class:** happy
- **Layer:** integration
- **Content:** Prepare Ethernet, IPv4, UDP with an FCS trailer. Build one frame with a 10-byte payload into a new byte array and into a caller buffer of the exact size. Both results are identical, have header size plus 14 bytes, and decode cleanly with a valid FCS (reference dissector). An empty payload builds a frame of header size plus 4 bytes. Catches a missing trailer in the single-frame size.
- **State:** active · **Status:** ⬜

### TEST-FRAME-SINGLE-TOO-SMALL

- **Proves:** REQ-FRAME-SINGLE-TOO-SMALL
- **Class:** error
- **Layer:** unit
- **Content:** Build into a buffer one byte shorter than the frame: the result is "destination too small" and the guard bytes after a sliced buffer stay unchanged. Build an MTU-bounded stack with a payload one byte above the bound: the result is "payload too large". No call throws.
- **State:** active · **Status:** ⬜

### TEST-FRAME-MAX-SIZE

- **Proves:** REQ-FRAME-MAX-SIZE
- **Class:** boundary
- **Layer:** unit
- **Content:** Ethernet, ARP reports unbounded. Ethernet, IPv4 with MTU 1500 and FCS reports 1518, and a frame of exactly that size builds while one byte more fails. Catches a bound that omits the trailer.
- **State:** active · **Status:** ⬜

### TEST-FRAME-HANDLE

- **Proves:** REQ-FRAME-HANDLE
- **Class:** collection
- **Layer:** unit
- **Content:** Put an Ethernet-UDP, an Ethernet-TCP, and a CAN stack as non-generic handles in one list, build one frame each through the handle, and compare the bytes with the same frames built through the typed stacks.
- **State:** active · **Status:** ⬜

### TEST-FRAME-ZERO-ALLOC

- **Proves:** REQ-FRAME-ZERO-ALLOC
- **Class:** boundary
- **Layer:** unit
- **Content:** After one warm-up frame, build 1000 single frames, iterate a 4-fragment sequence 100 times, and emit 100 session packets on prepared typed stacks; the thread allocation counter is unchanged for each.
- **State:** active · **Status:** ⬜

### TEST-FRAME-SESSION-TRAILER

- **Proves:** REQ-FRAME-SESSION-TRAILER
- **Class:** happy
- **Layer:** integration
- **Content:** Session over Ethernet, IPv4 with automatic identification starting at 7, UDP, FCS. Three frames have identifications 7, 8, 9 and a valid FCS each (reference dissector).
- **State:** active · **Status:** ⬜

### TEST-FRAME-TCP-CARRIER

- **Proves:** REQ-FRAME-TCP-CARRIER
- **Class:** happy
- **Layer:** integration
- **Content:** TCP connection over Ethernet, IPv4 with automatic identification, FCS: handshake, one request and response, close. Every segment decodes cleanly, identifications increase by one per frame, every FCS is valid.
- **State:** active · **Status:** ⬜

### TEST-FRAME-LAYER-STATE

- **Proves:** REQ-FRAME-LAYER-STATE
- **Class:** happy
- **Layer:** unit
- **Content:** Outer IPv4 with automatic identification from 100 around inner IPv4 from 5000: three frames show outer 100, 101, 102 and inner 5000, 5001, 5002. A custom stateful layer writes its own frame counter 0, 1, 2. Catches two layers of one kind sharing a counter.
- **State:** active · **Status:** ⬜

### TEST-FRAME-FIELD-SET

- **Proves:** REQ-FRAME-FIELD-SET
- **Class:** happy
- **Layer:** integration
- **Content:** Build the field choices of the requirement's Done-when; each parser field shows the chosen value. Build the same stacks without choices; the fields hold the standard values (IPv4 TOS 0, TPID 0x8100, magic cookie 0x63825363).
- **State:** active · **Status:** ⬜

### TEST-FRAME-DERIVED-PIN

- **Proves:** REQ-FRAME-DERIVED-PIN
- **Class:** error
- **Layer:** integration
- **Content:** Fix IPv4 total length 20 over a 30-byte payload, header checksum 0xBEEF, UDP length 4, TCP data offset 4, and SOME/IP length 0; the parsers report each mismatch. The same stacks without fixed values decode cleanly with computed values.
- **State:** active · **Status:** ⬜

### TEST-FRAME-LONE-FRAGMENT

- **Proves:** REQ-FRAME-LONE-FRAGMENT
- **Class:** boundary
- **Layer:** integration
- **Content:** IPv4 fragment at offset 185 units with more-fragments, IPv4 last fragment at offset 8191 units, and IPv6 fragment header at offset 0 with more-fragments; the parsers report fragment state and offsets.
- **State:** active · **Status:** ⬜

### TEST-FRAME-ETH-LENGTH

- **Proves:** REQ-FRAME-ETH-LENGTH
- **Class:** boundary
- **Layer:** integration
- **Content:** Ethernet, LLC with a 20-byte payload and padding on: length field 23, frame 64 bytes with FCS, decodes cleanly (reference dissector). Padding off: frame keeps its natural size.
- **State:** active · **Status:** ⬜

### TEST-FRAME-BUS-CARRY

- **Proves:** REQ-FRAME-BUS-CARRY
- **Class:** happy
- **Layer:** integration
- **Content:** The five stacks of the requirement's Done-when; each decodes down to the inner layer, and each bus length field equals the inner byte count (CAN DLC, CAN FD length, CAN XL data length, LIN data length, FlexRay length words).
- **State:** active · **Status:** ⬜

### TEST-FRAME-BUS-OVERSIZE

- **Proves:** REQ-FRAME-BUS-OVERSIZE
- **Class:** boundary
- **Layer:** unit
- **Content:** For each bus: inner content at the maximum builds; one byte more reports the cause and emits nothing. FlexRay with an odd length reports invalid layer state. No call throws.
- **State:** active · **Status:** ⬜

### TEST-FRAME-BUS-CHECKS

- **Proves:** REQ-FRAME-BUS-CHECKS
- **Class:** happy
- **Layer:** integration
- **Content:** LIN identifier 0x3C with classic and with enhanced checksum, FlexRay identifier 0x123 with 8 data bytes: the parsers report valid protected identifier, checksum, and header CRC. Fixed wrong values make each parser report the error.
- **State:** active · **Status:** ⬜

### TEST-FRAME-BUS-KINDS

- **Proves:** REQ-FRAME-BUS-KINDS
- **Class:** happy
- **Layer:** integration
- **Content:** CAN remote request with DLC 8 and no data, CAN error frame, CAN XL with RRS, priority 0x123, VCID 7, LIN event-triggered frame, FlexRay symbol frame: the parsers report each kind and value.
- **State:** active · **Status:** ⬜

### TEST-FRAME-NO-CORE

- **Proves:** REQ-FRAME-NO-CORE
- **Class:** absence
- **Layer:** unit
- **Content:** The referenced assemblies of the frame builder assembly contain no NetworkInspector assembly other than the value types package.
- **State:** active · **Status:** ⬜

### TEST-FRAME-DECODE

- **Proves:** REQ-FRAME-DECODE
- **Class:** happy
- **Layer:** unit
- **Content:** For every buildable layer kind, build a frame, read it back, and compare each read field with the built value; the payload equals the built payload; the input bytes equal a copy taken before reading.
- **State:** active · **Status:** ⬜

### TEST-FRAME-DECODE-REJECT

- **Proves:** REQ-FRAME-DECODE-REJECT
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** For every layer kind, read every truncation of a valid frame and frames with inconsistent length fields; each result names the layer and the cause, no call throws, and reads stay inside the input (input given as a slice of a larger buffer with guard bytes that are never part of a read value).
- **State:** active · **Status:** ⬜

### TEST-FRAME-REBUILD

- **Proves:** REQ-FRAME-REBUILD
- **Class:** happy
- **Layer:** integration
- **Content:** The requirement's Done-when: read, swap addresses, insert VLAN, add one byte, rebuild; two fragments decode cleanly with new addresses, the VLAN tag, valid checksums and FCS (reference dissector); the original bytes are unchanged. Removing the VLAN tag again gives a frame equal to a fresh build.
- **State:** active · **Status:** ⬜

### TEST-FRAME-REBUILD-PIN

- **Proves:** REQ-FRAME-REBUILD-PIN
- **Class:** error
- **Layer:** unit
- **Content:** Read an IPv4 frame with header checksum 0xBEEF in pinning mode and rebuild: checksum 0xBEEF. Default mode: the rebuilt checksum is valid.
- **State:** active · **Status:** ⬜

### TEST-FRAME-HTTP1

- **Proves:** REQ-FRAME-HTTP1
- **Class:** happy
- **Layer:** integration
- **Content:** POST request with gzip JSON body and Content-Length; 200 response, chunked, deflate text body; 200 response with Brotli body: the parser shows method, target, status, headers, decompressed bodies, and the inner JSON and text.
- **State:** active · **Status:** ⬜

### TEST-FRAME-HTTP1-INJECT

- **Proves:** REQ-FRAME-HTTP1-INJECT
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** CR LF in a header value, LF in the target, a space in the method, a colon in a header name, and a bad version each fail with an error naming the part; no message is built.
- **State:** active · **Status:** ⬜

### TEST-FRAME-WS-UPGRADE

- **Proves:** REQ-FRAME-WS-UPGRADE
- **Class:** happy
- **Layer:** integration
- **Content:** Upgrade request, 101 response with the accept value derived from the key, and two text frames on one TCP connection; the parser shows HTTP for the first two and WebSocket for the frames.
- **State:** active · **Status:** ⬜

### TEST-FRAME-JSON-TEXT

- **Proves:** REQ-FRAME-JSON-TEXT
- **Class:** happy
- **Layer:** integration
- **Content:** A JSON object with a string, a number, and an array over UDP, and three text lines with LF and with CR LF endings over TCP; the parsers show the members and the lines.
- **State:** active · **Status:** ⬜

### TEST-FRAME-TCP-STREAM

- **Proves:** REQ-FRAME-TCP-STREAM
- **Class:** boundary
- **Layer:** integration
- **Content:** Each stream kind of the requirement on a TCP connection with MSS 100 and a 250-byte message; the parsers reassemble each message; the DNS message carries its two-byte length prefix.
- **State:** active · **Status:** ⬜

### TEST-FRAME-ICMPV6-ERRORS

- **Proves:** REQ-FRAME-ICMPV6-ERRORS
- **Class:** happy
- **Layer:** integration
- **Content:** Each of the five types with a quoted IPv6, UDP packet; the parser shows type, code, MTU or pointer or target and destination, the quoted layers, and a valid checksum (reference dissector).
- **State:** active · **Status:** ⬜

### TEST-FRAME-MLD

- **Proves:** REQ-FRAME-MLD
- **Class:** happy
- **Layer:** integration
- **Content:** MLDv1 query, report, done; MLDv2 query with two sources and S flag; MLDv2 report with two records of different record types: the parser shows every field.
- **State:** active · **Status:** ⬜

### TEST-FRAME-NDP-OPTIONS

- **Proves:** REQ-FRAME-NDP-OPTIONS
- **Class:** collection
- **Layer:** integration
- **Content:** A router advertisement with every option type once, preference high, home agent and proxy flags; the parser shows each option and flag. An option body that is not 8-byte aligned is padded.
- **State:** active · **Status:** ⬜

### TEST-FRAME-ICMPV4-TYPES

- **Proves:** REQ-FRAME-ICMPV4-TYPES
- **Class:** happy
- **Layer:** integration
- **Content:** Each listed ICMPv4 type, and destination unreachable and time exceeded with an RFC 4884 length and a quoted IPv4, UDP packet; the parser shows every field.
- **State:** active · **Status:** ⬜

### TEST-FRAME-SOMEIP-SD

- **Proves:** REQ-FRAME-SOMEIP-SD
- **Class:** happy
- **Layer:** integration
- **Content:** Offer with IPv4 endpoint, subscribe with IPv6 multicast, and one entry that shares an option with another; the parser resolves each entry's options.
- **State:** active · **Status:** ⬜

### TEST-FRAME-SOMEIP-E2E

- **Proves:** REQ-FRAME-SOMEIP-E2E
- **Class:** error
- **Layer:** integration
- **Content:** One message per profile 04, 44, 08 with computed CRC (valid), one per profile with a fixed wrong CRC (invalid), one over SOME/IP-TP (valid), and a session of three frames with counters 0, 1, 2.
- **State:** active · **Status:** ⬜

### TEST-FRAME-SOMEIP-PAYLOAD

- **Proves:** REQ-FRAME-SOMEIP-PAYLOAD
- **Class:** happy
- **Layer:** integration
- **Content:** One value of each listed kind encoded and decoded through a payload profile; each decoded value equals the input.
- **State:** active · **Status:** ⬜

### TEST-FRAME-ARP-VARIANTS

- **Proves:** REQ-FRAME-ARP-VARIANTS
- **Class:** happy
- **Layer:** integration
- **Content:** RARP request, InARP reply, ARP with 8-byte hardware addresses, ATMARP request with number and subaddress; the parser shows every field.
- **State:** active · **Status:** ⬜

### TEST-FRAME-IP-OPTIONS

- **Proves:** REQ-FRAME-IP-OPTIONS
- **Class:** happy
- **Layer:** integration
- **Content:** IPv4 with router alert, record route, timestamp; IPv6 hop-by-hop with router alert and jumbo payload and a destination option area padded with PadN; the parsers show each option; an option area beyond 40 bytes for IPv4 is rejected.
- **State:** active · **Status:** ⬜

### TEST-FRAME-SRV6

- **Proves:** REQ-FRAME-SRV6
- **Class:** happy
- **Layer:** integration
- **Content:** SRH with three segments, segments-left 2, one TLV, over UDP; the parser shows the segments and a valid UDP checksum computed against the final segment.
- **State:** active · **Status:** ⬜

### TEST-FRAME-IPSEC

- **Proves:** REQ-FRAME-IPSEC
- **Class:** happy
- **Layer:** integration
- **Content:** AH over IPv4 with a 12-byte ICV and ESP over IPv6; the parsers show SPI, sequence number, and lengths.
- **State:** active · **Status:** ⬜

### TEST-FRAME-DHCP-OPTIONS

- **Proves:** REQ-FRAME-DHCP-OPTIONS
- **Class:** happy
- **Layer:** integration
- **Content:** DHCPv4 offer and DHCPv6 reply with each named option; the parsers show the typed values. A DHCPv4 option value above 255 bytes is rejected.
- **State:** active · **Status:** ⬜

### TEST-FRAME-DHCPV6-RELAY

- **Proves:** REQ-FRAME-DHCPV6-RELAY
- **Class:** happy
- **Layer:** integration
- **Content:** Relay-forward around a solicit and relay-reply around an advertise; the parser shows hop count, addresses, and the nested message.
- **State:** active · **Status:** ⬜

### TEST-FRAME-DNS-SECTIONS

- **Proves:** REQ-FRAME-DNS-SECTIONS
- **Class:** happy
- **Layer:** integration
- **Content:** Response with two questions, one record per section, compression on: the parser resolves every compressed name; the same message with compression off is longer and decodes to the same records.
- **State:** active · **Status:** ⬜

### TEST-FRAME-DNS-RECORDS

- **Proves:** REQ-FRAME-DNS-RECORDS
- **Class:** collection
- **Layer:** integration
- **Content:** One record of each listed type and an OPT record with DNSSEC OK and UDP size 1232; the parser shows each record's fields.
- **State:** active · **Status:** ⬜

### TEST-FRAME-TLS-HANDSHAKE

- **Proves:** REQ-FRAME-TLS-HANDSHAKE
- **Class:** happy
- **Layer:** integration
- **Content:** TLS 1.3 ServerHello with key share and supported versions, ClientHello with supported groups, signature algorithms, and key share, TLS 1.2 Certificate with two certificates; the parser shows every field.
- **State:** active · **Status:** ⬜

### TEST-FRAME-DTLS-RECORDS

- **Proves:** REQ-FRAME-DTLS-RECORDS
- **Class:** happy
- **Layer:** integration
- **Content:** ClientHello in two fragments and one CID record; the parser reassembles the handshake and shows the CID.
- **State:** active · **Status:** ⬜

### TEST-FRAME-HTTP2-FRAMES

- **Proves:** REQ-FRAME-HTTP2-FRAMES
- **Class:** happy
- **Layer:** integration
- **Content:** Preface, padded DATA, padded HEADERS, PRIORITY, PUSH_PROMISE, CONTINUATION on one TCP connection; the parser shows each frame and its padding.
- **State:** active · **Status:** ⬜

### TEST-FRAME-HPACK

- **Proves:** REQ-FRAME-HPACK
- **Class:** happy
- **Layer:** integration
- **Content:** A header list with an indexed field, a literal field, and a Huffman-coded field; the parser decodes the same list. The Huffman output of "www.example.com" equals the RFC 7541 example bytes.
- **State:** active · **Status:** ⬜

### TEST-FRAME-WS-CLOSE-DEFLATE

- **Proves:** REQ-FRAME-WS-CLOSE-DEFLATE
- **Class:** happy
- **Layer:** integration
- **Content:** Close frame with 1001 and "bye"; compressed text message with RSV1 set and the trailing sync bytes removed; the parser shows status, reason, and the decompressed text. A close reason above 123 bytes is rejected.
- **State:** active · **Status:** ⬜
