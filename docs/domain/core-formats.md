<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Domain — Core formats and algorithms

External facts and algorithms referenced by the core library, true independently of any implementation.

## tcpdump link-layer header types

- Capture files (pcap global header and pcapng Interface Description Block) store link-layer header type numbers (`LINKTYPE_*`), not OS-specific `DLT_*` constants (whose numeric values can differ between operating systems for the same link layer). **Source:** [tcpdump Link-Layer Header Types](https://www.tcpdump.org/linktypes.html).
- Unknown numeric values may appear in valid capture files produced by newer tools or private link types (`LINKTYPE_USER0`–`LINKTYPE_USER15`, 147–162).

## LZ4 raw block format

- An LZ4 raw block consists of zero or more sequences without a frame header. Each sequence begins with a 1-byte token whose upper nibble encodes the literal length (`0..15`) and lower nibble encodes `match_length - 4` (`0..15`). **Source:** [LZ4 Block Format Description](https://github.com/lz4/lz4/blob/dev/doc/lz4_Block_format.md).
- A nibble value of `15` is followed by zero or more `0xFF` bytes and one byte `< 255`, each added to the length.
- After the literal bytes, every non-final sequence carries a 16-bit little-endian back-reference offset (`1..65535`; offset `0` is invalid) followed by optional match-length continuation bytes. The minimum match length is 4 bytes.
- A back-reference with `offset < match_length` overlaps itself and repeats the preceding `offset` bytes periodically (run-length expansion).
- The last sequence of a block ends immediately after its literals (no offset or match). The last 5 bytes of an uncompressed block are always literals, and the last match must start at least 12 bytes before the end of input (`MFLIMIT = 12`).
- Maximum single-block input length in the reference specification: `LZ4_MAX_INPUT_SIZE = 0x7E000000` (2,113,929,216 bytes). Worst-case compressed block bound: `input_size + (input_size / 255) + 16`.
- A truncated block ending right after a literal run is syntactically indistinguishable from a complete block; callers must compare the decompressed length against the container's expected uncompressed size.

## xoroshiro128++, SplitMix64, and Lemire bounded range

- **xoroshiro128++** is a non-cryptographic pseudo-random number generator with 128-bit state `(s0, s1)`, period `2^128 - 1`, scrambler `result = rotl(s0 + s1, 17) + s0`, and state transition `t = s1 ^ s0; s0' = rotl(s0, 49) ^ t ^ (t << 21); s1' = rotl(t, 28)`. The all-zero state `(0, 0)` is a fixed point and must never be used. **Source:** Blackman & Vigna (2019), "Scrambled Linear Pseudorandom Number Generators".
- **SplitMix64** advances a 64-bit state by `0x9E3779B97F4A7C15` (`floor(2^64 / phi)`) and applies Stafford's Mix13 finalizer (`z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9; z = (z ^ (z >> 27)) * 0x94D049BB133111EB; z ^ (z >> 31)`), a bijection over 64-bit integers. **Source:** Steele et al. (2014) / David Stafford Mix13.
- **Lemire's nearly-divisionless method** draws an unbiased integer in `[0, range)` from a uniform 64-bit word `x` using the 128-bit product `x * range = (high, low)` and rejecting when `low < range` and `low < (-range) mod range`. **Source:** Daniel Lemire (2019), "Fast Random Integer Generation in an Interval", arXiv:1805.10941.

## IP datagram fragmentation

- **IPv4 fragment identity:** A datagram is uniquely identified by the 4-tuple `(Source IPv4, Destination IPv4, 16-bit Identification, 8-bit Protocol)`. Maximum datagram payload length is `65,535` bytes; fragment offsets count in 8-byte units (at most `8,192` non-overlapping 8-byte fragments). RFC 791 leaves overlap resolution open. **Source:** RFC 791.
- **IPv6 fragment identity:** A datagram is uniquely identified by the 3-tuple `(Source IPv6, Destination IPv6, 32-bit Identification)`; the upper-layer Next Header protocol is not part of the key. **Source:** RFC 8200 § 4.5.
- **IPv6 overlapping fragments:** Any fragment whose byte range overlaps an already-stored fragment at a different offset requires discarding the entire datagram to prevent evasion attacks. **Source:** RFC 5722.
