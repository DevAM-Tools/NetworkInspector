// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests.TestPlugins;

/// <summary>An internal class: the scan finds it and reports that it must be public.</summary>
[PluginEntry("Test.Internal", "Internal", "Not public.")]
internal sealed class InternalPlugin : IPlugin
{
    /// <inheritdoc/>
    public void Configure(IPluginBuilder builder)
    {
    }
}
