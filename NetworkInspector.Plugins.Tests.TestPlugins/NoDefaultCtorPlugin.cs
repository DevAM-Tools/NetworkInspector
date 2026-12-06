// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests.TestPlugins;

/// <summary>A public class without a public parameterless constructor.</summary>
[PluginEntry("Test.NoDefaultCtor", "No default constructor", "Needs a constructor argument.")]
public sealed class NoDefaultCtorPlugin : IPlugin
{
    /// <summary>Creates the plugin; the required argument is what makes the class unusable as an entry type.</summary>
    /// <param name="name">Plugin name.</param>
    public NoDefaultCtorPlugin(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
    }

    /// <inheritdoc/>
    public void Configure(IPluginBuilder builder)
    {
    }
}
