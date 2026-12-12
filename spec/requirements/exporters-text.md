<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Requirements — Exporters (human and interchange formats: Text, CSV, JSON)

**Purpose:** Specify the three human-readable and interchange packet exporters (`TextExporter`, `CsvExporter`,
`JsonExporter`) covering all detail levels, tabular layouts, JSON styles, content shapes, security neutralizations,
display-line fidelity, and deterministic valid empty outputs.
**Consumers:** Library developer and CLI user (inspects packets in terminals or logs, loads tabular fields into
spreadsheets or data frames, or streams structured JSON / NDJSON into tools and scripts).
**Not for:** Raw frame capture formats (covered by [exporters-capture](exporters-capture.md)) or binary/columnar
analytical formats (covered by [exporters-columnar](exporters-columnar.md)).

## User stories

- As a developer inspecting captures in a terminal or log, I export packets as single-line summaries or indented trees
  with safe escaping of control and bidirectional characters and an optional non-overflowing text-length bound. →
  REQ-EXPORTERS-TEXT-FORMAT
- As an analyst opening exports in spreadsheets or Python/pandas, I export packet rows, wide selected fields, long
  field rows, or tree rows to RFC 4180 CSV with default-on formula neutralization and distinct empty vs absent cells. →
  REQ-EXPORTERS-CSV-FORMAT
- As an automation engineer, I export packets as Pretty, Compact, Array, or NDJSON (`Lines`) JSON with exact
  same-as-previous flags, consistent formatting, valid empty outputs, and safe non-recursive nesting bounds. →
  REQ-EXPORTERS-JSON-FORMAT

### Human and interchange format specifications

- **REQ-EXPORTERS-TEXT-FORMAT** — `TextExporter` shall write UTF-8 human-readable packet output over `IExportTarget`
    ([exporters reference § Text](../../docs/reference/exporters.md#text)):
    (a) **Detail levels and shapes:** supports `TextDetailLevel` (`Line`, `Summary`, `Standard`, `Full`) and all three
    `ExportShape`s (`Hierarchy` indented 2 spaces per level via iterative `FieldTreeCursor` enforcing
    `export.maxNestingDepth`; `SelectedFields` iterating staged entries in `O(selected + entries)` via `RowFieldStage`
    `FirstIndex`/`Next` slot chains; `AllFields` writing `name[occurrence]=<line>`); in `TextDetailLevel.Line`, honors
    `ExportContent.Info` (writing the packet summary info only when `Info == true`);
    (b) **Display-line fidelity & opt-in dumps:** builds every field line with the canonical display-line rule matching
    `Field.ToString()` (custom text alone when set; else UI name for `FieldType.None`; else `UiName: repr_or_value`),
    and writes opt-in 16-byte-per-line hex dumps for `FrameBytes` (`Frame bytes (n):`) and `Buffers` (`Buffer <i> (<n>):`)
    after the packet's field lines;
    (c) **Text-length limit (`export.maxTextLength`) & overflow safety:** truncates custom text or value text (never the
    registered UI label) with trailing `"…"` according to `export.maxTextLength` (`LimitValue.Off` disables truncation;
    never using `0` to mean off), computing visible `FieldType.Bytes` count in 64-bit arithmetic
    (`Math.Min(span.Length, ((long)maxLen + 1L) / 3L)`) so large ceilings never overflow signed 32-bit `int`;
    (d) **Terminal/log safety & scratch growth:** escapes `\\`, C0 (`0x00..=0x1F`), DEL (`0x7F`), C1 (`0x80..=0x9F`),
    line separators (`U+2028`, `U+2029`), and Unicode bidirectional controls (`U+061C`, `U+200E`, `U+200F`,
    `U+202A`–`U+202E`, `U+2066`–`U+2069`) on capture text (never leaving raw bidi overrides), regrows internal UTF-8
    scratch geometrically, and creates a valid empty output on `OnFinish()` when zero packets were written.
  - **Done when:** Tests verify every `TextDetailLevel` × `ExportShape` combination against canonical `Field.ToString()`
    lines, `Content.Info == false` in `Line` mode, `maxTextLength = LimitValue.Off` and `maxTextLength = 16,777,216` on
    `FieldType.Bytes`, bidi-control escaping, iterative `export.maxNestingDepth`, opt-in frame/buffer dumps, and valid
    empty output creation.
  - **State:** active · **Met:** ✅
  - **Built in:** [`TextExporter.cs`](../../NetworkInspector.Exporters/Text/TextExporter.cs)
  - **Proof:** test

- **REQ-EXPORTERS-CSV-FORMAT** — `CsvExporter` shall write RFC 4180 UTF-8 CSV over `IExportTarget`
    ([exporters reference § CSV](../../docs/reference/exporters.md#csv)):
    (a) **Framing & empty export:** supports configurable single-byte ASCII delimiter (default `,`, rejecting non-ASCII,
    NUL, CR, LF, and `"`), optional UTF-8 BOM (default `true`), optional header row (default `true`), and **always
    creates the output file on `OnFinish()`** — writing the configured BOM and header row with zero data rows when
    zero packets were written;
    (b) **Formula neutralization (secure by default):** prefixes cells starting with `=`, `+`, `-`, `@`, `\t`, or `\r`
    in `Info`, `FieldType.String` field cells, `custom_text`, and `custom_representation` (including wide joined string
    cells) with `'` when `WithFormulaNeutralization` is enabled (default `true`, opt-out via
    `WithFormulaNeutralization(false)`), while leaving signed numeric `I64`/`F64` values unprefixed;
    (c) **Layouts & content validation:** supports packet-row mode (`CsvColumnKind`: `PacketId`, `Timestamp`, `Info`,
    `FrameBytes` uppercase hex, `Buffers` `<index>:<HEX>` joined by `;`, plus field columns), `SelectedFields` wide
    layout (configurable occurrence separator), `AllFields` long layout, and `Hierarchy` tree layout (`node_id`,
    `parent_node_id`, `custom_text` via iterative `export.maxNestingDepth`), rejecting `FrameBytes` and `Buffers` on
    multi-row-per-packet layouts (`AllFields`, `Hierarchy`) at `Build()`, preserving distinct absent text (unquoted
    empty cell) vs present empty text (`""`), and validating `StackMismatch` and `TargetPacketCount` **before** opening
    output on packet 0.
  - **Done when:** Tests verify delimiter validation, BOM + header-only empty export on 0 packets, default-on and
    opt-out formula neutralization, all four layouts (packet rows, wide, long, hierarchy), refusal of `FrameBytes` /
    `Buffers` on `AllFields`/`Hierarchy`, zero file creation on packet-0 `StackMismatch`, and absent vs `""` quoting.
  - **State:** active · **Met:** ✅
  - **Built in:** [`CsvExporter.cs`](../../NetworkInspector.Exporters/Csv/CsvExporter.cs)
  - **Proof:** test

- **REQ-EXPORTERS-JSON-FORMAT** — `JsonExporter` shall write strictly valid RFC 8259 UTF-8 JSON over `IExportTarget`
    ([exporters reference § JSON](../../docs/reference/exporters.md#json)):
    (a) **Styles & empty export:** supports `JsonExportFormat.Compact`, `Pretty`, `Array`, and `Lines` (NDJSON/JSONL)
    across all three `ExportShape`s (`Hierarchy`, `SelectedFields`, `AllFields`), always creating a valid output file on
    `OnFinish()` with zero packets (`[]\n` for `Compact`/`Pretty`/`Array`; valid 0-byte NDJSON file for `Lines`);
    (b) **Value & text fidelity:** escapes all RFC 8259 string controls (via `SimdEscape`), emits `NaN` and `±Infinity`
    floats as `null`, emits 64-bit integers verbatim, writes opt-in `frame_bytes` (standard Base64 with padding, `""`
    for empty frame) and `buffers` (`[{"index":i,"bytes":"<Base64>"}]`), formats `Pretty` output consistently across
    both hierarchy and flat shapes (including indented `buffers` and `: ` spacing on every key in `FlatWriter`), and
    throws a broken-invariant exception (rolling back/skipping the packet cleanly rather than emitting malformed JSON)
    if a `TryGetAs*` accessor in `JsonHelpers.WriteFieldValue` ever returns `false`;
    (c) **Compact same-as-previous & nesting safety:** `Compact` tracks field definitions (`NA`, `UI`, `TY`) once per
    document (enforcing one-stack `StackMismatch` **before** opening output on packet 0) and uses the unified typed
    `PreviousFieldValueStore` (settling deferred `FieldType.String` values and **never** setting `SameFlags` bits for
    absent texts or `FieldType.None` containers); all hierarchy styles traverse iteratively respecting
    `export.maxNestingDepth`.
  - **Done when:** Tests validate every output with `JsonDocument.Parse` across all 4 styles × 3 shapes, empty exports,
    `Compact` repeated containers/plain fields emitting zero bogus `SameFlags`, `Pretty` `FlatWriter` formatting
    including `buffers`, `NaN`/`Infinity` -> `null`, packet-0 `StackMismatch` creating no file, and iterative
    `export.maxNestingDepth`.
  - **State:** active · **Met:** ✅
  - **Built in:** [`JsonExporter.cs`](../../NetworkInspector.Exporters/Json/JsonExporter.cs), [`CompactWriter.cs`](../../NetworkInspector.Exporters/Json/CompactWriter.cs), [`PrettyWriter.cs`](../../NetworkInspector.Exporters/Json/PrettyWriter.cs), [`ArrayWriter.cs`](../../NetworkInspector.Exporters/Json/ArrayWriter.cs), [`FlatWriter.cs`](../../NetworkInspector.Exporters/Json/FlatWriter.cs)
  - **Proof:** test
