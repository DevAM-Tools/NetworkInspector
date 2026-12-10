<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# NetworkInspector.Licensing — Agent Guide

Concise reference for calling `NetworkInspector.Licensing` and `NetworkInspector.Licensing.Build` directly from .NET
code.

## Capabilities & Conventions

- **Zero-dependency runtime (`NetworkInspector.Licensing`):** Build canonical sets with `LicenseInventory.TryCreate` or
  `LicenseInventory.TryRead(stream, maxBytes, out inventory, out problem)` (default bound
  `LicenseInventory.DefaultMaxInventoryBytes`, 16 MiB). Query with `Summary()`, `EntriesByKind(kind)`, and
  `Filter(query)`, and render plain-text notices with `FormatNoticesText()` / `WriteNoticesText(stream)`. Compute
  deterministic digests with `LicenseHash.Compute(inventory.Entries)` and format/validate with `LicenseHash.IsValid`
  and `LicenseHash.TryFormatShort`.
- **Standalone consent gate:** Pair any `LicenseInventory` with `MemoryLicenseConsentStore` or
  `FileLicenseConsentStore(rootFolder)` inside `LicenseConsentGate`. Call `gate.TryAccept(hash, out outcome, out failure)`
  with the explicit hash shown to the user, or `gate.Refresh()` to pick up acceptance persisted by another process. All
  store I/O and `Opened` notifications execute outside internal locks.
- **Offline build collector (`NetworkInspector.Licensing.Build`):** Invoke `LicenseBuildCli.Run(args, errors)` in-process
  or via `dotnet exec NetworkInspector.Licensing.Build.dll collect ... [--notices-out <file>]` (exit codes: `0`
  written, `1` MSBuild-formatted `NILIC001`–`NILIC004` diagnostics, `2` usage error). Companion package `NOTICE*`,
  `THIRD-PARTY*`, and `PATENTS*` files are discovered automatically alongside license texts.

## Worked API Calls

1. **Create, summarize, filter, and hash an inventory:** Call `LicenseInventory.TryCreate(entries, out LicenseInventory? inventory, out _)`, inspect `inventory!.Summary()` and `inventory.Filter("mit")`, compute `string hash = LicenseHash.Compute(inventory.Entries)`, and format `LicenseHash.TryFormatShort(hash, out string? shortHash)`.
2. **Persist explicit acceptance through a standalone gate:** Construct `LicenseConsentGate gate = new(inventory, new MemoryLicenseConsentStore())`, confirm `gate.State == LicenseConsentState.Closed`, call `gate.TryAccept(gate.Hash, out LicenseConsentOutcome? outcome, out _)`, and verify `outcome!.State == LicenseConsentState.Accepted` and `gate.IsAccepted`.
3. **Invoke the build collector CLI in-process:** Call `int exit = LicenseBuildCli.Run(["collect", "--assets", assetsPath, "--tfm", "net10.0", "--packages", packagesRoot, "--kind", "Application", "--self", selfPath, "--projects", projectsPath, "--texts", textsDir, "--out", outPath], errors)` and read the resulting `NetworkInspector.Licenses.json` with `LicenseInventory.TryRead`.
