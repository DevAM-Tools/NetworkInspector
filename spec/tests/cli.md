# CLI tests

### TEST-CLI-STOP-GRACEFUL

- **Proves:** REQ-CLI-STOP-GRACEFUL
- **Class:** happy
- **Layer:** integration
- **Content:** Trigger the first stop signal through the CLI stop seam after 3 records during `ni convert` (`pcapng`, `blf`) and `ni export` (`json`, `parquet`, `duckdb`, and `stdout`) on both an unbounded in-memory `live:` source and a 100-frame `random:` source, plus a `--split-count 2` run stopped after 3 records. Verify standard error prints the stopping notice and stop summary, the exporter's write/finish token remains uncancelled so `OnFinish` completes and publishes a valid 3-record output (and in the split run keeps completed split 1 of 2 records plus finalized partial split 2 of 1 record), plugins stop cleanly, and exit code is `0`. Also trigger the first stop signal before any record matches `--filter` (`0` written records) on a file output, an `--overwrite` output over an existing file, and `stdout`: verify no new file is created, `stdout` receives `0` bytes, and the existing `--overwrite` file retains its original bytes. Catches first `Ctrl+C` deleting open outputs, cancelling batched `OnFinish` mid-flush, or overwriting existing files with empty runs.
- **State:** active · **Status:** ✅

### TEST-CLI-STOP-FORCE

- **Proves:** REQ-CLI-STOP-FORCE
- **Class:** error
- **Layer:** integration
- **Content:** Run `ni convert` and `ni export --overwrite` over a pre-existing destination file with `ManualTimers` and a plugin exporter or plugin stop that blocks past one second after the first stop signal. Advance the clock one second and verify standard error prints one waiting line naming the active shutdown step and stating that pressing `Ctrl+C` again ends the process at once; send the second stop signal and verify the run finishes within one second with exit code `130`, prints one line on standard error naming the interrupted step, and leaves the pre-existing `--overwrite` destination file intact with its original content rather than publishing an unfinalized staging file. Catches a hung CLI shutdown that ignores a second `Ctrl+C` or clobbers an existing output during forced abort.
- **State:** active · **Status:** ✅

### TEST-CLI-EXPORT-STDOUT

- **Proves:** REQ-CLI-EXPORT-STDOUT
- **Class:** happy
- **Layer:** integration
- **Content:** Run `ni export` in `CliSandbox` without `-o` (asserting default `text:level=line`), with explicit `-f text` without `-o` (asserting `text`'s default `level=standard`), with `-o - -f json` (asserting `style=compact`), and with `-o -` across `csv:fields=ip.src;udp.dstport`, `pbf`, and the `SampleText` plugin stream exporter alongside `--filter`, `-n`, `--verbose`, and `--progress 1`. Verify an observing `OutStream` sees a flush after every written packet, `stdout` carries zero diagnostic, `--verbose`, `--progress`, warning, or summary bytes (all go to `stderr`), a `--filter` matching zero packets writes `0` bytes to `stdout` and exits `0`, and a `stdout` stream throwing `IOException` mid-stream writes one error line to `stderr` without a stack trace and exits `3`. Catches buffered `stdout` output stalling live pipes, diagnostic lines polluting `stdout`, empty headers on 0 matches, or unhandled `BrokenPipe` stack traces.
- **State:** active · **Status:** ✅

### TEST-CLI-CONVERT-STDOUT

- **Proves:** REQ-CLI-CONVERT-STDOUT
- **Class:** happy
- **Layer:** integration
- **Content:** Run `ni convert` in `CliSandbox` with `-o -` across default `pcapng`, `blf`, and `asc` over in-memory `live:interface=eth0,count=3` and synthetic CAN frames. Verify an observing `OutStream` sees a flush after every written frame, the `pcapng` standard-output bytes parse back through `PcapngSource` as 3 intact frames with preserved interface metadata while all diagnostics stay on `stderr`, a `--filter` matching zero frames writes `0` bytes to `stdout` and exits `0`, a `stdout` stream throwing `IOException` mid-stream writes one error line to `stderr` without a stack trace and exits `3`, and `ni convert` without `-o` exits `1` naming `-o` / `--output` on `stderr`. Catches accidental binary terminal dumps when `-o` is omitted, un-flushed BLF/ASC stream output, or non-empty `stdout` on zero matching frames.
- **State:** active · **Status:** ✅

### TEST-CLI-TEXT-LINE

- **Proves:** REQ-CLI-TEXT-LINE
- **Class:** trust-boundary
- **Layer:** unit
- **Content:** Export packets whose protocol summary text exceeds 256 characters and contains C0, DEL, C1, and backslash characters (`\r`, `\n`, `\t`, `\u001b`, `\u007f`, `\u009b`, `\\`) through both `TextExporter` (`TextDetailLevel.Line`) and `ni export -f text:level=line --verbose`. Verify `--verbose` logs `parse: packet only, no tree`, each packet produces one single line `<packetNumber>  [<timestamp>]  <frameLength> B  <escapedInfo>\n` containing zero raw control or C1 CSI sequences and truncated at 256 escaped characters plus `…`, `truncate=0` (`WithMaxTextLength(0)`) writes the complete escaped summary without `…`, and `frames=true` / `buffers=true` append hex dump blocks without requiring a field tree. Catches terminal escape injection via crafted packet summaries, unbounded line lengths, or unnecessary field-tree construction in `level=line`.
- **State:** active · **Status:** ✅

### TEST-CLI-JSON-LINES

- **Proves:** REQ-CLI-JSON-LINES
- **Class:** happy
- **Layer:** unit
- **Content:** Export packets through both `JsonExporter` (`JsonExportFormat.Lines`) and `ni export -o - -f "json:style=lines,fields=ip.src;udp.dstport"` across `Hierarchy`, `SelectedFields`, and `AllFields` shapes (including `info`, `frames=true`, `buffers=true`, `text`, and `repr`), across `0` packets, `3` packets, and an unbounded source stopped after `2` packets by the first stop signal. Verify `0` packets writes `0` bytes, and `K >= 1` packets writes exactly `K` `\n`-terminated lines where every line parses independently with `JsonDocument.Parse` and the output contains no outer `[` / `]` brackets or inter-packet commas. Catches `[\n...\n]\n` array wrappers breaking `jq` / NDJSON consumers or non-empty output on zero packets.
- **State:** active · **Status:** ✅

### TEST-CLI-STDOUT-REFUSALS

- **Proves:** REQ-CLI-STDOUT-REFUSALS
- **Class:** error
- **Layer:** integration
- **Content:** Run `ni export` and `ni convert` targeting `stdout` (`-o -`, plus omitted `-o` on `ni export`) with `-f duckdb`, `-f parquet`, a file-only plugin exporter, `--split-size 10`, `--split-count 10`, and `--overwrite`, passing a source probe that records whether any source was opened. Verify every case exits `1` without opening any source and writes an error line to `stderr` naming `duckdb`, `parquet`, the file-only plugin format, `--split-size`, `--split-count`, or `--overwrite`. Catches late failures after opening live capture handles or silent acceptance of file-only flags on `stdout`.
- **State:** active · **Status:** ✅

### TEST-CLI-LIVE-DOCS

- **Proves:** REQ-CLI-LIVE-DOCS
- **Class:** happy
- **Layer:** integration
- **Content:** Execute as compiled `Sync:`-paired test bodies (without reading Markdown prose at test time) every worked CLI and C# sample added for live `stdout` packet inspection (`ni export live:interface=any,count=3`, `ni export ... -f text:level=line`, `ni export ... -o - -f "json:style=lines,fields=ip.src;udp.dstport"`, `ni convert live:interface=any,count=3 -o -`, `LiveSource.TryOpen("any", ...)` via `TryOpenCore`, and first-signal `Ctrl+C` preserving captured output), and verify `ni convert --help` and `ni export --help` document `-o -`, omitted `-o` on `export`, `text:level=line`, `json:style=lines`, and `live:interface=any` with zero claims that `stdout` is unsupported or that the first `Ctrl+C` deletes open outputs. Catches drifted CLI/C# documentation samples or stale `--help` lines.
- **Out:** Markdown prose in READMEs and guides — verified by the Step 5 Sync check and Step 5R review (`tech-docs.md` § Sync check; repository hygiene forbids tests that read Markdown prose).
- **State:** active · **Status:** ✅
