<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Settings — reference

Exact grammars, constants, layouts, types, labels, and failure forms of `NetworkInspector.Settings`. Cited by
[setting](../../spec/requirements/setting.md).

## Name grammars

| Kind | Grammar | Refused examples |
|------|---------|------------------|
| Setting name | Non-empty ASCII C-style identifier segments separated by single `.`: each segment starts with `[A-Za-z_]` and continues with `[A-Za-z0-9_]*`; single-pass, culture-independent (`SettingNames.IsValidName`) | `""`, `.a`, `a.`, `a..b`, `1a`, `a.1b`, `a-b`, `ä` |
| Group name | Either `""` (the default group, stored in `default.json`) or a setting name with no upper-case ASCII letter (`[a-z_][a-z0-9_]*` per segment) and not equal to `default` (`SettingNames.IsValidGroupName`) | `default`, `App`, `net.Tls`, `.net`, `net.` |
| UI name | Non-empty Unicode text containing no Unicode control character (`U+0000`–`U+001F`, `U+007F`–`U+009F`), including `\t`, `\r`, `\n` (`SettingNames.IsValidUiName`) | `""`, `"Line\n2"`, `"Tab\there"`, `"\u0085"` |
| Description | UI/tooltip-safe prose of any length (empty allowed when present) allowing line breaks (`\n`, `\r`), `%`, `&`, punctuation, and Unicode text, while refusing all other Unicode control characters (category `Cc` excluding `\n` and `\r`: `\0`, `\t`, `\x07`, `\x1B`, `U+007F`, `U+0080`–`U+009F`; `SettingNames.IsValidDescription`) | `"a\0b"`, `"a\x1Bb"`, `"a\tb"`, `"a\u0085b"` |
| Device name | Stem before the first `.` (or the whole name when there is no `.`) equals `CON`, `PRN`, `AUX`, `NUL`, `COM1`–`COM9`, or `LPT1`–`LPT9`, ignoring ASCII letter case (`StorageNames.IsDeviceName`) | `CON`, `con.json`, `Aux.txt`, `lpt9`, `COM1.bak` (`COM0`, `COM10`, `CONSOLE` are not device names) |

Profile name validation (`ProfileNames.TryValidateSyntax`, syntax-only check in this exact order; layouts reserve no profile names because profiles live inside `profiles/`):

| Check order | Condition | Exact refusal string (`error`) |
|-------------|-----------|--------------------------------|
| 1 | Empty | `a profile name is needed` |
| 2 | Length > 256 characters | `at most 256 characters` |
| 3 | Any character outside ASCII `[A-Za-z0-9 ._-]` | `letters, digits, space, dot, dash, and underscore only` |
| 4 | First or last character is `' '` or `'.'` | `must not start or end with a space or a dot` |
| 5 | Matches OS device name | `{name} is reserved by the operating system` |

## Storage layout rules

| Part | Constant / default | Validation rules |
|------|--------------------|------------------|
| Application settings folder | `"application"` (`SettingsStorageLayout.ApplicationFolderName`) | Fixed constant; holds application-scoped settings under `<base>/application/` |
| Profiles parent folder | `"profiles"` (`SettingsStorageLayout.ProfilesFolderName`) | Fixed constant; holds every profile folder under `<base>/profiles/<storageName>/` |
| Profile mutation lock | `".profiles.lock"` (`SettingsStorageLayout.ProfilesLockFileName`) | Fixed constant at `<base>/.profiles.lock` |
| `ApplicationName` | required | Non-empty, not whitespace-only, at most `120` characters, plain file name: no `/`, `\`, `:`, `*`, `?`, `"`, `<`, `>`, `|`, no `..`, no control character, does not end in `' '` or `'.'`, not a device name |
| `LockFileName` | default `".settings.lock"` | Non-empty, checked before the leading-dot rule against `application`, `profiles`, and `.profiles.lock` (ignoring ASCII case), starts with `.`, does not end with `.json` (ignoring ASCII case), plain file name, differs from `OwnedManifestFileName` ignoring ASCII case |
| `OwnedManifestFileName` | default `".settings-owned"` | Same rules as `LockFileName`; differs from `LockFileName` ignoring ASCII case |

Layout equality: ordinal equality on `ApplicationName`, `LockFileName`, and `OwnedManifestFileName`.

## Storage name mapping

| Constant | Value | Meaning |
|----------|-------|---------|
| `StorageNames.MaxNameLength` | `256` | Maximum input length in UTF-16 code units |
| `StorageNames.MaxDirectLength` | `120` | Maximum length in UTF-16 code units kept unchanged when not a device name |
| `StorageNames.NameFileExtension` | `".name"` | Sidecar file `<storageName>.name` |
| Mapped prefix length | `100` | Leading UTF-16 code units (never splitting a UTF-16 surrogate pair) lower-cased (`ToLowerInvariant`) and trimmed of trailing `' '` and `'.'` |
| Max sidecar bytes | `1024` | Maximum UTF-8 byte length of a valid sidecar file |

Exact mapping rule (`StorageNames.ToStorageName`):

1. Refuse empty or `> 256` UTF-16 code units.
2. When length `<= 120` UTF-16 code units and not a device name, return `name` unchanged (direct name; `IsMapped` is `false`).
3. Otherwise (mapped name):
   - `prefix` = leading up to `100` UTF-16 code units (stepping back to `99` if index `99` is a high surrogate so a surrogate pair is never split), converted via `ToLowerInvariant()` and trimmed at the end of `' '` and `'.'`.
   - `hash` = 64-bit FNV-1a (`offset = 14695981039346656037`, `prime = 1099511628211`) over every UTF-16 `char` of `name.ToUpperInvariant()`, feeding low byte `(c & 0xFF)` then high byte `(c >> 8)`.
   - Result = `{prefix}~{hash:x16}` (16 lower-case hex digits). `IsMapped` recognizes any text ending in `~` followed by 16 lower-case ASCII hex digits (`0-9`, `a-f`).
4. Sidecar rules (`<parent>/<storageName>.name`):
   - Direct names write no sidecar and succeed immediately.
   - Sidecar read: reads up to `1,025` bytes with shared read/write/delete access; rejects `0` or `> 1,024` bytes, invalid UTF-8 (strict decoder, no BOM), `> 256` UTF-16 code units, or content where `ToStorageName(content) != storageName` (ordinal).
   - Sidecar write: if a valid sidecar already exists and differs ignoring case, refuses with `The name '{name}' collides with the existing name '{existing}' (same storage name '{storageName}').`; writes UTF-8 without BOM to a unique `.tmp` file and moves atomically.

## Setting types and activation modes

| `SettingType` | Numeric tag | Payload | Equality & hash |
|---------------|-------------|---------|-----------------|
| `Bool` | `0` | `bool` (`default(SettingValue)` is `Bool(false)`) | boolean value |
| `String` | `1` | `string` | ordinal character sequence |
| `F64` | `2` | `double` | 64-bit IEEE bit pattern (`NaN` with equal bits equals itself; `+0.0 != -0.0`) |
| `U64` | `3` | `ulong` | integer value |
| `I64` | `4` | `long` | integer value |
| `Bytes` | `5` | isolated `byte[]` | byte-for-byte equality |
| `Enum` | `6` | `(string Name, ulong Value)` | ordinal `Name` AND `ulong` `Value` |
| `BoolArray` | `7` | isolated `bool[]` | element-wise |
| `StringArray` | `8` | isolated `string[]` (non-null elements) | element-wise ordinal |
| `F64Array` | `9` | isolated `double[]` | element-wise 64-bit IEEE bit pattern |
| `U64Array` | `10` | isolated `ulong[]` | element-wise |
| `I64Array` | `11` | isolated `long[]` | element-wise |
| `Limit` | `12` | `LimitValue` (`Off` or non-negative `long`) | `Off == Off`, else count equality |
| `Path` | `13` | `String` payload (no separate value tag) | ordinal character sequence |
| `PathArray` | `14` | `StringArray` payload (no separate value tag) | element-wise ordinal |

Activation modes (`SettingActivation`): `Immediate = 0` (default), `SessionReset = 1`, `Restart = 2`.

## Path kinds, filters, and path value rules

`SettingPathKind`: `ExistingFile = 0`, `NewFile = 1`, `Folder = 2`, `FileOrFolder = 3`.

- Folder settings refuse non-empty `filters`; file-naming kinds require every filter to match `*.` + one or more ASCII `[A-Za-z0-9]` with no duplicates ignoring case.
- `allowRelative` applies to `Path` only (`PathArray` entries are always fully qualified).
- Value validation (`PathRules`, `SettingProblemKind.InvalidPath`, no disk access, never refuses UNC/network paths):
  - Rejects Unicode control characters (`Cc`).
  - Empty `""` is allowed as unset on single `Path`; refused inside `PathArray`.
  - Windows full qualification: `[A-Za-z]:\` or `[A-Za-z]:/`; UNC `\\server\share` or `//server/share` with non-empty server and share; device prefixes `\\?\...` or `\\.\...` with non-empty device segment (and for `\\?\UNC` / `\\.\UNC` ignoring case, only when `\server\share` follows — bare `\\?\UNC` and `\\?\UNC\` are refused).
  - Non-Windows full qualification: starts with `/`.
  - `PathArray` lexical duplicate detection: normalizes separators, resolves `.` and root-clamped `..`, strips trailing separators outside root, compares case-insensitively on Windows and ordinally elsewhere.

## Placeholders

- Allowed types: `String`, `F64`, `U64`, `I64`, `Bytes`, `Path`, and all six array types (`BoolArray`, `StringArray`, `F64Array`, `U64Array`, `I64Array`, `PathArray`).
- Disallowed types: `Bool`, `Enum`, and `Limit` (no placeholder parameter).
- Content rules: optional single-line hint; refused when empty, whitespace-only, or containing any Unicode control character (`Cc`) or line/paragraph separator (`U+2028`, `U+2029`).
- Never a value: never persisted, never applied, never returned by value accessors or formatters.

## Display labels

`SettingValue.ToString()`, `TryFormat(Span<char>, ...)`, and `TryFormat(Span<byte>, ...)` format culture-independent display labels (`True`/`False`, verbatim string, round-trip `double`, invariant integers, `off` or count for limits, `[{count} bytes]`, `{Name} ({NumericValue})`, and `[{count} bool|string|f64|u64|i64]`).

## Loader limits

Group: `"settings"` (file `settings.json`). `AllowOff = true` and `ReadOnly = false` on all five (`SettingsLimits.All`).

| Key | Unit | Default | Range | Title |
|-----|------|---------|-------|-------|
| `settings.maxFileSize` | `Bytes` | `64 MiB` (`67,108,864`) | `1 KiB` – `1 TiB` | `Largest settings file` |
| `settings.maxJsonDepth` | `Count` | `64` | `4` – `1,024` | `Deepest settings nesting` |
| `settings.folderLockTimeout` | `Duration` | `2 s` (`2,000` ms) | `100 ms` – `1 h` | `Settings folder lock wait` |
| `settings.maxGroupFiles` | `Count` | `1,024` | `1` – `1,000,000` | `Most settings files` |
| `settings.maxTextLength` | `Count` | `1,048,576` | `1` – `1,073,741,824` | `Longest value text` |

## Validation problems, text form, and JSON form

- `SettingValidation.Quote` / `QuoteMessage` sanitize untrusted text to at most `32` / `200` Unicode scalar values (`Rune`s, never splitting UTF-16 surrogate pairs), replacing `Cc` controls, `U+2028`, `U+2029`, bidi controls (`U+202A`–`U+202E`, `U+2066`–`U+2069`), and unpaired surrogates with `U+FFFD`, appending `…` when cut.
- `SettingValidation.Validate` checks type, float finiteness, inclusive bounds (`allowed {min} – {max}`), allowed enum numbers (`allowed: {names}`), path rules (`InvalidPath`), and limit rules (`the limit is read-only`, off rule, range), prefixing array failures with 1-based `element {i}: `.
- `SettingValueText` parses and formats all setting types culture-independently, enforcing `settings.maxTextLength` before allocating and round-tripping every formatted value (using JSON array form for `PathArray` formatting).
- `SettingValueJson` reads and writes JSON forms (base64 bytes, `{"name", "value"}` enums with numeric-authoritative canonicalization and `EnumNameMismatch` warning, base-unit integer or `"off"` for limits, numeric strings for 64-bit integers).
- `JsonConfigFile` confines external JSON paths both lexically and after resolving symlinks/junctions to the canonical `baseDirectory`, enforces `settings.maxFileSize` and `settings.maxJsonDepth` (with `JsonDepthProbe` clamping closing brackets at `0`), and reports only the safe file name label.

## Load warnings and registration results

`SettingLoadResult`: `NoPersistedValue`, `Success`, `TypeMismatch`, `DeserializationError`, `OutOfRange`.
`SettingsLoadWarningKind`: `InvalidGroupName`, `TypeMismatch`, `OutOfRange`, `DeserializationError`, `InvalidGroupFileShape`, `InvalidGroupFileSyntax`, `EnumNameMismatch`, `ExternalConfigUnavailable`, `FileTooLarge`, `JsonTooDeep`, `TooManyGroupFiles`, `WrongGroupFile`.

## Folder storage, manifest, temporary files, and lock

- Group files `<stem>.json` (`default.json` for `""`): UTF-8 JSON object without BOM, opened with `FileShare.Read | FileShare.Delete`, written via `<target>.<32-lower-hex>.tmp` and replaced atomically (`SettingsFileAccess.ReplaceFile`).
- Ownership manifest (`<folder>/<layout.OwnedManifestFileName>`): plain `*.json` file names one per line; size-bounded by `settings.maxFileSize`.
- Folder lock (`<folder>/<layout.LockFileName>`): exclusive file lock with `1`–`64 ms` backoff up to `settings.folderLockTimeout`.
- Unbounded JSON depth when `settings.maxJsonDepth` is `off`: `1,000,000`.

## Pluggable persistence stores

- `ISettingsStore` / `ISettingsStoreLock` / `SettingsStoreReadResult` (`NotFound`, `Found`, `TooLarge`): decouple `SettingsManager` persistence from direct filesystem calls so tests, embedded hosts, and non-filesystem runtimes can inject custom backends via `new SettingsManager(ISettingsStore, ...)` or `SettingsManagerFactory.Create(ISettingsStore, ...)`.
- `FileSettingsStore`: filesystem implementation wrapping a `StoragePath` and `SettingsStorageLayout` (lazy directory creation on write, shared bounded reads, atomic temporary-file replacement, cross-process folder lock, and 32-hex `.tmp` cleanup).
- `MemorySettingsStore`: thread-safe in-memory implementation supporting shared access across managers, FIFO synchronous/asynchronous exclusive write locks honoring `settings.folderLockTimeout` and cancellation, transactional staging (disposing a lock without `Commit()` rolls back staged mutations), and confined relative-path external configuration payloads without touching disk.
- Store boundary rules: group file names must be plain `*.json` names with no path separators, traversal, or control characters; non-filesystem stores never fall back to host disk paths during `TryLoadReferencedJsonConfig`.

## Similarity ranking

`SettingsManager.SuggestNames` ranks registered names outside the lock in three tiers: tier `0` case-insensitive prefix, tier `1` case-insensitive Levenshtein distance `<= max(2, query.Length / 4)`, tier `2` non-empty last dot-segment substring ignoring case, ties broken ordinally.

## Path resolution, referenced configuration, and profiles

- `SettingsManagerFactory`: `ResolvePath` (`<base>` or `<base>/profiles/<storageName>`), `ResolveApplicationPath` (`<base>/application`), `Create`, and `CreateApplication`.
- `SettingsManagerExtensions.TryLoadReferencedJsonConfig`: loads external JSON referenced by a `String` or `Path` setting under the manager's storage path (or `AppContext.BaseDirectory`), enforcing live `settings.maxFileSize` and `settings.maxJsonDepth`.
- `SettingsProfiles`: manages profile folders exclusively under `<base>/profiles/` serialized by `<base>/.profiles.lock`; fails closed naming the offending path when `<base>` or `<base>/profiles` is a regular file or broken link; never swallows I/O errors in listing; skips symlinks/reparse points during listing and recursive copy; refuses deleting the last remaining profile.
