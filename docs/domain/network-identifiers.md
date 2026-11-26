<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Network identifiers

## IPv4 text

Four decimal octets from 0 to 255, separated by dots (`192.0.2.1`). A leading zero is ambiguous: `inet_aton` and other tools
read `010` as octal 8, so one text can name two addresses. **Source:** RFC 6943 § 3.1.1. **In code:** `IPv4Address.TryParse`
refuses a leading zero; the text form never writes one.

## IPv6 text

The input grammar is RFC 4291 § 2.2: eight groups of one to four hex digits in either case, one `::` for one or more zero
groups, and an optional dotted IPv4 tail (`::ffff:192.0.2.1`). RFC 5952 recommends one output form: no leading zeros in a group,
`::` for the longest run of two or more zero groups (the first of equal runs), lower case (§ 4.3), and the dotted tail for
IPv4-mapped addresses (§ 5). A zone index (`fe80::1%eth0`) belongs to RFC 6874, not to the address. **In code:**
`IPv6Address.TryParse` refuses the dotted tail and a zone index; `IPv6Address.TryFormat` compresses as RFC 5952 § 4.2 and writes
upper case by default.

## EUI-48 and EUI-64 bits

In the first octet of a MAC address (EUI-48) and of an EUI-64, bit 0 is the I/G bit (set: group, that is multicast) and bit 1 is
the U/L bit (set: locally administered). **Source:** IEEE Std 802 § Universal addresses. **In code:** `IsMulticast` and `IsLocal`
of `MacAddress` and `Eui64`.
