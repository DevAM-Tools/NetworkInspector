// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>The built-in of the name-selection cards; its version is the test assembly's. Configures nothing.</summary>
[PluginEntry("Test.Selection.BuiltIn", "Selection built-in", "")]
public sealed class SelectionBuiltInPlugin : IPlugin
{
    /// <inheritdoc/>
    public void Configure(IPluginBuilder builder)
    {
    }
}

/// <summary>A built-in named <c>Same.Name</c>, for the case-insensitive name rule.</summary>
[PluginEntry("Same.Name", "Case upper", "")]
public sealed class CaseBuiltInUpper : IPlugin
{
    /// <inheritdoc/>
    public void Configure(IPluginBuilder builder)
    {
    }
}

/// <summary>A built-in named <c>same.name</c>, for the case-insensitive name rule.</summary>
[PluginEntry("same.name", "Case lower", "")]
public sealed class CaseBuiltInLower : IPlugin
{
    /// <inheritdoc/>
    public void Configure(IPluginBuilder builder)
    {
    }
}
