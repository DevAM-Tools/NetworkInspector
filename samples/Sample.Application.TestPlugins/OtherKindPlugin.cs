// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.TestPlugins;

/// <summary>A builder of a plugin kind the sample does not know.</summary>
public sealed class OtherKindBuilder : IPluginBuilderStage
{
    /// <inheritdoc/>
    public void Commit()
    {
        // Nothing staged.
    }

    /// <inheritdoc/>
    public void Discard()
    {
        // Nothing staged.
    }
}

/// <summary>A plugin kind the sample does not know: its plugins are skipped with a reason.</summary>
public interface IOtherKindPlugin : IPluginModule<OtherKindBuilder>;

/// <summary>A test plugin of the unknown kind <c>other</c>: the Plugins page shows it <c>skipped</c> with its
/// reason.</summary>
[PluginEntry("testplugins.otherkind", "Other Kind Plugin", "Implements a plugin kind the sample does not know.")]
public sealed class OtherKindPlugin : IOtherKindPlugin
{
    /// <inheritdoc/>
    public void Configure(OtherKindBuilder builder) => ArgumentNullException.ThrowIfNull(builder);
}
