// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Loader;

/// <summary>Data of <see cref="PluginCalls.PluginFaulted"/>. Immutable.</summary>
/// <param name="pluginName">The plugin whose calls are now refused.</param>
/// <param name="reason">The hit sentence naming <c>plugins.abandonedCalls</c> and the plugin; one line.</param>
public sealed class PluginFaultedEventArgs(string pluginName, string reason) : EventArgs
{
    /// <summary>The plugin whose calls are now refused.</summary>
    public string PluginName { get; } = pluginName;

    /// <summary>The hit sentence; use it as the plugin's <c>failed</c> reason.</summary>
    public string Reason { get; } = reason;
}
