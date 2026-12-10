<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Decision — Vendored files come once from one public source and are recorded with their digest

**Status:** accepted

**Context:** Some files of the repository are not code and not packages: the standard license texts that the license build
tool fills in offline, and (later) fonts and icons. A build must not fetch them, and a text taken from a package cache or another
machine-specific path would make the output depend on the build machine.

**Decision:** Each such file is fetched once from one public source at a fixed version, saved with LF line ends, and recorded
below with its source, version, license, and SHA-256 of the fetched and of the shipped file. A changed file is a changed decision.

**Rejected:** Reading a text from the NuGet package cache at build time — its path and content are machine specific · Fetching
at build time — builds must work offline.

**Consequences:** Updating a vendored file means fetching it again, checking the digest of the source, and updating this record
and the test constants (`StandardTextsTests`, `Sync:`).

## Standard license texts

Source: SPDX license list data, tag `v3.29.0`, `https://raw.githubusercontent.com/spdx/license-list-data/v3.29.0/text/{id}.txt`.
Shipped in [`NetworkInspector.Licensing.Build/texts/`](../../NetworkInspector.Licensing.Build/texts/), packed to `tools/texts/`.
The holder line of `MIT`, `BSD-3-Clause`, `BSD-2-Clause`, and `ISC` is replaced by `{holder}`; `Apache-2.0` carries `{holder}` below the header and omits the non-normative `APPENDIX: How to apply` boilerplate (avoiding unpopulated `[yyyy] [name of copyright owner]` placeholders); `Zlib` carries `{holder}` below the title.

| File | License | SHA-256 of the fetched file | SHA-256 of the shipped file (LF) |
|------|---------|-----------------------------|----------------------------------|
| `MIT.txt` | MIT | `b05785f9f18e6716bab63424b11454513b9943a222595b70411009202fc592b5` | `e8b54ebf5cd9d0ced306ca53044a6921051423c367c2774a9e9701ecd23f2a2e` |
| `Apache-2.0.txt` | Apache-2.0 | `074e6e32c86a4c0ef8b3ed25b721ca23aca83df277cd88106ef7177c354615ff` | `f839dcfee55364667842a490c13ddf891b287775be726771d418dc7ab31d1101` |
| `BSD-3-Clause.txt` | BSD-3-Clause | `5a93d5831e1297ab10fe643e1a631e83be392896da14ee2951285a79012df69d` | `e97c73292cf9b08efb64b6513f8fc73c9890fe7abcea17fddfa23e2e1e023cf9` |
| `BSD-2-Clause.txt` | BSD-2-Clause | `f32fb3b417a194167cfad068223fc975ba96c5960513a10f66a3c28720aec1df` | `c4110b1eacc548d5be63e795aef15f0279f22b5e5688878f63f5776b4cb36089` |
| `ISC.txt` | ISC | `521c6f0ed8e64736684f89843d16a4df6b4b7449acbcfc6ca6630a3037ca8c53` | `e2388d05cfe1df4b3bddbf4be25838a7e3061f9ea20488463500195126ff8cc3` |
| `Zlib.txt` | Zlib | `bfb1112d49db5b1daecdfef24bd7e2f3ea0bafb33aa67aa0ab51e2bf8407c03d` | `546870fe787b1db2107e4b33244a53a0fbead4f9b3b245dbaec93ff6107c9414` |

**Enforced in:** `StandardTextsTests.TheSixShippedTextsMatchTheirRecordedSha256` in
[StandardTextsTests.cs](../../NetworkInspector.Licensing.Tests/StandardTextsTests.cs).

## Fonts and icons

**Context:** The window must work offline (loopback only) and look the same on every machine: one monospace face and one icon
set, available without a network font or an icon service.

**Decision:** JetBrains Mono v2.304 (regular and bold woff2, OFL-1.1) and the icons of Lucide 1.73.0 (ISC) are
vendored once. Both are license assets of `NetworkInspector.BaseApp` (`NiLicenseAsset`), so every application lists them.

**Decision (complete icon set):** Every icon of the archive (`package/icons/*.svg`, 2,359 files) is bundled
by its Lucide name, so applications and plugins name any of them without adding an icon. A one-off file-based C# app (not kept in
the repository) checked the archive's SHA-256, took the inner SVG elements of each file verbatim (each element line trimmed, the
elements joined without a separator, no `svg` wrapper), and wrote them into one JSON object sorted by name:
[`Components/Shared/Icons/lucide-1.73.0.json`](../../NetworkInspector.BaseApp/Components/Shared/Icons/lucide-1.73.0.json), LF
line ends, an embedded resource that `Icons` reads once per process at the first lookup. The 48 drawings the base used before
keep their names and their exact text. Every drawing passes the check of an application icon (`ApplicationIconCheck`) in a test,
so a drawing with active content fails the tests before it ships. Nothing else of the archives is kept.

**Rejected:** A system font stack with hand-drawn icons — inconsistent across systems and icons without a source · One C# constant
per drawing (as for the first 48) — about 2,400 constants in the assembly's metadata, for drawings most runs never show · A subset
chosen by the base — every application or plugin would need `AddIcon` for an icon the archive already has.

| File | Source | Version | License | License file | SHA-256 |
|------|--------|---------|---------|--------------|---------|
| `JetBrainsMono-2.304.zip` (archive) | https://github.com/JetBrains/JetBrainsMono/releases/download/v2.304/JetBrainsMono-2.304.zip | 2.304 | OFL-1.1 | `OFL.txt` | `6f6376c6ed2960ea8a963cd7387ec9d76e3f629125bc33d1fdcd7eb7012f7bbf` |
| `wwwroot/fonts/JetBrainsMono-Regular.woff2` | archive `fonts/webfonts/` | 2.304 | OFL-1.1 | `JetBrainsMono-OFL.txt` | `a9cb1cd82332b23a47e3a1239d25d13c86d16c4220695e34b243effa999f45f2` |
| `wwwroot/fonts/JetBrainsMono-Bold.woff2` | archive `fonts/webfonts/` | 2.304 | OFL-1.1 | `JetBrainsMono-OFL.txt` | `c503cc5ec5f8b2c7666b7ecda1adf44bd45f2e6579b2eba0fc292150416588a2` |
| `Licenses/JetBrainsMono-OFL.txt` | archive `OFL.txt` | 2.304 | OFL-1.1 | itself | `30f0c136e3c88e422d0791acd97238870f9054a9729bc34cf2ff0d4ed8cac4ad` |
| `lucide-static-1.73.0.tgz` (archive) | https://registry.npmjs.org/lucide-static/-/lucide-static-1.73.0.tgz | 1.73.0 | ISC | `package/LICENSE` | `be3b73fa4fc10727c1c2c21dc11bd8d91a36012ce3aa9436eda4c2020021f4d1` |
| `Licenses/Lucide-LICENSE.txt` | archive `package/LICENSE` | 1.73.0 | ISC | itself | `b495047bd93a9b06913511076f504daba17d5bbeb3e0650f3bb53a4220329c57` |
| `Components/Shared/Icons/lucide-1.73.0.json` (2,359 drawings, 501,376 bytes) | archive `package/icons/*.svg` | 1.73.0 | ISC | `Lucide-LICENSE.txt` | `8f400c16c6bbe4cad112342f8e7a0d45176fbcabf299423e52f85f8bb4a28db2` |

**Enforced in:** `IconSetTests` in [IconSetTests.cs](../../NetworkInspector.BaseApp.Tests/Components/IconSetTests.cs) (count,
SHA-256 of the generated file with LF line ends, the check of every drawing, the 48 earlier drawings).
