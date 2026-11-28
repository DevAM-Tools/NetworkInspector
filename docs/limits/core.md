<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Core limits register

This audit covers the parser, its storage and the immediate owners of its reassembly configuration.
The catalog defines the numbers and the seven help texts. The tables below identify who enforces each setting,
when it takes effect and which protections still need a decision. The code is authoritative for the installed version.
[Catalog](../../NetworkInspector.Core/Limits/CoreLimits.cs) · [Project policy](../decisions/limits-policy.md)

## User settings

StackBuilder registers the Core keys. The standard protocol set also registers its own stream-size settings.
All default to an active, finite value and accept `off`. A user can store a value with
`ni settings set valuecache.maxRows 1000000` or pass `--set valuecache.maxRows=1000000` for a run.
Disabling a setting removes its policy check within the limits of the representation.
The reference machine has eight logical processors and 16 GB RAM.

| Key and class | Default and sizing basis in the catalog | Inclusive range | Effective scope and hit |
|---|---|---|---|
| `reassembly.maxStreamBufferSize` · RESOURCE | 1 MiB, 16 default-sized messages | 4 KiB–1 GiB | Per stream direction. A configured global ceiling also caps protocol-specific buffer policies. The TCP diagnostic records the responsible setting and discarded bytes. |
| `reassembly.maxStreamPduSize` · INPUT | 64 KiB for ordinary framed messages. Maximum framed DNS needs 65,537 bytes. | 1 KiB–1 GiB | Per complete message. Protocol-specific defaults apply until the operator sets a global ceiling. Wire-format limits still apply. |
| `reassembly.maxStreamRebases` · RESOURCE | 64 rebuilds, compared with 0–3 ordinary rebuilds | 1–65,536 rebuilds | Bounds prefix rebuilds per stream direction. The TCP diagnostic identifies this key and preserves the reason on replay. |
| `reassembly.maxPendingDatagrams` · RESOURCE | 1,024 datagrams, sized for outstanding datagrams on a busy link | 1–1,048,576 datagrams | Per reassembler. Creating a new entry at capacity evicts one. The outcome carries an eviction flag. |
| `reassembly.maxFragmentStorage` · RESOURCE | 64 MiB, about 1,024 full IP payloads | 1 MiB–1 TiB | Sum of stored payload lengths per reassembler. May evict or discard. Pool capacity, bookkeeping and output buffers are additional memory. |
| `reassembly.maxFragmentsPerDatagram` · INPUT | 8,192 fragments, derived from IP extent and offset units | 1–1,000,000 fragments | Per datagram. IPv4 and IPv6 expose an admission loss in `ip.reassembly.limit` and `ipv6.reassembly.limit`, including on replay. |
| `packet.maxLazyDepth` · INPUT | 128 simultaneous populators | 4–1,024 levels | Immediate, per executing thread in Build and Skip across nested and cross-packet callbacks. Refusal records a packet error on the container. Siblings start independently. |
| `packet.maxProtocolDepth` · INPUT | 64 simultaneous calls, allowing encapsulation beyond the ordinary packet/link/network/transport/application chain | 4–256 levels | Immediate, per executing thread across direct, table, heuristic and cached dispatch. Refuses the next call with a parse error. `off` removes this protection against native stack exhaustion. |
| `valuecache.maxRows` · RESOURCE | 100,000,000 retained rows, approximately 40 bytes per fixed-width row | 1–2⁴⁰ rows per cache | Immediate across series. Duplicates skipped by FirstOccurrence cost no row. The reader retains the first refusal and its cause after the ceiling changes. Later rows can resume. |
| `frames.maxCachedPayload` · RESOURCE | 4 GiB per cached source | 1 byte–1 PiB or `off` | Checked before each publication. The first excess frame ends capture for that source. Earlier frames remain readable. Slot and index storage are additional. |
| `frames.maxInterfaces` · RESOURCE | 1,048,576 interfaces, sixteen groups of 65,536 | 1–`Array.MaxLength − 1` interfaces | Immediate on registration. The last successfully built stack binds the shared registry's holder. A refusal reports the admission snapshot. |

The six reassembly settings advertise `SessionReset`. The IP protocols resolve fragment options at startup. Each new TCP
stream direction snapshots its protocol policy and configured global ceilings. Existing directions retain their settings.

[Registration](../../NetworkInspector.Core/StackBuilder.cs) · [Stream configuration](../../NetworkInspector.Core/Reassembly/StreamReassemblyConfig.cs)
· [IP options](../../NetworkInspector.Core/Reassembly/FragmentReassemblyOptions.cs) · [Protocol registrations](../../NetworkInspector.Protocols/ProtocolRegistration.cs)

### Standard TCP protocol policies

| Protocol | Per-message default and setting | Per-direction buffer default and setting |
|---|---|---|
| HTTP/1 | 16 MiB · `http.maxStreamPduSize` | 16 MiB · `http.maxStreamBufferSize` |
| TLS | 2 MiB · `tls.maxStreamPduSize` | 4 MiB · `tls.maxStreamBufferSize` |
| HTTP/2 | Fixed 24-bit wire length plus nine header bytes | 16,777,224 bytes · `http2.maxStreamBufferSize` |
| DNS | Fixed 16-bit wire length plus two prefix bytes | Generic buffer policy |
| SOME/IP | 16 MiB · `someip.tcp_max_message_size` | Message setting plus 1 MiB headroom, 17 MiB by default |

HTTP/1 and TLS message budgets accept 1 KiB–1 GiB or `off`; HTTP/1, TLS and HTTP/2 buffers accept
4 KiB–1 GiB or `off`. The existing SOME/IP message setting accepts 1 KiB–1 GiB. Its stored numeric values
continue to load. Applying the generic default explicitly (such as 64 KiB per message) caps every protocol.
Removing that override restores each protocol's defaults. Global `off` removes the global ceiling while
preserving protocol budgets and wire-format bounds. A message can never exceed its direction's effective buffer.

## Other input and resource boundaries

| Location | Class and effective bound | Decision or audit gap |
|---|---|---|
| [Stack dispatch](../../NetworkInspector.Core/Stack.cs) | INPUT, simultaneous synchronous calls | All stack-mediated dispatch shares `packet.maxProtocolDepth`. Direct application calls to a plugin's own methods are outside this boundary. |
| [Stream settings](../../NetworkInspector.Core/Reassembly/StreamReassemblyConfig.cs) | INPUT / RESOURCE, message and buffer sizes | The owner resolves its limits for each new stream. Protocol wire extents remain effective with configurable limits off. |
| [Fragment options](../../NetworkInspector.Core/Reassembly/FragmentReassemblyOptions.cs) | FACT for the IP extent of 65,535 bytes and format alignment. INPUT when a non-IP owner imposes a smaller resource ceiling. | Resolve policy at the owning protocol's setting. Keep representability and alignment checks when protection is off. |
| [Fragment admission](../../NetworkInspector.Core/Reassembly/FragmentReassembler.cs) | RESOURCE, retained fragment payload | Charge net growth after overlap accounting. Report eviction of an earlier datagram on the triggering packet. A duplicate at capacity can remain a no-op. |
| [Stream buffering](../../NetworkInspector.Core/Reassembly/SequenceStreamBuffer.cs) | RESOURCE. Buffered payload bytes indirectly bound the number of nonempty pieces. Contributor metadata, pooled capacity and scratch copies are additional. | Document what a byte ceiling measures. Validate ordering, retransmission and overlap at the exact limit. |
| [Value cache](../../NetworkInspector.Core/ValueCaches/ValueCache.cs) | UNBOUNDED by payload weight at a given row count. Byte arrays are copied, strings retained, chunks allocated by series. | The 40-byte estimate applies only to a restricted workload. Establish a byte-budget policy or explicitly accept variable retained memory. |
| [Packet index](../../NetworkInspector.Core/Index/PacketIndex.cs) and [effect history](../../NetworkInspector.Core/Collections/EffectStore.cs) | RETENTION. Lifetime follows capture or owner. Dense ids bound representability, while per-layer effects can retain variable payloads. | Owners need an explicit retention or spill policy if a memory guarantee is required. Evicting an old effect silently changes replay. No independent Core setting identified. |
| [2Q cache](../../NetworkInspector.Core/Cache/TwoQueueCache.cs) | RESOURCE at its owner. Caller chooses total weight or unbounded operation. Queue shares and ghost entries implement replacement. | Apply a registered limit where the application budgets capture data. The generic container has no universal physical unit. |
| [File source options](../../NetworkInspector.Core/Interfaces/IFileSourceOptions.cs) | RESOURCE. Nullable preload budget selects memory versus disk/mapping. Implemented by the source package. | Audit the budget at the source option. Preserve the distinct meaning of “never preload” through migration. |
| [Registry](../../NetworkInspector.Core/FrameInterfaceRegistry.cs), [stack registration](../../NetworkInspector.Core/StackBuilder.cs) | FACT, index ranges for host registrations. RESOURCE, interfaces from captures. | The last built stack owns the shared interface setting. A rejected stored Core limit produces a build warning. |

For the open boundaries above, an absent key, default and range means no Core declaration was found.
The audit makes no numerical policy decision for those boundaries.

## Representation, implementation and display bounds

| Location | Class and value | Reason |
|---|---|---|
| [Packet](../../NetworkInspector.Core/Packet.cs), [FieldBody](../../NetworkInspector.Core/Fields/FieldBody.cs) | FACT. 65,534 slots total including root, one slot reserved for a caught error. 32,767 lazy registrations. | Two 16-bit link sentinels and bit 15 (`_ExplicitInputBit`) selecting between the callback-only and explicit-input lazy tables. An independent user budget could only reduce this ceiling. |
| [Buffer keys](../../NetworkInspector.Core/Packet.Buffers.cs) | FACT. 255 additional buffers and a 24-bit offset within a buffer. | Packed key layout. A protocol that allocates derived bytes owns its byte limit. |
| [Field storage](../../NetworkInspector.Core/Fields/FieldStorage.cs), [pool](../../NetworkInspector.Core/Fields/FieldChunkPool.cs), [lazy table](../../NetworkInspector.Core/Fields/LazyPopulatorRegistry.cs) | TUNE. 16-slot chunks, 1,024-slot field slab, 64 retained follow-up slots, 1,024 pooled slots per thread. Packet-owned lazy callback and explicit-input arrays start at capacity 4 and double up to 32,767 combined slots. | Allocation, retention for reuse, and locality. Surplus field chunks can be reclaimed. These sizes do not reject a field. |
| [Ids](../../NetworkInspector.Core/Ids/ArrayIndexIdRange.cs), [registry](../../NetworkInspector.Core/FrameInterfaceRegistry.cs) | FACT. Array index range and invalid sentinel. TUNE. Geometric growth. | Growth must saturate at the runtime maximum before doubling overflows. A representable id does not guarantee sufficient physical memory. |
| [Field handles](../../NetworkInspector.Core/Fields/Field.cs) | FACT. 15-bit recycle generation and tree-mode bit. | A multiple of 32,768 recycles aliases a retained stamp. Exclusive recycle and handle lifetime are part of the API contract. |
| [Chunked stores](../../NetworkInspector.Core/Collections/ChunkedOuterArray.cs), [cache options](../../NetworkInspector.Core/ValueCaches/ValueCacheBuildOptions.cs) | TUNE. Chunk shifts 4–20, packed log default 14, cache default 12. | Allocation granularity, array addressability and setup validation. A full chunk leads to another chunk. |
| [Watch](../../NetworkInspector.Core/Fields/FieldWatch.cs), [iterators](../../NetworkInspector.Core/Fields/FieldIterators.cs), [value formatting](../../NetworkInspector.Core/Fields/FieldValueData.cs) | TUNE. Watch/probe linear threshold 16, DFS inline capacity 16, formatting stack threshold 64. | Larger inputs use bitsets, heap storage or formatting fallback. |
| [Dense dispatch](../../NetworkInspector.Core/DispatchCacheHelper.cs) | FACT / TUNE. Dense domains up to 65,536 keys. | An optimization for small protocol key spaces. Wider keys use a different lookup. |
| [Roaring containers](../../NetworkInspector.Core/Index/ArrayContainer.cs) | FACT / TUNE. 16-bit low key, 1,024 bitmap words, array threshold 4,096 and linear/SIMD cutover 32. | Encoding and search cost. Crossing a threshold changes representation. |
| [Codec](../../NetworkInspector.Core/Lz4Codec.cs) and [endian reader](../../NetworkInspector.Core/EndianReader.cs) | FACT / TUNE. Wire widths, match offsets, block constraints, hash table and caller-supplied spans. | Decompression writes into the provided output. The owner allocating that output must check its input-derived size. |
| [Fragment](../../NetworkInspector.Core/Reassembly/FragmentReassemblyOptions.cs) and [stream detectors](../../NetworkInspector.Core/Reassembly/LengthPrefixDetector.cs) | FACT. Length/offset field widths, alignment, signed serial-number arithmetic and header sizes. | Validate format and representability even with every user limit off. |
| [Export entry names](../../NetworkInspector.Core/Interfaces/ExportEntryName.cs), [counters](../../NetworkInspector.Core/Concurrency/SaturatingInterlocked.cs) | FACT. Portable path component bound, numeric saturation and invalid sentinels. | Filesystem interoperability and representable diagnostics. |
| [Random generator](../../NetworkInspector.Core/Xoroshiro128PlusPlus.cs) and [2Q metadata](../../NetworkInspector.Core/Cache/GhostSet.cs) | FACT / TUNE. Algorithm shifts and rotations, vector cutovers, initial capacities, queue shares. | These select an algorithm or internal representation. |

## Verification

[Core catalog tests](../../NetworkInspector.Core.Tests/CoreLimitsTests.cs) check all ten keys, defaults and registration,
sample holder changes, interface refusal, row limits and lazy expansion. [Fragment tests](../../NetworkInspector.Core.Tests/FragmentReassemblerTests.cs)
and [stream tests](../../NetworkInspector.Core.Tests/SequenceStreamBufferTests.cs) exercise the primitives.
[IP admission and replay](../../NetworkInspector.Protocols.Tests/BoundBufferLimitTests.cs) and
[TCP stream lifecycle](../../NetworkInspector.Protocols.Tests/Tcp/TcpStreamLifecycleTests.cs) exercise diagnostics through
the protocols that consume the settings. Raising a live limit does not repair previously lost cache rows or discarded fragments.
