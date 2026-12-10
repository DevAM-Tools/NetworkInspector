<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Values

The value types package holds the identifiers and the time value that every Network Inspector package shares: the 48-bit
MAC address, the 64-bit EUI, the IPv4 and IPv6 address, the UUID, and the nanosecond timestamp. A caller is a developer of a
Network Inspector package, of a plugin, or of an unrelated program; the text forms reach end users through exports, filters,
settings, and logs. Domain facts behind the rules: [network identifiers](../../docs/domain/network-identifiers.md),
[time](../../docs/domain/time.md).

## User stories

- As a developer, I turn bytes from a frame into an address, compare it, classify it, and write its text without
  allocating. → REQ-VALUES-FROM-BYTES, REQ-VALUES-FORMAT-BUFFER, REQ-VALUES-IPV4-CLASS
- As a developer, I read an address a user typed and get a refusal instead of a wrong value. → REQ-VALUES-PARSE-FAIL,
  REQ-VALUES-IPV4-PARSE
- As a developer, I measure the gap between two frames to the nanosecond. → REQ-VALUES-TIME-DIFF

### Family

- **REQ-VALUES-TYPES** — The package shall provide six value types: a 48-bit MAC address, a 64-bit EUI, a 32-bit IPv4
    address, a 128-bit IPv6 address, a 128-bit UUID, and a timestamp in signed 64-bit nanoseconds since 1970-01-01T00:00:00Z.
  - **Done when:** A developer creates one value of each type from its integer and reads the same integer back.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Values/MacAddress.cs`](../../NetworkInspector.Values/MacAddress.cs) `MacAddress`, [`NetworkInspector.Values/IPv6Address.cs`](../../NetworkInspector.Values/IPv6Address.cs) `IPv6Address`, [`NetworkInspector.Values/Timestamp.cs`](../../NetworkInspector.Values/Timestamp.cs) `Timestamp`
- **REQ-VALUES-INDEPENDENT** — The value types package shall reference no other Network Inspector package.
  - **Done when:** A test reads the package assembly's references and finds only the .NET runtime and the invariant text
    helper.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Values/NetworkInspector.Values.csproj`](../../NetworkInspector.Values/NetworkInspector.Values.csproj)
- **REQ-VALUES-VALUE-SEMANTICS** — Each value type shall compare, hash, and order by its numeric value, so it works as a
    dictionary key and in sorted sets; comparing with an object of another type shall be refused with an error.
  - **Done when:** Two values from the same integer are equal with the same hash; 1 orders before 2; comparing a MAC
    address with an IPv4 address raises an argument error.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Values/MacAddress.cs`](../../NetworkInspector.Values/MacAddress.cs) `MacAddress.CompareTo`, [`NetworkInspector.Values/IPv6Address.cs`](../../NetworkInspector.Values/IPv6Address.cs) `IPv6Address.CompareTo`
- **REQ-VALUES-IMMUTABLE** — Each value shall be immutable and safe to share between threads without synchronization.
  - **Done when:** A test that inspects the six types by reflection finds each a read-only value type whose instance
    fields are all read-only.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Values/MacAddress.cs`](../../NetworkInspector.Values/MacAddress.cs) `MacAddress`, [`NetworkInspector.Values/Uuid.cs`](../../NetworkInspector.Values/Uuid.cs) `Uuid`
- **REQ-VALUES-DEFAULT-ZERO** — The default of each type shall be the value of all-zero bits (the epoch for the
    timestamp), and each type shall tell whether a value is that zero value.
  - **Done when:** For each type the default value reports zero, and the value of integer 1 does not.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Values/MacAddress.cs`](../../NetworkInspector.Values/MacAddress.cs) `MacAddress.IsZero`, [`NetworkInspector.Values/Timestamp.cs`](../../NetworkInspector.Values/Timestamp.cs) `Timestamp.IsZero`
- **REQ-VALUES-INTEGER-FORM** — Each type shall convert from and to one integer of its full width: 64 bits for the MAC
    address (lower 48 used) and the EUI, 32 bits for IPv4, 128 bits for IPv6 and the UUID, signed 64-bit nanoseconds for the
    timestamp; the most significant byte is the first byte on the wire and in the text.
  - **Done when:** `0x0A000001` gives 10.0.0.1, the 128-bit integer `0x20010DB8…0001` gives 2001:DB8::1, and each reads
    back unchanged.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Values/IPv4Address.cs`](../../NetworkInspector.Values/IPv4Address.cs) `IPv4Address.RawValue`, [`NetworkInspector.Values/IPv6Address.cs`](../../NetworkInspector.Values/IPv6Address.cs) `IPv6Address.RawValue`
- **REQ-VALUES-MAC-WIDTH** — The system shall refuse to create a MAC address from an integer with any of the upper 16 of
    64 bits set, instead of dropping those bits.
  - **Done when:** `0x1_0000_0000_0000` raises an out-of-range error; `0xFFFF_FFFF_FFFF` gives the broadcast address.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Values/MacAddress.cs`](../../NetworkInspector.Values/MacAddress.cs) `MacAddress`

### Binary form

- **REQ-VALUES-FROM-BYTES** — Each type shall create a value from the first bytes of a byte sequence in network order (6,
    8, 4, 16, 16, and 8 bytes), ignore further bytes, and report fewer bytes as a failure without a value, or as an error in
    the throwing variant.
  - **Done when:** 7 bytes give a MAC address from the first 6; 5 bytes for a MAC address give a failure and the default
    value; the throwing variant raises an argument error.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Values/MacAddress.cs`](../../NetworkInspector.Values/MacAddress.cs) `MacAddress.TryFromBytes`, [`NetworkInspector.Values/Timestamp.cs`](../../NetworkInspector.Values/Timestamp.cs) `Timestamp.TryFromBytes`
- **REQ-VALUES-TO-BYTES** — Each type shall write its bytes in network order into a caller buffer and report a buffer that
    is too short as a failure with 0 bytes written and the buffer unchanged; the five identifier types shall also return the
    bytes as a new array.
  - **Done when:** A timestamp of −1 ns writes eight `0xFF` bytes and reads back as −1 ns; a 7-byte buffer stays unchanged
    and the call reports 0.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Values/MacAddress.cs`](../../NetworkInspector.Values/MacAddress.cs) `MacAddress.TryWrite`, `MacAddress.ToBytesArray`, [`NetworkInspector.Values/Timestamp.cs`](../../NetworkInspector.Values/Timestamp.cs) `Timestamp.TryWrite`

### Text forms

- **REQ-VALUES-MAC-TEXT** — The MAC address text shall be six pairs of hex digits separated by colons, 17 characters
    (`00:1A:2B:3C:4D:5E`).
  - **Done when:** The integer `0x001A2B3C4D5E` formats as `00:1A:2B:3C:4D:5E`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Values/MacAddress.cs`](../../NetworkInspector.Values/MacAddress.cs) `MacAddress.TryFormat`
- **REQ-VALUES-EUI64-TEXT** — The EUI-64 text shall be eight pairs of hex digits separated by colons, 23 characters.
  - **Done when:** `0x0011223344556677` formats as `00:11:22:33:44:55:66:77`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Values/Eui64.cs`](../../NetworkInspector.Values/Eui64.cs) `Eui64.TryFormat`
- **REQ-VALUES-IPV4-TEXT** — The IPv4 text shall be four decimal octets separated by dots, without leading zeros, 7 to 15
    characters.
  - **Done when:** `0xC0A8010A` formats as `192.168.1.10` and `0` as `0.0.0.0`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Values/IPv4Address.cs`](../../NetworkInspector.Values/IPv4Address.cs) `IPv4Address.TryFormat`
- **REQ-VALUES-IPV6-TEXT** — The IPv6 text shall write the eight groups without leading zeros, replace the longest run of
    two or more zero groups by `::` (the first of equal runs), and never write a dotted IPv4 tail (RFC 5952 § 4.2).
  - **Done when:** `2001:0db8:0:0:0:0:0:1` formats as `2001:DB8::1`, `1:0:0:2:0:0:0:3` as `1:0:0:2::3`, one zero group stays
    `0`, and `::ffff:192.0.2.1` formats as `::FFFF:C000:201`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Values/IPv6Address.cs`](../../NetworkInspector.Values/IPv6Address.cs) `IPv6Address.TryFormat`
- **REQ-VALUES-UUID-TEXT** — The UUID text shall be 32 hex digits in the groups 8-4-4-4-12 separated by hyphens, 36
    characters, in byte order.
  - **Done when:** The bytes 01 to 10 format as `01020304-0506-0708-090A-0B0C0D0E0F10`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Values/Uuid.cs`](../../NetworkInspector.Values/Uuid.cs) `Uuid.TryFormat`
- **REQ-VALUES-TIME-TEXT** — The timestamp text shall be the UTC instant as `yyyy-MM-ddTHH:mm:ss.nnnnnnnnnZ`, 30
    characters with nine fraction digits, also before 1970.
  - **Done when:** 1,700,000,000 s formats as `2023-11-14T22:13:20.000000000Z` and −1 ns as `1969-12-31T23:59:59.999999999Z`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Values/Timestamp.cs`](../../NetworkInspector.Values/Timestamp.cs) `Timestamp.TryFormat`
- **REQ-VALUES-HEX-CASE** — The MAC, EUI-64, IPv6, and UUID texts shall use upper-case hex digits by default and lower case
    when the caller asks for it, by option or by the format specifier `x`; `X` and the empty specifier give upper case.
  - **Done when:** A MAC address formats as `AB:CD:EF:01:23:45` by default, as `ab:cd:ef:01:23:45` with the lower-case
    option, and `$"{ip6:x}"` gives `2001:db8::1`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Values/HexDigits.cs`](../../NetworkInspector.Values/HexDigits.cs) `HexDigits.ParseCase`, [`NetworkInspector.Values/HexCase.cs`](../../NetworkInspector.Values/HexCase.cs) `HexCase`
- **REQ-VALUES-SPECIFIER-REFUSE** — The system shall refuse with a format error every format specifier that has no effect:
    any other than empty, `X`, and `x` for the hex types, and any non-empty one for the IPv4 address and the timestamp,
    also when the target buffer is too short.
  - **Done when:** `mac.ToString("D")`, `ip4.ToString("x")`, and a timestamp format with `D` into a 1-character buffer each
    raise a format error.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Values/HexDigits.cs`](../../NetworkInspector.Values/HexDigits.cs) `HexDigits.ParseCase`, `HexDigits.RequireNoOptions`
- **REQ-VALUES-FORMAT-BUFFER** — Each type shall write its text into a caller buffer, as characters and as UTF-8 bytes,
    without allocating; a buffer that is too short shall give a failure with 0 characters written and the buffer unchanged;
    each type shall tell the exact text length before writing.
  - **Done when:** An IPv6 address whose text has 11 characters writes into an 11-character buffer, reports failure and 0 for
    a 10-character buffer, and its size query says 11.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Values/IPv6Address.cs`](../../NetworkInspector.Values/IPv6Address.cs) `IPv6Address.TryGetStringSize`, `IPv6Address.TryFormat`

- **REQ-VALUES-CULTURE** — Text forms and parsing shall not depend on the culture of the thread or on a format provider
    passed by the caller.
  - **Done when:** With the thread culture set to German and to Arabic, and with each passed as the format provider, every
    type writes and reads the same text as with the invariant culture.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Values/IPv4Address.cs`](../../NetworkInspector.Values/IPv4Address.cs) `IPv4Address.TryFormat`, [`NetworkInspector.Values/Timestamp.cs`](../../NetworkInspector.Values/Timestamp.cs) `Timestamp.TryFormat`

### Parsing

- **REQ-VALUES-PARSE-ROUNDTRIP** — Each type shall parse every text it writes back to the same value.
  - **Done when:** For each type the formatted text of a value, in each letter case the type writes, parses back to that
    value.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Values/MacAddress.cs`](../../NetworkInspector.Values/MacAddress.cs) `MacAddress.TryParse`, [`NetworkInspector.Values/Timestamp.cs`](../../NetworkInspector.Values/Timestamp.cs) `Timestamp.TryParse`
- **REQ-VALUES-PARSE-CASE** — The parsers shall read hex digits and the letters `T` and `Z` of the timestamp in either
    letter case.
  - **Done when:** `00:1a:2B:3c:4D:5e` and `2023-11-14t22:13:20.000000000z` parse.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Values/MacAddress.cs`](../../NetworkInspector.Values/MacAddress.cs) `MacAddress.TryParse`, [`NetworkInspector.Values/Timestamp.cs`](../../NetworkInspector.Values/Timestamp.cs) `Timestamp.TryParse`
- **REQ-VALUES-PARSE-SPACE** — The parsers shall ignore space, tab, carriage return, and line feed before and after the
    text, and shall refuse any whitespace inside it and any other whitespace character around it.
  - **Done when:** ` 10.0.0.1\r\n` parses; `10.0. 0.1`, a text of three spaces, and a no-break space before `10.0.0.1` are
    refused.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Values/HexDigits.cs`](../../NetworkInspector.Values/HexDigits.cs) `HexDigits.Surrounding`
- **REQ-VALUES-IPV4-PARSE** — The IPv4 parser shall accept exactly four decimal octets from 0 to 255 separated by dots and
    refuse a leading zero in an octet, a sign, an empty octet, and any other count of octets.
  - **Done when:** `0.0.0.0` and `255.255.255.255` parse; `010.0.0.1`, `256.0.0.1`, `-1.0.0.0`, `1.2.3`, and `1.2.3.4.5` are
    refused.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Values/IPv4Address.cs`](../../NetworkInspector.Values/IPv4Address.cs) `IPv4Address.TryParse`
- **REQ-VALUES-IPV6-PARSE** — The IPv6 parser shall accept the colon-hex notation of RFC 4291 § 2.2 (eight groups of one
    to four hex digits, or fewer with one `::`) and refuse a second `::`, a group of more than four digits, too many groups,
    a dotted IPv4 tail, and a zone index.
  - **Done when:** `2001:0db8:0000:0000:0000:0000:0000:0001` and `::` parse; `2001:db8::1::2`, `12345::1`,
    `::ffff:192.0.2.1`, and `fe80::1%eth0` are refused.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Values/IPv6Address.cs`](../../NetworkInspector.Values/IPv6Address.cs) `IPv6Address.TryParse`
- **REQ-VALUES-HEX-PARSE** — The MAC, EUI-64, and UUID parsers shall accept exactly the written form: the length, the
    separator at each position, and hex digits everywhere else.
  - **Done when:** `00:11:22:33:44` and `0011:22:33:44:55` are refused as MAC addresses; a UUID without hyphens is refused.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Values/MacAddress.cs`](../../NetworkInspector.Values/MacAddress.cs) `MacAddress.TryParse`, [`NetworkInspector.Values/Eui64.cs`](../../NetworkInspector.Values/Eui64.cs) `Eui64.TryParse`, [`NetworkInspector.Values/Uuid.cs`](../../NetworkInspector.Values/Uuid.cs) `Uuid.TryParse`
- **REQ-VALUES-TIME-PARSE** — The timestamp parser shall accept RFC 3339 UTC and offset date-times (`T`/`t`, optional
    fractional seconds of 1 to 9 digits right-padded to nanoseconds, `Z`/`z` or `±HH:mm` offsets, plus optional short
    forms with a space separator or missing zone as UTC via `TimeParseOptions.ShortForms`), check the calendar (month,
    the day within its month and leap year, hour, minute, second up to 59), subtract any offset before judging the range,
    and refuse an instant outside the signed 64-bit nanosecond range.
  - **Done when:** `2024-02-29T00:00:00.000000000Z`, `2023-11-14T22:13:20.5Z`, `2262-04-12T00:30:00+01:00`, and
    `2262-04-11T23:47:16.854775807Z` parse (and `2023-11-14 22:13:20.5` parses under `TimeParseOptions.ShortForms`);
    `2023-02-29…`, `1970-01-01T24:00:00.000000000Z`, `0000-01-01…`, a space instead of `T` under default `Rfc3339`,
    ten fractional digits, and `2262-04-12T00:47:17+01:00` are refused.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Values/Timestamp.cs`](../../NetworkInspector.Values/Timestamp.cs) `Timestamp.TryParse`
- **REQ-VALUES-PARSE-FAIL** — Each parser shall report a refused or missing (null) text as a failure without a value and
    without raising an exception; the throwing variant behind the standard parse interfaces shall raise a format error for
    a refused text and an argument error for a missing one.
  - **Done when:** Parsing `not an ip` and a null text returns failure and the default value; the standard parse interface
    raises a format error for `not an ip` and an argument-null error for null.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Values/IPv4Address.cs`](../../NetworkInspector.Values/IPv4Address.cs) `IPv4Address.Parse`, `IPv4Address.TryParse`, [`NetworkInspector.Values/Uuid.cs`](../../NetworkInspector.Values/Uuid.cs) `Uuid.Parse`
- **REQ-VALUES-PARSE-QUOTE** — The format error of a refused text shall quote at most 32 Unicode scalar values (`Rune`,
    never splitting surrogate pairs) of it, replace each control character (category `Cc`), `U+2028`, `U+2029`, and
    bidirectional formatting character (`U+202A`–`U+202E`, `U+2066`–`U+2069`) by U+FFFD, and mark a cut quote with `…`,
    so untrusted input cannot forge log lines or flood a message.
  - **Done when:** For each type, the error for `x`, an escape sequence, line/paragraph separators, bidi overrides, and
    100 further characters holds no control or bidi character and ends its quote with 32 scalar values and `…`.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Values/InputQuote.cs`](../../NetworkInspector.Values/InputQuote.cs) `InputQuote.Of`

### Classification

- **REQ-VALUES-MAC-CLASS** — The system shall tell of a MAC address whether it is the broadcast address, a group
    (multicast) or individual address by the I/G bit, and locally or universally administered by the U/L bit.
  - **Done when:** `FF:FF:FF:FF:FF:FF` is broadcast and multicast; `01:00:5E:00:00:01` is multicast; `02:00:00:00:00:01` is
    local; `00:1A:2B:3C:4D:5E` is individual and universal.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Values/MacAddress.cs`](../../NetworkInspector.Values/MacAddress.cs) `MacAddress.IsBroadcast`, `MacAddress.IsMulticast`, `MacAddress.IsLocal`
- **REQ-VALUES-EUI64-CLASS** — The system shall tell of an EUI-64 whether it is a group or individual identifier and
    locally or universally administered, by the same bits of its first byte as a MAC address.
  - **Done when:** `01:00:00:00:00:00:00:00` is a group identifier and `02:00:00:00:00:00:00:01` is local.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Values/Eui64.cs`](../../NetworkInspector.Values/Eui64.cs) `Eui64.IsMulticast`, `Eui64.IsLocal`
- **REQ-VALUES-IPV4-CLASS** — The system shall tell of an IPv4 address whether it is private (10/8, 172.16/12,
    192.168/16), loopback (127/8), multicast (224/4), link-local (169.254/16), or the broadcast address.
  - **Done when:** `172.31.255.255` is private, `172.32.0.0` is not; `127.255.255.255` is loopback; `239.255.255.255` is
    multicast; `169.254.0.0` is link-local; `255.255.255.255` is broadcast.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Values/IPv4Address.cs`](../../NetworkInspector.Values/IPv4Address.cs) `IPv4Address.IsPrivate`, `IPv4Address.IsLinkLocal`
- **REQ-VALUES-IPV6-CLASS** — The system shall tell of an IPv6 address whether it is loopback (`::1`), unspecified (`::`),
    multicast (ff00::/8), link-local (fe80::/10), unique local (fc00::/7), or IPv4-mapped (::ffff:0:0/96), and give its eight
    groups.
  - **Done when:** `fe80::1` is link-local, `fd00::1` is unique local, `::ffff:c000:201` is IPv4-mapped, and the groups of
    `2001:db8::1` are 2001, DB8, 0, 0, 0, 0, 0, 1.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Values/IPv6Address.cs`](../../NetworkInspector.Values/IPv6Address.cs) `IPv6Address.IsUniqueLocal`, `IPv6Address.GetGroups`

### Time

- **REQ-VALUES-TIME-RANGE** — The system shall create a timestamp from nanoseconds, microseconds, milliseconds, seconds, or
    seconds plus nanoseconds, and refuse a value outside the signed 64-bit nanosecond range as a failure, or as an overflow
    error in the throwing variant, without raising an exception in the failure variant.
  - **Done when:** The largest microsecond count that fits gives a timestamp; one more gives failure; seconds 9,223,372,036
    plus 854,775,807 ns give the last representable nanosecond, one nanosecond more gives failure.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Values/Timestamp.cs`](../../NetworkInspector.Values/Timestamp.cs) `Timestamp.TryFromMicros`, `Timestamp.TryFromSecsAndNanos`
- **REQ-VALUES-TIME-PARTS** — The system shall give a timestamp as whole seconds, milliseconds, and microseconds cut toward
    zero, and the nanoseconds within the second with the sign of the timestamp.
  - **Done when:** −1.5 s gives −1 s and −500,000,000 ns; seconds times 10⁹ plus the nanoseconds give the value back.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Values/Timestamp.cs`](../../NetworkInspector.Values/Timestamp.cs) `Timestamp.Secs`, `Timestamp.SubsecNanos`
- **REQ-VALUES-TIME-DIFF** — The system shall give the difference of two timestamps exactly in nanoseconds and refuse a
    difference outside the signed 64-bit range with an overflow error.
  - **Done when:** 150 ns minus 0 ns gives 150 ns; the latest timestamp minus −1 ns raises an overflow error.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Values/Timestamp.cs`](../../NetworkInspector.Values/Timestamp.cs) `Timestamp.SubtractNanos`
- **REQ-VALUES-TIME-SPAN** — The system shall add and subtract a .NET duration exactly, and give the difference of two
    timestamps as a duration cut toward zero to whole 100 ns ticks.
  - **Done when:** Adding 1 tick adds 100 ns; 150 ns minus 0 ns as a duration is 1 tick; −150 ns is −1 tick.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Values/Timestamp.cs`](../../NetworkInspector.Values/Timestamp.cs) `Timestamp.Add`, `Timestamp.Subtract`
- **REQ-VALUES-TIME-NOW** — The system shall give the current UTC time as a timestamp, at the resolution of the operating
    system clock.
  - **Done when:** The current timestamp lies after 2023-11-14T22:13:20Z and within one second of the system clock.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Values/Timestamp.cs`](../../NetworkInspector.Values/Timestamp.cs) `Timestamp.Now`

### Cost

- **REQ-VALUES-COST** — Parsing and formatting shall take time linear in the text, allocate nothing except the returned
    string or array, and raise no exception for a refused value on the failure variants.
  - **Done when:** A test formats and parses each type 1,000 times in the failure and the success variant and measures zero
    allocated bytes in the smallest of several rounds.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Values/IPv6Address.cs`](../../NetworkInspector.Values/IPv6Address.cs) `IPv6Address.TryParse`, [`NetworkInspector.Values/Timestamp.cs`](../../NetworkInspector.Values/Timestamp.cs) `Timestamp.TryFormat`
