<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Decision — Plugins run in the application's process with contained calls

**Status:** accepted

**Context:** The owner asked that a plugin fault must not take the application down. Plugins contribute stack callbacks,
listeners, factories, and handlers that the application calls many times per run, often per packet. A hanging or throwing
call must not block a command queue, a window, or another plugin.

**Decision:** Plugins run in the application's process. Every call into plugin code after the start is contained: an
exception is caught and reported once per plugin and contributor, a call that does not end within `plugins.callTimeout` is
abandoned and its caller goes on, and a plugin whose abandoned calls reach `plugins.abandonedCalls` is marked failed with
its contributions disabled. Faults that end the process are documented and attributed, not prevented: the load context of
every plugin assembly is named after the plugin file, so a handler of unhandled exceptions can name the plugin.

**Rejected for now:** One process per plugin — every contribution would cross a process boundary, and the plugin contract
passes delegates and live objects (stack builders, listeners) that do not cross one · App domains — they do not exist on
.NET.

**Consequences:** An exception on a thread the plugin created, an `async void` method that throws, a stack overflow, and
out-of-memory still end the application. An abandoned call keeps running on its pool thread until it returns; the
abandoned-call limit bounds how many of them one plugin can pile up. Plugin authors follow one rule: a call returns
promptly, long work is a job.

**Enforced in:** `PluginCalls` in [PluginCalls.cs](../../NetworkInspector.Plugins.Loader/Calls/PluginCalls.cs),
`PluginGuard` in [PluginGuard.cs](../../NetworkInspector.Plugins.Loader/Calls/PluginGuard.cs), `PluginContainment` (the
application's one seam over both, which disables a faulted plugin for the run) in
[PluginContainment.cs](../../NetworkInspector.BaseApp.Core/PluginHosting/PluginContainment.cs), and the plugin-owned command
handlers and validators in [CommandRegistry.cs](../../NetworkInspector.BaseApp.Core/Commands/CommandRegistry.cs).
