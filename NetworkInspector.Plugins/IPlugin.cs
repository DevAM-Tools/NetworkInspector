// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins;

/// <summary>
/// Network Inspector's plugin kind (<c>networkinspector</c>): a plugin that contributes stack contributions, settings,
/// sources, and exporters. The entry type carries <see cref="PluginEntryAttribute"/> (its identity) and lists this
/// interface in its own declaration; its license inventory is embedded at build by NetworkInspector.Licensing.Build.
/// Lifecycle and isolation: <see cref="IPluginModule"/>. Thread safety: stack contributions run for every stack on any
/// thread, so state they read is thread-safe.
/// </summary>
/// <remarks>Architecture: docs/architecture.md § Plugins.</remarks>
public interface IPlugin : IPluginModule<IPluginBuilder>
{
}
