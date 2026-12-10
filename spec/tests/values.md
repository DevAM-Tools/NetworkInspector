<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Tests — Values

Cards that prove the value types package: the six types, their binary and text forms, parsing, classification, time
arithmetic, and cost. Every card runs in process through the public API (Contained).

### TEST-VALUES-TYPES

- **Proves:** REQ-VALUES-TYPES
- **Class:** boundary
- **Layer:** unit
- **Content:** Each type is created from the widest integer it holds and reads the same integer back: MAC address `0xFFFF_FFFF_FFFF`, EUI-64 and IPv4 at their unsigned maximum, IPv6 and UUID at the 128-bit maximum, the timestamp at the smallest and the largest signed 64-bit nanosecond count. Catches a type that loses bits at its width.
- **State:** active · **Status:** ✅

### TEST-VALUES-INDEPENDENT

- **Proves:** REQ-VALUES-INDEPENDENT
- **Class:** absence
- **Layer:** unit
- **Content:** The test reads the referenced assemblies of `NetworkInspector.Values`. Every name is a .NET runtime assembly or `InvariantStringHelper`; none starts with `NetworkInspector`. Catches a value package that pulls in another package.
- **State:** active · **Status:** ✅

### TEST-VALUES-VALUE-SEMANTICS

- **Proves:** REQ-VALUES-VALUE-SEMANTICS
- **Class:** error
- **Layer:** unit
- **Content:** For each type, two values from integer 1 are equal, have the same hash, and a hash set holds them once; the value of 1 orders before the value of 2 by `CompareTo` and by `<`. Comparing a MAC address through the untyped compare with an IPv4 address raises an argument error. Catches order or equality by anything but the value, and a silent compare of two unrelated types.
- **State:** active · **Status:** ✅

### TEST-VALUES-IMMUTABLE

- **Proves:** REQ-VALUES-IMMUTABLE
- **Class:** concurrency
- **Layer:** unit
- **Content:** Reflection over the six types finds each a value type marked read-only, and every instance field of each read-only (init-only). Catches a later edit that drops `readonly` from a type or adds a writable field.
- **State:** active · **Status:** ✅

### TEST-VALUES-DEFAULT-ZERO

- **Proves:** REQ-VALUES-DEFAULT-ZERO
- **Class:** boundary
- **Layer:** unit
- **Content:** For each type the default value reports zero and the value of integer 1 does not; the default timestamp formats as `1970-01-01T00:00:00.000000000Z`. Catches a type whose default is not all-zero bits, or a zero check that looks at only part of the value.
- **State:** active · **Status:** ✅

### TEST-VALUES-INTEGER-FORM

- **Proves:** REQ-VALUES-INTEGER-FORM
- **Class:** happy
- **Layer:** unit
- **Content:** `0x0A000001` gives `10.0.0.1`; the 128-bit integer `0x20010DB8_00000000_00000000_00000001` gives `2001:DB8::1`; the MAC integer `0x001A2B3C4D5E` writes `0x00` as its first byte and the UUID integer `0x01…` writes `0x01` first; each value reads its integer back unchanged. Catches swapped halves or a little-endian first byte.
- **State:** active · **Status:** ✅

### TEST-VALUES-MAC-WIDTH

- **Proves:** REQ-VALUES-MAC-WIDTH
- **Class:** error
- **Layer:** unit
- **Content:** Creating a MAC address from `0x1_0000_0000_0000` and from `0xFFAA_BB00_1122_3344` raises an out-of-range error; `0xFFFF_FFFF_FFFF` gives the broadcast address. Catches a constructor that silently drops the upper 16 bits.
- **State:** active · **Status:** ✅

### TEST-VALUES-FROM-BYTES

- **Proves:** REQ-VALUES-FROM-BYTES
- **Class:** boundary
- **Layer:** unit
- **Content:** For each type with byte count N (MAC 6, EUI-64 8, IPv4 4, IPv6 16, UUID 16, timestamp 8): N + 1 bytes give the value of the first N in network order; N − 1 bytes give failure and the default value; the throwing variant raises an argument error for N − 1 bytes. Catches reading past the input, a wrong byte order, or a short input accepted.
- **State:** active · **Status:** ✅

### TEST-VALUES-TO-BYTES

- **Proves:** REQ-VALUES-TO-BYTES
- **Class:** boundary
- **Layer:** unit
- **Content:** A timestamp of −1 ns writes eight `0xFF` bytes and reads back as −1 ns. For each type a buffer one byte short reports failure with 0 bytes written and stays unchanged. For the five identifier types the returned array equals the bytes written into a buffer. Catches a partial write on failure or an array that differs from the buffer form.
- **State:** active · **Status:** ✅

### TEST-VALUES-MAC-TEXT

- **Proves:** REQ-VALUES-MAC-TEXT
- **Class:** happy
- **Layer:** unit
- **Content:** `0x001A2B3C4D5E` formats as `00:1A:2B:3C:4D:5E`, 17 characters; the zero address as `00:00:00:00:00:00`. Catches a missing leading zero or a wrong separator.
- **State:** active · **Status:** ✅

### TEST-VALUES-EUI64-TEXT

- **Proves:** REQ-VALUES-EUI64-TEXT
- **Class:** happy
- **Layer:** unit
- **Content:** `0x0011223344556677` formats as `00:11:22:33:44:55:66:77`, 23 characters. Catches a MAC-length text for an EUI-64.
- **State:** active · **Status:** ✅

### TEST-VALUES-IPV4-TEXT

- **Proves:** REQ-VALUES-IPV4-TEXT
- **Class:** boundary
- **Layer:** unit
- **Content:** `0xC0A8010A` formats as `192.168.1.10`, `0` as `0.0.0.0` (7 characters), and `0xFFFFFFFF` as `255.255.255.255` (15 characters). Catches padded octets.
- **State:** active · **Status:** ✅

### TEST-VALUES-IPV6-TEXT

- **Proves:** REQ-VALUES-IPV6-TEXT
- **Class:** happy
- **Layer:** unit
- **Content:** `2001:0db8:0:0:0:0:0:1` formats as `2001:DB8::1`; `1:0:0:2:0:0:0:3` as `1:0:0:2::3` (the longer run); `1:0:0:2:0:0:3:4` as `1::2:0:0:3:4` (the first of equal runs); `1:0:2:3:4:5:6:7` keeps its one zero group as `0`; the IPv4-mapped `::ffff:192.0.2.1` formats as `::FFFF:C000:201`. Catches a wrong run choice, `::` for one group, or a dotted tail.
- **State:** active · **Status:** ✅

### TEST-VALUES-UUID-TEXT

- **Proves:** REQ-VALUES-UUID-TEXT
- **Class:** happy
- **Layer:** unit
- **Content:** The bytes 01 to 10 (hex) format as `01020304-0506-0708-090A-0B0C0D0E0F10`, 36 characters. Catches the mixed-endian GUID layout.
- **State:** active · **Status:** ✅

### TEST-VALUES-TIME-TEXT

- **Proves:** REQ-VALUES-TIME-TEXT
- **Class:** boundary
- **Layer:** unit
- **Content:** 1,700,000,000 s formats as `2023-11-14T22:13:20.000000000Z`, −1 ns as `1969-12-31T23:59:59.999999999Z`, and the largest timestamp as `2262-04-11T23:47:16.854775807Z`, each 30 characters. Catches a lost fraction or a wrong day before 1970.
- **State:** active · **Status:** ✅

### TEST-VALUES-HEX-CASE

- **Proves:** REQ-VALUES-HEX-CASE
- **Class:** happy
- **Layer:** unit
- **Content:** The MAC address `0xABCDEF012345` formats as `AB:CD:EF:01:23:45` by default, with `X`, and with the empty specifier, and as `ab:cd:ef:01:23:45` with the lower-case option and with `x`; `$"{ip6:x}"` for 2001:DB8::1 gives `2001:db8::1`; the EUI-64 and the UUID write lower-case letters with `x`. Catches a type that ignores the case choice.
- **State:** active · **Status:** ✅

### TEST-VALUES-SPECIFIER-REFUSE

- **Proves:** REQ-VALUES-SPECIFIER-REFUSE
- **Class:** error
- **Layer:** unit
- **Content:** `mac.ToString("D")`, `uuid.ToString("N")`, `ip4.ToString("x")`, and a timestamp format with `D` into a 1-character buffer each raise a format error. Catches a specifier that is silently ignored, also when the buffer check would return first.
- **State:** active · **Status:** ✅

### TEST-VALUES-FORMAT-BUFFER

- **Proves:** REQ-VALUES-FORMAT-BUFFER
- **Class:** boundary
- **Layer:** unit
- **Content:** The IPv6 address 2001:DB8::1 (11 characters): its size query says 11; it writes into an 11-character buffer and into 11 UTF-8 bytes; a 10-character buffer and 10 bytes report failure with 0 written and stay unchanged. Catches an off-by-one size or a partial write.
- **Out:** allocation — TEST-VALUES-COST
- **State:** active · **Status:** ✅

### TEST-VALUES-CULTURE

- **Proves:** REQ-VALUES-CULTURE
- **Class:** boundary
- **Layer:** unit
- **Content:** With the thread culture set to `de-DE` and to `ar-SA`, and with each passed as the format provider, each of the six types writes the same text, as characters and as UTF-8, as with the invariant culture and parses that text back to the same value. The test restores the thread culture before it asserts. Catches culture-dependent digits, separators, or calendars.
- **State:** active · **Status:** ✅

### TEST-VALUES-PARSE-ROUNDTRIP

- **Proves:** REQ-VALUES-PARSE-ROUNDTRIP
- **Class:** happy
- **Layer:** unit
- **Content:** For each type, the text of a value parses back to that value: MAC, EUI-64, IPv6, and UUID in upper and lower case, IPv4, and a timestamp before and after 1970. Catches a written form the parser does not read.
- **State:** active · **Status:** ✅

### TEST-VALUES-PARSE-CASE

- **Proves:** REQ-VALUES-PARSE-CASE
- **Class:** happy
- **Layer:** unit
- **Content:** `00:1a:2B:3c:4D:5e` parses as `0x001A2B3C4D5E`; `2023-11-14t22:13:20.000000000z` parses as 1,700,000,000 s. Catches a parser that reads only one letter case.
- **State:** active · **Status:** ✅

### TEST-VALUES-PARSE-SPACE

- **Proves:** REQ-VALUES-PARSE-SPACE
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** ` 10.0.0.1\r\n` parses as 10.0.0.1, and each other type parses its text with a space, tab, CR, or LF around it; `10.0. 0.1`, three spaces, a no-break space before `10.0.0.1`, and a vertical tab before it are refused as IPv4 and IPv6. Catches inner whitespace accepted or a whitespace set wider than the four characters.
- **State:** active · **Status:** ✅

### TEST-VALUES-IPV4-PARSE

- **Proves:** REQ-VALUES-IPV4-PARSE
- **Class:** error
- **Layer:** unit
- **Content:** `0.0.0.0` and `255.255.255.255` parse; `010.0.0.1`, `256.0.0.1`, `-1.0.0.0`, `+1.0.0.0`, `1..2.3`, `1.2.3`, and `1.2.3.4.5` are refused with the default value. Catches an ambiguous leading zero, a sign, an empty octet, or a wrong octet count.
- **State:** active · **Status:** ✅

### TEST-VALUES-IPV6-PARSE

- **Proves:** REQ-VALUES-IPV6-PARSE
- **Class:** error
- **Layer:** unit
- **Content:** `2001:0db8:0000:0000:0000:0000:0000:0001` and `::` parse; `2001:db8::1::2`, `12345::1`, `1:2:3:4:5:6:7:8:9`, `::ffff:192.0.2.1`, and `fe80::1%eth0` are refused with the default value. Catches a second `::`, a long group, too many groups, a dotted tail, or a zone index accepted.
- **State:** active · **Status:** ✅

### TEST-VALUES-HEX-PARSE

- **Proves:** REQ-VALUES-HEX-PARSE
- **Class:** error
- **Layer:** unit
- **Content:** `00:11:22:33:44` and `0011:22:33:44:55` are refused as MAC addresses; `00:11:22:33:44:55:66` is refused as an EUI-64; `0102030405060708090A0B0C0D0E0F10` (no hyphens) and `{01020304-0506-0708-090A-0B0C0D0E0F10}` are refused as UUIDs. Catches a lenient length or separator check.
- **State:** active · **Status:** ✅

### TEST-VALUES-TIME-PARSE

- **Proves:** REQ-VALUES-TIME-PARSE
- **Class:** boundary
- **Layer:** unit
- **Content:** `2024-02-29T00:00:00.000000000Z`, `2023-11-14T22:13:20.5Z`, `2262-04-12T00:30:00+01:00`, and `2262-04-11T23:47:16.854775807Z` parse (and `2023-11-14 22:13:20.5` parses under `TimeParseOptions.ShortForms`); `2023-02-29T00:00:00.000000000Z`, `1970-01-01T24:00:00.000000000Z`, `1970-01-01T00:00:60.000000000Z`, `0000-01-01T00:00:00.000000000Z`, `1970-01-01 00:00:00.000000000Z` under default `Rfc3339`, ten fractional digits, and `2262-04-12T00:47:17+01:00` are refused. Catches a calendar, offset, or range check that is missing.
- **State:** active · **Status:** ✅

### TEST-VALUES-PARSE-FAIL

- **Proves:** REQ-VALUES-PARSE-FAIL
- **Class:** error
- **Layer:** unit
- **Content:** For each type, `not an ip` and a null text through the standard try-parse interface return failure and the default value without an exception; the standard parse interface raises a format error for `not an ip` and an argument-null error for null. Catches an exception on the failure path or a null that passes as empty.
- **State:** active · **Status:** ✅

### TEST-VALUES-PARSE-QUOTE

- **Proves:** REQ-VALUES-PARSE-QUOTE
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** For each type, through the string and the span parse interface, the format error for `x`, the escape sequence `ESC[2J`, line/paragraph separators (`U+2028`/`U+2029`), bidi controls, surrogate pairs at the cut, and 100 further characters holds no control or bidi character and quotes at most 32 scalar values (`Rune`), then `…`. Catches a log line forged through the error text, split surrogate pairs, or a message that grows with the input.
- **State:** active · **Status:** ✅

### TEST-VALUES-MAC-CLASS

- **Proves:** REQ-VALUES-MAC-CLASS
- **Class:** happy
- **Layer:** unit
- **Content:** `FF:FF:FF:FF:FF:FF` is broadcast and multicast; `01:00:5E:00:00:01` is multicast and not broadcast; `02:00:00:00:00:01` is local and individual; `00:1A:2B:3C:4D:5E` is individual and universal. Catches a bit read from the wrong byte.
- **State:** active · **Status:** ✅

### TEST-VALUES-EUI64-CLASS

- **Proves:** REQ-VALUES-EUI64-CLASS
- **Class:** happy
- **Layer:** unit
- **Content:** `01:00:00:00:00:00:00:00` is a group identifier and universal; `02:00:00:00:00:00:00:01` is individual and local. Catches the bits read from the last byte.
- **State:** active · **Status:** ✅

### TEST-VALUES-IPV4-CLASS

- **Proves:** REQ-VALUES-IPV4-CLASS
- **Class:** boundary
- **Layer:** unit
- **Content:** `172.31.255.255` is private and `172.32.0.0` is not; `10.255.255.255` and `192.168.0.0` are private; `127.255.255.255` is loopback; `239.255.255.255` is multicast and `240.0.0.0` is not; `169.254.0.0` is link-local; `255.255.255.255` is broadcast. Catches a range edge off by one.
- **State:** active · **Status:** ✅

### TEST-VALUES-IPV6-CLASS

- **Proves:** REQ-VALUES-IPV6-CLASS
- **Class:** happy
- **Layer:** unit
- **Content:** `::1` is loopback; `::` is unspecified; `ff02::1` is multicast; `fe80::1` and `febf::1` are link-local and `fec0::1` is not; `fd00::1` and `fc00::1` are unique local; `::ffff:c000:201` is IPv4-mapped; the groups of `2001:db8::1` are 2001, DB8, 0, 0, 0, 0, 0, 1. Catches a prefix length off by one bit.
- **State:** active · **Status:** ✅

### TEST-VALUES-TIME-RANGE

- **Proves:** REQ-VALUES-TIME-RANGE
- **Class:** boundary
- **Layer:** unit
- **Content:** The largest microsecond count that fits (`long.MaxValue / 1000`) gives a timestamp and one more gives failure without an exception, also for milliseconds and seconds and on the negative side; the throwing variant raises an overflow error; 9,223,372,036 s plus 854,775,807 ns give the largest timestamp, plus 854,775,808 ns give failure. Catches a wrapped multiplication or a sum checked only by its product.
- **State:** active · **Status:** ✅

### TEST-VALUES-TIME-PARTS

- **Proves:** REQ-VALUES-TIME-PARTS
- **Class:** boundary
- **Layer:** unit
- **Content:** −1.5 s gives −1 s, −1,500 ms, −1,500,000 µs, and −500,000,000 ns within the second; 1.5 s gives 1 s and 500,000,000 ns; for both, seconds times 10⁹ plus the nanoseconds give the value back. Catches flooring instead of cutting toward zero.
- **State:** active · **Status:** ✅

### TEST-VALUES-TIME-DIFF

- **Proves:** REQ-VALUES-TIME-DIFF
- **Class:** error
- **Layer:** unit
- **Content:** 150 ns minus 0 ns gives 150 ns and 0 minus 150 gives −150; the largest timestamp minus −1 ns raises an overflow error. Catches a difference rounded to ticks or a wrap-around.
- **State:** active · **Status:** ✅

### TEST-VALUES-TIME-SPAN

- **Proves:** REQ-VALUES-TIME-SPAN
- **Class:** boundary
- **Layer:** unit
- **Content:** Adding 1 tick to 0 ns gives 100 ns and subtracting it gives −100 ns; 150 ns minus 0 ns as a duration is 1 tick and 0 minus 150 ns is −1 tick. Catches rounding away from zero.
- **State:** active · **Status:** ✅

### TEST-VALUES-TIME-NOW

- **Proves:** REQ-VALUES-TIME-NOW
- **Class:** happy
- **Layer:** unit
- **Content:** The current timestamp lies after 2023-11-14T22:13:20Z and between the system UTC clock read before it minus one second and the clock read after it plus one second. Catches local time or a wrong epoch. No wait.
- **State:** active · **Status:** ✅

### TEST-VALUES-COST

- **Proves:** REQ-VALUES-COST
- **Class:** boundary
- **Layer:** unit
- **Content:** After a warm-up, each of five rounds formats and parses each type 1,000 times into caller buffers: the success variant, a refused text, a buffer that is too short, and too few bytes. The smallest round allocates 0 bytes, and no call raises. Catches an allocation or an exception on any of these paths.
- **Out:** time linear in the text — by review of the single-pass parsers; no timing test
- **State:** active · **Status:** ✅
