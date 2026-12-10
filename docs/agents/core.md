<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# NetworkInspector.Core — Agent Guide

Concise reference for calling `NetworkInspector.Core` directly from .NET code.

## Capabilities & Error Conventions

- **Stack assembly:** Build an immutable `Stack` from `StackBuilder(SettingsManager, FrameInterfaceRegistry)` registering protocols, fields, index groups, dispatch tables, and the 10 core limits. Invalid registrations throw `RegistrationException` subclasses before mutating state; startup failures land in `Stack.BuildDiagnostics`.
- **Packet parsing:** `Packet.TryParse(...)` returns `bool` + `ParseFailure` for expected preconditions (invalid frame, registry/stack mismatch, packet-ID gap) without throwing. Dissector, observer, cache, and lazy-populator faults are contained in `Packet.ErrorCount` and `packet.error`.
- **Three read paths:** Full field tree (`FieldTreeMode.Build`), columnar `ValueCache` (`FieldTreeMode.Skip` or `Build`), and streaming `IFieldObserver` with `FieldWatch.ForExtraction` (`FieldTreeMode.Skip`).

## Worked API Calls

1. **Field tree lookup:** Build a `Stack`, parse a `Frame` with `new ParseOptions()` (`FieldTreeMode.Build`), then call `packet.TryGetFieldValue(fieldId, out FieldValue value, materialize: true)`, `packet.TryGetNextField(fieldId, ref cookie, out Field field, materialize: true)`, and `packet.IterFieldsDfs(materialize: true)`.
2. **Columnar value cache:** Construct `new ValueCache(stack, [new ValueCacheFieldConfig(fieldId, ValueCaptureMode.FirstOccurrence)])`, parse frames with `new ParseOptions(FieldTreeMode.Skip, cache)`, and read frozen snapshots via `cache.GetSeries<T>(fieldId).Handle`.
3. **Tree-free field observer:** Implement `IFieldObserver`, pair it with `FieldWatch.ForExtraction(stack, fieldId)` in `ParseObserver`, and parse with `new ParseOptions(FieldTreeMode.Skip, observers: [observer])` so `OnField` receives strictly the watched field IDs while expanding any lazy container that can produce them.
