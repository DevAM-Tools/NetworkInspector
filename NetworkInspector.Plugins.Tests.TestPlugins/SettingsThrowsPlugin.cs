// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests.TestPlugins;

/// <summary>A plugin whose settings registration throws when it is tried.</summary>
[PluginEntry("Test.SettingsThrows", "Settings throws", "Settings registration throws.")]
public sealed class SettingsThrowsPlugin : IPlugin
{
    /// <inheritdoc/>
    public void Configure(IPluginBuilder builder) =>
        builder.AddSettings(SettingScope.Application, static _ => throw new InvalidOperationException("settings boom"));
}
