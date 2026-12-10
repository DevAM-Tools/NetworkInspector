<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# NetworkInspector.Licensing

License inventory and standalone consent gate for any .NET application. The package depends on nothing but the .NET runtime.

An application ships its own code and many components, each under a license. A person who installs it should see every
license and accept exactly that set. This package holds the set as one **inventory**: one entry per shipped thing with its
license facts, a strict JSON form that a build writes and an application reads, a **hash** that names the set a person
accepted, and a thread-safe **consent gate** over pluggable persistence.

## What you get

| Type | What it is |
|------|------------|
| `LicenseEntry` | One shipped thing: kind, name, version, license (SPDX expression or `custom`), holder, full text, optional web link and required-by |
| `LicenseEntryKind` | `application`, `component`, `runtime`, `asset`, `plugin`, `pluginDependency` |
| `LicenseInventory` | Canonical set in UTF-8 scalar order, each equal entry once; `TryCreate`, `Write`, `TryRead`, `TryReadEmbedded`, `Merge`, `Summary`, `EntriesByKind`, `Filter`, `DefaultMaxInventoryBytes` |
| `LicenseHash` | `Compute` (SHA-256 over six facts), `IsValid`, `TryFormatShort`, `Short` (`sha256 9c41…e07b`), `NormalizeText`, `KindName` |
| `ILicenseConsentStore` | Thread-safe consent marker persistence (`MemoryLicenseConsentStore`, symlink-safe atomic `FileLicenseConsentStore`) |
| `LicenseConsentGate` | Standalone hash-bound consent state machine (`Closed`, `Accepted`, `AcceptedThisRunOnly`, `Broken`) with lock-free store I/O and single-shot `Opened` event |

## JSON form

The resource name in an assembly is `NetworkInspector.Licenses.json`. Every member is required; UTF-8 BOM, duplicate
object keys, non-integer `formatVersion` tokens, an unknown member, a missing member, and `null` in a fact member are
refused; the depth is at most 8; untrusted JSON reader error details are sanitized and capped at 200 total Unicode scalar
values. The writer uses two spaces and LF.

```json
{
  "formatVersion": 1,
  "entries": [
    {
      "kind": "component",
      "name": "Avalonia",
      "version": "12.1.0",
      "license": "MIT",
      "holder": "Copyright (c) AvaloniaUI OÜ",
      "text": "Permission is hereby granted, …",
      "link": "https://avaloniaui.net/",
      "requiredBy": null
    }
  ]
}
```

Entry rules (lengths in Unicode scalar values): `Name` 1 to 256, `Version` 1 to 128, `License` and `Holder` 1 to 1,024, and
optional `RequiredBy` 1 to 256 must be non-whitespace-only and free of control characters (`Cc`), `U+2028`/`U+2029`,
bidirectional controls (`U+202A`–`U+202E`, `U+2066`–`U+2069`), and unpaired surrogates; `Text` must be non-empty and
non-whitespace-only (allowing `\r`, `\n`, `\t`, refusing other controls, bidi controls, and unpaired surrogates); optional
`Link` must be an absolute `http://` or `https://` address of at most 2,048 scalar values with a non-empty host, no userinfo,
and no whitespace, control, or bidirectional characters.

## Hash

The hash covers six facts per entry: kind, name, version, license, holder, and the normalized text. Link and required-by do
not count. Normalization turns CRLF and CR into LF, removes spaces and tabs at line ends, and removes empty lines at the end.
The entries are sorted in UTF-8 / Unicode scalar value order by kind, name, version, license, holder, text; equal facts count
once. Each fact is framed by its UTF-8 byte count (4 bytes, little-endian), so `("ab", "c")` and `("a", "bc")` differ. `Short`
and `TryFormatShort` format the first and the last four of the 64 hexadecimal characters; `IsValid` checks canonical format.

## Quickstart

Prerequisites: .NET 10 or later.

```csharp
using NetworkInspector.Licensing;

LicenseInventory inventory = new([
    new LicenseEntry(LicenseEntryKind.Component, "Lib", "1.0", "MIT", "Copyright (c) Someone", "MIT license text", null, null),
]);

using MemoryStream stream = new();
inventory.Write(stream);
stream.Position = 0;

if (LicenseInventory.TryRead(stream, maxBytes: 16 * 1024 * 1024, out LicenseInventory? read, out string? problem))
{
    Console.WriteLine(LicenseHash.Short(LicenseHash.Compute(read.Entries)));
}
else
{
    Console.WriteLine(problem);
}
```

`maxBytes` is the caller's limit: the size of an inventory is untrusted input when it comes from a plugin.

<!-- Sync: NetworkInspector.Licensing.Tests/ReadmeQuickstartTests.cs ReadAndHashTheInventory. -->

## Build and test

```text
dotnet build NetworkInspector.Licensing/NetworkInspector.Licensing.csproj -c Release
dotnet test --project NetworkInspector.Licensing.Tests/NetworkInspector.Licensing.Tests.csproj -c Release
```

## Documentation

- [Architecture: Licensing](../docs/architecture.md#licensing)
- [Reference: Licensing](../docs/reference/licensing.md)
- [Agent guide: Licensing](../docs/agents/licensing.md)

## License

MIT. See the license in the repository root.
