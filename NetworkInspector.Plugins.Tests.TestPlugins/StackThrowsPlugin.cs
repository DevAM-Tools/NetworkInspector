// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests.TestPlugins;

/// <summary>A plugin whose stack contribution throws when it is tried.</summary>
[PluginEntry("Test.StackThrows", "Stack throws", "Stack contribution throws.")]
public sealed class StackThrowsPlugin : IPlugin
{
    /// <inheritdoc/>
    public void Configure(IPluginBuilder builder) =>
        builder.AddStackContribution(static _ => throw new InvalidOperationException("stack boom"));
}
