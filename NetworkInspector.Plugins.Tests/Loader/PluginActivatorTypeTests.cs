// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>Construction of an entry type by type (the built-ins' path): a module is created, other types get a
/// reason.</summary>
internal sealed class PluginActivatorTypeTests
{
    [Test]
    public async Task AModuleTypeIsCreated()
    {
        bool created = PluginActivator.TryCreate(typeof(SelectionBuiltInPlugin), out IPluginModule? plugin,
            out string? reason);

        await Assert.That(created).IsTrue();
        await Assert.That(plugin).IsTypeOf<SelectionBuiltInPlugin>();
        await Assert.That(reason).IsNull();
    }

    [Test]
    public async Task ATypeThatIsNoModuleGetsAReason()
    {
        bool created = PluginActivator.TryCreate(typeof(string), out IPluginModule? plugin, out string? reason);

        await Assert.That(created).IsFalse();
        await Assert.That(plugin).IsNull();
        await Assert.That(reason).IsEqualTo(
            "Entry type 'System.String' does not implement the loaded IPluginModule; the plugin ships its own copy of NetworkInspector.Plugins.Abstractions.");
    }

    [Test]
    public async Task ATypeWithoutAParameterlessConstructorGetsAReason()
    {
        bool created = PluginActivator.TryCreate(typeof(NoConstructorBuiltIn), out _, out string? reason);

        await Assert.That(created).IsFalse();
        await Assert.That(reason).IsEqualTo(Invariant($"Entry type '{typeof(NoConstructorBuiltIn).FullName}' needs a public parameterless constructor."));
    }

    [Test]
    public async Task AThrowingConstructorGetsAReason()
    {
        bool created = PluginActivator.TryCreate(typeof(ThrowingConstructorPlugin), out _, out string? reason);

        await Assert.That(created).IsFalse();
        await Assert.That(reason).IsEqualTo("constructor threw: InvalidOperationException: ctor boom");
    }

    /// <summary>A module whose constructor throws.</summary>
    [PluginEntry("Test.ThrowingConstructor", "Throwing constructor", "")]
    public sealed class ThrowingConstructorPlugin : IPlugin
    {
        /// <summary>Throws.</summary>
        public ThrowingConstructorPlugin() => throw new InvalidOperationException("ctor boom");

        /// <inheritdoc/>
        public void Configure(IPluginBuilder builder)
        {
        }
    }
}
