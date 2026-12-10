<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Core primitives — reference

Exact names, grammars, catalogs, constants, and display tables for Core primitives, limits, settings layout, link types,
LZ4 block codec, and deterministic pseudo-random generation. Requirements: [stack](../../spec/requirements/stack.md).

## Name grammars

| Kind | Rule | Examples accepted | Examples refused |
|------|------|-------------------|------------------|
| Identifier name | Non-empty ASCII text; one or more `.`-separated segments; each segment matches `[A-Za-z_][A-Za-z0-9_]*` (ASCII only; identical to settings identifier grammar) | `ip`, `ip.src`, `tcp.flags.syn`, `_a.b_2` | `""`, `.a`, `a.`, `a..b`, `1a`, `a.1b`, `a-b`, `a b`, Unicode letters/digits |
| Display name | Non-empty text containing no Unicode control character (category `Cc`, including `\t`, `\r`, `\n`, `\0`, `U+007F`, `U+0080`–`U+009F`; identical to settings UI-name grammar) | `"Ethernet"`, `"   "`, `"Übung 1"` | `""`, `"a\nb"`, `"a\tb"`, `"a\0b"` |
| Interface display name | Valid display name that also contains at least one non-whitespace Unicode character | `"eth0"`, `"Loopback 1"` | `""`, `"   "`, `"eth0\n"` |
| Description | UI/tooltip-safe prose of any length (no formal length cap; empty allowed when present) allowing line breaks (`\n`, `\r`), `%`, `&`, punctuation, and Unicode text, while refusing all other Unicode control characters (category `Cc` excluding `\n` and `\r`, e.g., `\0`, `\t`, `\u0007`, `\u001B`, `U+007F`, `U+0080`–`U+009F`) | `""`, `"TCP flags & options (100%)\nLine 2"`, `"Übersicht\r\nDetail"` | `"a\0b"`, `"a\u001Bb"`, `"a\tb"`, `"a\u0085b"` |

## Application settings storage layout and scopes

| Property | Exact value |
|----------|-------------|
| Application folder name | `NetworkInspector` |
| Fixed application folder | `application` |
| Fixed profiles folder | `profiles` |
| Lock file name | `.ni-settings.lock` |
| Ownership manifest file name | `.ni-settings-owned` |

| Scope | Numeric value | Meaning |
|-------|---------------|---------|
| `SettingScope.Application` | `0` | Application-wide value, stored once per installation (`<base>/application/`) |
| `SettingScope.Profile` | `1` | Per-profile value (`<base>/profiles/<profile>/`) |
| `SettingScope.Session` | `2` | Per open session (host only; plugins cannot register session settings) |

## Core limit policy

| Function | Exact format |
|----------|--------------|
| `CoreLimitPolicy.ChangeHint` | `Change it with ni settings set {key} <value> or --set {key}=<value>.` |
| `CoreLimitPolicy.HitMessage` | `{event}. Limit: {effective} (setting {key}). Change it with ni settings set {key} <value> or --set {key}=<value>.` |

## Core limit catalog

All ten core limits are active and finite by default, allow `off`, and are not read-only. The six `reassembly.*` limits advertise `SettingActivation.SessionReset` when registered by `StackBuilder`.

| Key | Unit | Default | Inclusive range |
|-----|------|---------|-----------------|
| `reassembly.maxStreamBufferSize` | Bytes | `1,048,576` (`1 MiB`) | `4,096` (`4 KiB`) – `1,073,741,824` (`1 GiB`) |
| `reassembly.maxStreamPduSize` | Bytes | `65,536` (`64 KiB`) | `1,024` (`1 KiB`) – `1,073,741,824` (`1 GiB`) |
| `reassembly.maxStreamRebases` | Count | `64` | `1` – `65,536` |
| `reassembly.maxPendingDatagrams` | Count | `1,024` | `1` – `1,048,576` |
| `reassembly.maxFragmentStorage` | Bytes | `67,108,864` (`64 MiB`) | `1,048,576` (`1 MiB`) – `1,099,511,627,776` (`1 TiB`) |
| `reassembly.maxFragmentsPerDatagram` | Count | `8,192` | `1` – `1,000,000` |
| `packet.maxProtocolDepth` | Count | `64` | `4` – `256` |
| `valuecache.maxRows` | Count | `100,000,000` | `1` – `1,099,511,627,776` (`2^40`) |
| `frames.maxInterfaces` | Count | `1,048,576` | `1` – `536,870,908` |
| `frames.maxCachedPayload` | Bytes | `4,294,967,296` (`4 GiB`) | `1` – `1,125,899,906,842,624` (`1 PiB`) |

### Core limit help texts

| Key | Title · Description · Reason · Benefit · SmallerValues · LargerValues · OffEffect |
|-----|------------------------------------------------------------------------------------|
| `reassembly.maxStreamBufferSize` | **Title:** `Largest stream buffer` · **Description:** `The most bytes one direction of a connection buffers while a message is incomplete.` · **Reason:** `A stream that never completes a message would otherwise hold its bytes in memory without end.` · **Benefit:** `A hostile or damaged stream is reported and costs a bounded amount of memory.` · **Smaller:** `Larger messages are dropped: 64 KiB drops a message of 100 KiB.` · **Larger:** `Larger messages are reassembled: 64 MiB keeps up to 64 MiB per direction of every open connection.` · **Off:** `A stream buffers without bound and a hostile capture can use all memory.` |
| `reassembly.maxStreamPduSize` | **Title:** `Largest stream message` · **Description:** `The largest single message that a stream reassembles from its segments.` · **Reason:** `A hostile length announcement would otherwise make the stream buffer toward a message that never completes.` · **Benefit:** `A complete oversized message is reported before a payload copy is allocated or dispatched.` · **Smaller:** `Larger messages are refused: 16 KiB refuses a DNS answer of 20 KiB.` · **Larger:** `Larger messages are reassembled: 16 MiB accepts large HTTP bodies but buffers them in memory.` · **Off:** `Any announced message size is accepted and the buffer limit is the only bound.` |
| `reassembly.maxStreamRebases` | **Title:** `Most stream rebuilds` · **Description:** `How many times one direction of a stream may rebuild its buffer for a segment that starts before the first byte seen.` · **Reason:** `Each rebuild copies the whole buffer, so a crafted order of segments would otherwise keep the process busy for hours.` · **Benefit:** `A crafted capture is refused with the name of this limit instead of stalling the parse.` · **Smaller:** `Streams that start with heavily reordered segments are refused earlier: 4 refuses a start with 5 early segments.` · **Larger:** `Streams with extreme reordering are accepted: 1024 allows 1024 copies of the buffer, up to 16 MiB each.` · **Off:** `Any number of rebuilds is allowed and a crafted capture can stall the parse thread.` |
| `reassembly.maxPendingDatagrams` | **Title:** `Most open datagrams` · **Description:** `The most fragmented datagrams that a reassembler keeps open while it waits for their remaining fragments.` · **Reason:** `Datagrams whose fragments never complete would otherwise hold memory for ever.` · **Benefit:** `A fragment flood evicts the oldest datagrams and is counted instead of growing without bound.` · **Smaller:** `Datagrams are evicted earlier: 16 evicts a datagram when 17 are open.` · **Larger:** `More datagrams stay open: 65536 keeps 65536 datagrams and needs memory for their fragments.` · **Off:** `Any number of datagrams stays open and a fragment flood can use all memory.` |
| `reassembly.maxFragmentStorage` | **Title:** `Most fragment bytes` · **Description:** `The most bytes of stored fragments over all open datagrams of one reassembler together.` · **Reason:** `Open datagrams of many fragments could together hold far more memory than any one of them suggests.` · **Benefit:** `The retained fragment payload has a known byte bound. Pool slack, metadata and output buffers use additional memory.` · **Smaller:** `Datagrams are evicted earlier: 8 MiB evicts the oldest datagram once 8 MiB of fragments are stored.` · **Larger:** `More fragments are kept: 1 GiB lets 1 GiB of fragments wait for their datagrams.` · **Off:** `Stored fragments are not bounded by bytes and a hostile capture can use all memory.` |
| `reassembly.maxFragmentsPerDatagram` | **Title:** `Most fragments per datagram` · **Description:** `The most fragments that one open datagram stores.` · **Reason:** `A datagram of very many tiny fragments makes every further fragment more expensive to place.` · **Benefit:** `The cost of placing a fragment stays bounded.` · **Smaller:** `Datagrams of many fragments are refused: 64 refuses a datagram of 65 fragments.` · **Larger:** `More fragments are stored: 100000 allows 100000 fragments per datagram but each insert then shifts a longer list.` · **Off:** `A datagram may hold any number of fragments and a hostile sender can make every insert slow.` |
| `packet.maxProtocolDepth` | **Title:** `Maximum protocol call depth` · **Description:** `The most protocol parsers that can be active together on one thread.` · **Reason:** `Encapsulated capture data can repeatedly dispatch another protocol and exhaust the native stack.` · **Benefit:** `The parser reports an error at the first refused call and the enclosing packet remains available.` · **Smaller:** `A ceiling of 4 rejects the fifth simultaneous parser, including the packet protocol.` · **Larger:** `A ceiling of 128 admits more encapsulation and uses more stack per thread.` · **Off:** `Unrestricted recursive dispatch can exhaust the native stack and terminate the process.` |
| `valuecache.maxRows` | **Title:** `Most value cache rows` · **Description:** `The total rows one cache may retain. Raising the ceiling allows further rows while earlier gaps remain.` · **Reason:** `A cache that records every field of every packet of an untrusted capture would otherwise use all memory.` · **Benefit:** `The cache bounds row count and reports missing data. Retained bytes also depend on each row’s values.` · **Smaller:** `The cache is full earlier: 1000000 stops recording after one million occurrences.` · **Larger:** `The cache holds more: 1000000000 keeps a billion occurrences and needs tens of gigabytes.` · **Off:** `The cache grows with the capture and a large capture can use all memory.` |
| `frames.maxInterfaces` | **Title:** `Most capture interfaces` · **Description:** `The most capture interfaces that one registry registers while captures are read.` · **Reason:** `A capture file that consists of interface descriptions would otherwise register without end.` · **Benefit:** `A crafted file is refused with the name of this limit instead of filling the registry.` · **Smaller:** `Captures with many interfaces are refused: 16 refuses the seventeenth interface.` · **Larger:** `More interfaces are accepted: 100000000 accepts a hundred million interfaces and needs memory for each.` · **Off:** `Interfaces are bounded only by the id range and a crafted file can use all memory.` |
| `frames.maxCachedPayload` | **Title:** `Frame cache payload per source` · **Description:** `The sum of captured payload lengths one cached source can retain for replay.` · **Reason:** `A continuous stream keeps adding payload to memory for the lifetime of a capture.` · **Benefit:** `The source stops before publishing the first frame that exceeds its budget. Earlier frames remain readable.` · **Smaller:** `A 64 MiB budget stops a stream as soon as its next frame would take it above 64 MiB.` · **Larger:** `An 8 GiB budget keeps longer captures and can retain 8 GiB of payload for each source.` · **Off:** `A continuous stream can consume all available memory.` |

## Link types

All 165 named `LinkType` values and display names returned by `LinkTypeExtensions.GetDisplayName`. Unknown numeric values fall back to their invariant decimal number (for example `(LinkType)999` → `"999"`).

| Number | Name | Display name |
|--------|------|--------------|
| `0` | `Null` | `Null/Loopback` |
| `1` | `Ethernet` | `Ethernet (IEEE 802.3)` |
| `2` | `ExpEthernet` | `Experimental Ethernet (3Mb)` |
| `3` | `Ax25` | `AX.25` |
| `4` | `Pronet` | `ProNET Token Ring` |
| `5` | `Chaos` | `Chaosnet` |
| `6` | `Ieee8025` | `IEEE 802.5 Token Ring` |
| `7` | `ArcnetBsd` | `ARCNET (BSD)` |
| `8` | `Slip` | `SLIP` |
| `9` | `Ppp` | `PPP` |
| `10` | `Fddi` | `FDDI` |
| `50` | `PppHdlc` | `PPP (HDLC)` |
| `51` | `PppEther` | `PPPoE` |
| `99` | `SymantecFirewall` | `Symantec Firewall` |
| `100` | `AtmRfc1483` | `ATM RFC1483` |
| `101` | `Raw` | `Raw IP` |
| `102` | `SlipBsdos` | `SLIP (BSD/OS)` |
| `103` | `PppBsdos` | `PPP (BSD/OS)` |
| `104` | `CHdlc` | `Cisco HDLC` |
| `105` | `Ieee80211` | `IEEE 802.11 Wireless` |
| `106` | `AtmClip` | `ATM CLIP (Linux)` |
| `107` | `Frelay` | `Frame Relay` |
| `108` | `Loop` | `OpenBSD Loopback` |
| `109` | `Enc` | `IPsec Encapsulation` |
| `113` | `LinuxSll` | `Linux Cooked Capture v1` |
| `114` | `Ltalk` | `Apple LocalTalk` |
| `117` | `Pflog` | `OpenBSD pflog` |
| `119` | `Ieee80211Prism` | `IEEE 802.11 + Prism` |
| `122` | `IpOverFc` | `IP over Fibre Channel` |
| `123` | `SunAtm` | `SunATM` |
| `127` | `Ieee80211Radiotap` | `IEEE 802.11 + Radiotap` |
| `129` | `ArcnetLinux` | `ARCNET (Linux)` |
| `138` | `AppleIpOverIeee1394` | `Apple IP over IEEE 1394` |
| `139` | `Mtp2WithPhdr` | `SS7 MTP2 with Pseudo-Header` |
| `140` | `Mtp2` | `SS7 MTP2` |
| `141` | `Mtp3` | `SS7 MTP3` |
| `142` | `Sccp` | `SS7 SCCP` |
| `143` | `Docsis` | `DOCSIS` |
| `144` | `LinuxIrda` | `Linux IrDA` |
| `147` | `User0` | `User 0 (Private)` |
| `148` | `User1` | `User 1 (Private)` |
| `149` | `User2` | `User 2 (Private)` |
| `150` | `User3` | `User 3 (Private)` |
| `151` | `User4` | `User 4 (Private)` |
| `152` | `User5` | `User 5 (Private)` |
| `153` | `User6` | `User 6 (Private)` |
| `154` | `User7` | `User 7 (Private)` |
| `155` | `User8` | `User 8 (Private)` |
| `156` | `User9` | `User 9 (Private)` |
| `157` | `User10` | `User 10 (Private)` |
| `158` | `User11` | `User 11 (Private)` |
| `159` | `User12` | `User 12 (Private)` |
| `160` | `User13` | `User 13 (Private)` |
| `161` | `User14` | `User 14 (Private)` |
| `162` | `User15` | `User 15 (Private)` |
| `163` | `Ieee80211Avs` | `IEEE 802.11 + AVS` |
| `165` | `BacnetMsTp` | `BACnet MS/TP` |
| `166` | `PppPppd` | `PPP with Direction` |
| `169` | `GprsLlc` | `GPRS LLC` |
| `170` | `GpfT` | `GPF-T (Transparent)` |
| `171` | `GpfF` | `GPF-F (Frame-mapped)` |
| `177` | `LinuxLapd` | `Linux LAPD` |
| `186` | `UsbFreebsd` | `USB (FreeBSD)` |
| `187` | `BluetoothHciH4` | `Bluetooth HCI H4` |
| `188` | `Ieee80216MacCps` | `IEEE 802.16 MAC CPS` |
| `189` | `UsbLinux` | `USB (Linux)` |
| `190` | `Can20B` | `CAN 2.0B` |
| `191` | `Ieee802154Linux` | `IEEE 802.15.4 (Linux)` |
| `192` | `Ppi` | `Per-Packet Information` |
| `193` | `Ieee80216MacCpsRadio` | `IEEE 802.16 MAC CPS + Radio` |
| `195` | `Ieee802154WithFcs` | `IEEE 802.15.4 with FCS` |
| `196` | `Sita` | `SITA` |
| `197` | `Erf` | `Endace ERF` |
| `201` | `BluetoothHciH4WithPhdr` | `Bluetooth HCI H4 with Direction` |
| `202` | `Ax25Kiss` | `AX.25 with KISS` |
| `203` | `Lapd` | `LAPD` |
| `204` | `PppWithDir` | `PPP with Direction` |
| `205` | `CHdlcWithDir` | `Cisco HDLC with Direction` |
| `206` | `FrelayWithDir` | `Frame Relay with Direction` |
| `207` | `LapbWithDir` | `LAPB with Direction` |
| `209` | `I2cLinux` | `I2C/IPMB (Linux)` |
| `210` | `Flexray` | `FlexRay` |
| `211` | `Most` | `MOST` |
| `212` | `Lin` | `LIN` |
| `213` | `X2eSerial` | `X2E Serial` |
| `214` | `X2eXoraya` | `X2E Xoraya` |
| `215` | `Ieee802154NonAskPhy` | `IEEE 802.15.4 (Non-ASK PHY)` |
| `216` | `LinuxEvdev` | `Linux evdev` |
| `217` | `GsmtapUm` | `GSM Um (GSMTAP)` |
| `218` | `GsmtapAbis` | `GSM Abis (GSMTAP)` |
| `219` | `Mpls` | `MPLS` |
| `220` | `UsbLinuxMmapped` | `USB (Linux, mmapped)` |
| `221` | `Dect` | `DECT` |
| `222` | `Aos` | `AOS Space Data Link` |
| `223` | `Wihart` | `WirelessHART` |
| `224` | `Fc2` | `Fibre Channel FC-2` |
| `225` | `Fc2WithFrameDelims` | `Fibre Channel FC-2 (with delimiters)` |
| `226` | `Ipnet` | `Solaris ipnet` |
| `227` | `CanSocketcan` | `SocketCAN` |
| `228` | `IPv4` | `Raw IPv4` |
| `229` | `IPv6` | `Raw IPv6` |
| `230` | `Ieee802154NoFcs` | `IEEE 802.15.4 (no FCS)` |
| `231` | `Dbus` | `D-Bus` |
| `235` | `DvbCi` | `DVB-CI` |
| `236` | `Mux27010` | `MUX 27.010` |
| `237` | `Stanag5066DPdu` | `STANAG 5066 D_PDU` |
| `239` | `Nflog` | `Linux NFLOG` |
| `240` | `Netanalyzer` | `netANALYZER` |
| `241` | `NetanalyzerTransparent` | `netANALYZER (transparent)` |
| `242` | `Ipoib` | `IP over InfiniBand` |
| `243` | `Mpeg2Ts` | `MPEG-2 TS` |
| `245` | `NfcLlcp` | `NFC LLCP` |
| `247` | `Infiniband` | `InfiniBand` |
| `248` | `Sctp` | `SCTP` |
| `249` | `Usbpcap` | `USBPcap` |
| `250` | `RtacSerial` | `RTAC Serial` |
| `251` | `BluetoothLeLl` | `Bluetooth LE Link Layer` |
| `252` | `UpperPdu` | `Upper PDU` |
| `253` | `Netlink` | `Linux Netlink` |
| `254` | `BluetoothLinuxMonitor` | `Bluetooth Linux Monitor` |
| `255` | `BluetoothBredrBb` | `Bluetooth BR/EDR Baseband` |
| `256` | `BluetoothLeLlWithPhdr` | `Bluetooth LE LL with RF Info` |
| `257` | `ProfibusDl` | `PROFIBUS Data Link` |
| `258` | `Pktap` | `Apple PKTAP` |
| `259` | `Epon` | `Ethernet with Preamble` |
| `260` | `IpmiHpm2` | `IPMI HPM.2` |
| `261` | `ZwaveR1R2` | `Z-Wave R1/R2` |
| `262` | `ZwaveR3` | `Z-Wave R3` |
| `263` | `WattstopperDlm` | `WattStopper DLM` |
| `264` | `Iso14443` | `ISO 14443 Smartcard` |
| `265` | `Rds` | `Radio Data System` |
| `266` | `UsbDarwin` | `USB (Darwin/macOS)` |
| `267` | `Openflow` | `OpenFlow` |
| `268` | `Sdlc` | `SDLC` |
| `269` | `TiLlnSniffer` | `TI LLN Sniffer` |
| `270` | `Loratap` | `LoRaTap` |
| `271` | `Vsock` | `vSock` |
| `272` | `NordicBle` | `Nordic BLE` |
| `273` | `Docsis31Xra31` | `DOCSIS 3.1 (XRA-31)` |
| `274` | `EthernetMpacket` | `Ethernet mPacket` |
| `275` | `DisplayportAux` | `DisplayPort AUX` |
| `276` | `LinuxSll2` | `Linux Cooked Capture v2` |
| `277` | `SercosMonitor` | `Sercos Monitor` |
| `278` | `Openvizsla` | `OpenVizsla` |
| `279` | `Ebhscr` | `EBHSCR` |
| `280` | `VppDispatch` | `VPP Dispatch` |
| `281` | `DsaTagBrcm` | `DSA Tag (Broadcom)` |
| `282` | `DsaTagBrcmPrepend` | `DSA Tag (Broadcom Prepend)` |
| `283` | `Ieee802154Tap` | `IEEE 802.15.4 (TAP)` |
| `284` | `DsaTagDsa` | `DSA Tag (Marvell DSA)` |
| `285` | `DsaTagEdsa` | `DSA Tag (Marvell EDSA)` |
| `287` | `ZwaveSerial` | `Z-Wave Serial` |
| `288` | `Usb20` | `USB 2.0` |
| `289` | `AtscAlp` | `ATSC ALP` |
| `290` | `Etw` | `Event Tracing for Windows` |
| `292` | `ZbossNcp` | `ZBOSS NCP` |
| `293` | `Usb20LowSpeed` | `USB 2.0 (Low Speed)` |
| `294` | `Usb20FullSpeed` | `USB 2.0 (Full Speed)` |
| `295` | `Usb20HighSpeed` | `USB 2.0 (High Speed)` |
| `296` | `AuerswaldLog` | `Auerswald Logger` |
| `297` | `ZwaveTap` | `Z-Wave (TAP)` |
| `298` | `SilabsDebugChannel` | `Silicon Labs Debug` |
| `299` | `FiraUci` | `FiRa UCI` |
| `300` | `Mdb` | `MDB` |
| `301` | `DectNr` | `DECT NR` |

## LZ4 block codec parameters

| Constant | Value | Role |
|----------|-------|------|
| Minimum match length | `4` bytes | LZ4 block format fact |
| End-of-block match limit (`MFLIMIT`) | `12` bytes | Last match must start ≥ 12 bytes before input end; inputs `< 12` bytes always fail to compress smaller |
| Trailing literals (`LASTLITERALS`) | `5` bytes | Final 5 input bytes are always emitted as literals |
| Maximum block input size | `2,113,929,216` (`0x7E000000`) bytes | LZ4 reference bound; `Lz4Codec.MaxCompressedSize(n) = n + (n / 255) + 16` |
| Maximum backward offset | `65,535` bytes | 16-bit little-endian match offset (`1..65535`; `0` invalid) |
| Compression acceptance rule | `outputLength <= inputLength` | Output strictly larger than input fails so the caller stores raw uncompressed bytes |

## Deterministic generator parameters

| Parameter | Exact rule |
|-----------|------------|
| State seeding | Two `SplitMix64` rounds from 64-bit `seed`; if both state words equal `0`, set `s0 = 1`. Default all-zero struct auto-seeds as `seed = 0` on first draw or non-empty bulk fill |
| Single draws | `NextUInt64`: `rotl(s0 + s1, 17) + s0`; `NextUInt32`: top 32 bits (`>> 32`); `NextUInt16`: top 16 bits (`>> 48`); `NextByte`: top 8 bits (`>> 56`) |
| Bounded range `[min, max)` | Lemire nearly-divisionless rejection over full 64-bit/signed domain; returns `min` when `min >= max` |
| Bulk fill threshold | `< 32` bytes: sequential `NextUInt64` stored little-endian (`1..7` tail bytes LSB first); `>= 32` bytes: derive sub-streams B, C, D via 6 `SplitMix64` rounds from `s0 ^ s1` (guarding each `(0,0)` to `(1,0)`), advance 4 streams A, B, C, D in lockstep writing 32 bytes/iteration in order A, B, C, D little-endian, keep final stream A state, finish `0..31` remainder sequentially |
| Frame seed derivation | Stafford Mix13 applied to `masterSeed ^ frameId` |
