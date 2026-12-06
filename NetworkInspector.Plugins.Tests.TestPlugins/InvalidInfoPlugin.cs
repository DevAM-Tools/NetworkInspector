// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests.TestPlugins;

/// <summary>A plugin whose name is not an identifier.</summary>
[PluginEntry("bad name!", "Invalid name", "Invalid name.")]
public sealed class InvalidInfoPlugin : IPlugin
{
    /// <inheritdoc/>
    public void Configure(IPluginBuilder builder)
    {
    }
}
