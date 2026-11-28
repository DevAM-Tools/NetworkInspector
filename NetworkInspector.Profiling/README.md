<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# NetworkInspector.Profiling

Build the profiling executable with `dotnet build NetworkInspector.Profiling -c Release`. Run it with `--list` for the available workloads.

## A/B measurement

Run the candidate with `--ab <baselineExe> --set <scenario,...> --repeat 5 --out ab.csv`. An A/A run uses two copies
of the same build and measures the noise floor. Give both builds the same affinity and warm-up and measurement durations.
Keep builds, tests and other measurement batches outside the timed runs.

```powershell
NetworkInspector.Profiling.exe --report ab.csv --noise aa.csv --statistic best --stable 0.10 --min-improvement 0 --out report.md
```

The default report uses medians. With `--statistic best`, the report uses the fastest run from each variant for throughput,
allocations, retention, GC collections per million work units and the fraction of the timed interval spent in GC pauses.
It also lists median throughput. A variant is stable when its two fastest throughputs differ by at most the chosen
fraction of the fastest. Both variants must be stable for a scenario to enter the gate.

Exit 0 indicates a pass, 1 an input error, 3 a failed gate and 4 a gate that needs more measurements. A measured failure
takes precedence over an unstable scenario. Rerun unstable scenarios in a separate batch, then combine matching CSV
schemas with `--report ab.csv,retry.csv`. For a fair comparison, merge only batches using the same binaries and settings.

| Workload | What it measures |
| --- | --- |
| `packet-shared-readers-4` | Four readers open deferred containers on a sealed packet and walk its fields. Checks every walk against a serial replay. |
| `packet-shared-readers-8` | The same workload with eight readers. Idle readers join the walks when there are fewer containers than readers. |
| `packet-rolling-retention` | Fresh mixed frames with a 10,000-packet FIFO, natural collections, per-packet latency and retained bytes per kept packet. |

The shared-reader throughput includes parsing and worker synchronization. The per-reader latencies isolate opening and
a subsequent fully expanded walk. Latency percentiles are upper histogram boundaries. Rolling retention records individual
runtime pause snapshots, the maximum observed pause and gaps in the collection indices. The A/B runner prints these
details with the variant and run number, so its console log can be kept alongside the CSV.

Each `store-sparse` unit represents one **kept** packet. The workload parses 200,000 packets and keeps every
1,000th packet. Its allocation per unit includes work on all 1,000 parses. Its retained bytes per unit describe the
200 packets that stay reachable after collection. In the rolling workload each incoming packet is one unit and the last
10,000 packets stay reachable. Compare each workload with its own reference.

## Field digest

Generate captures with `--write-golden-inputs <dir>`, then run `--write-field-digest <dir> --out <file>`.
The writer processes each pcap or pcapng file in ordinal order and writes three sections per frame. The first section
records the materialized tree, sibling positions, types, values, display text, representations and error count.
The next sections record a tree-free expand-all observer and the typed payload, display-text and representation cache rows.
Each view gets its own protocol stack and reads the full input in capture order. Compare the resulting UTF-8 files byte for byte.
