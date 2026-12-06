// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.TestPlugins.DuplicateGreeting;

/// <summary>A test plugin that declares the application setting <c>sample.greeting</c> again: the sample owns that key,
/// so the
/// plugin's commit fails and its reason names both owners. Its own assembly: a plugin that fails at configure cannot
/// share the
/// passive test plugin assembly.</summary>
[PluginEntry("testplugins.duplicategreeting", "Duplicate Greeting Plugin", "Declares sample.greeting a second time; it always fails.")]
public sealed class DuplicateGreetingPlugin : ISamplePlugin
{
    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddSettings(SettingScopeId.Application, static registrar =>
        {
            registrar.RegisterGroup("duplicategreeting", "Duplicate greeting", "The duplicate declaration of the test plugin.");
            _ = registrar.RegisterStringSetting("sample.greeting", "Greeting again", "duplicategreeting", "Hi", "A second declaration.");
        });
    }
}
