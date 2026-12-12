<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Tests — Exporters (human and interchange formats: Text, CSV, JSON)

### TEST-EXPORTERS-TEXT-FORMAT

- **Proves:** REQ-EXPORTERS-TEXT-FORMAT
- **Class:** happy
- **Layer:** integration
- **Content:** Verify `TextExporter` across all four `TextDetailLevel`s (`Line`, `Summary`, `Standard`, `Full`) and all three `ExportShape`s (`Hierarchy`, `SelectedFields`, `AllFields`): compare every field line against `Field.ToString()`, verify `Line` mode omits packet info when `ExportContent.Info == false`, verify opt-in `Frame bytes (n):` and `Buffer <i> (<n>):` 16-byte hex dumps, verify `export.maxTextLength = LimitValue.Off` and `16,777,216` on `FieldType.Bytes` (zero integer overflow), verify C0/DEL/C1/`U+2028`/`U+2029` and Unicode bidi controls (`U+202A`–`U+202E`, `U+2066`–`U+2069`, `U+200E`, `U+200F`, `U+061C`) are escaped on capture text, verify iterative `export.maxNestingDepth`, and verify valid empty output creation on 0 packets.
- **State:** active · **Status:** ✅

### TEST-EXPORTERS-CSV-FORMAT

- **Proves:** REQ-EXPORTERS-CSV-FORMAT
- **Class:** trust-boundary
- **Layer:** integration
- **Content:** Verify `CsvExporter` delimiter validation (rejecting non-ASCII, NUL, CR, LF, `"`), valid empty export creating the file with configured UTF-8 BOM and header row and 0 data rows, default-on and opt-out formula neutralization (`=`, `+`, `-`, `@`, `\t`, `\r` prefixed with `'` across `Info`, string fields, `custom_text`, and `custom_representation`, while leaving signed numeric `I64`/`F64` values unprefixed), all four layouts (packet rows, `SelectedFields` wide with occurrence separator, `AllFields` long, `Hierarchy` tree with iterative `export.maxNestingDepth`), refusal of `FrameBytes` and `Buffers` on `AllFields`/`Hierarchy` at `Build()`, packet-0 `StackMismatch` creating no file, and distinct absent (unquoted empty) vs present empty (`""`) text cells.
- **State:** active · **Status:** ✅

### TEST-EXPORTERS-JSON-FORMAT

- **Proves:** REQ-EXPORTERS-JSON-FORMAT
- **Class:** happy
- **Layer:** integration
- **Content:** Parse `JsonExporter` output with `JsonDocument.Parse` across all four styles (`Compact`, `Pretty`, `Array`, `Lines`) and all three shapes (`Hierarchy`, `SelectedFields`, `AllFields`): verify valid empty export (`[]\n` for `Compact`/`Pretty`/`Array`; valid 0-byte file for `Lines`), `NaN`/`±Infinity` -> `null`, 64-bit integers, opt-in Base64 `frame_bytes` and `buffers`, consistent `Pretty` formatting in `FlatWriter` (indented `buffers` and `: ` spacing on all keys), `Compact` repeated containers/plain fields emitting zero bogus `SameFlags` bits for absent texts/values and settling deferred `FieldType.String`, packet-0 `StackMismatch` creating no file, iterative `export.maxNestingDepth`, and broken-invariant value-accessor handling never emitting malformed JSON.
- **State:** active · **Status:** ✅
