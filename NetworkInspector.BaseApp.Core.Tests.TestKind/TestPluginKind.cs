// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.TestKind;

/// <summary>The plugin kind of the core tests.</summary>
public interface ITestPlugin : IPluginModule<TestPluginBuilder>;

/// <summary>The builder of the test kind: the base builder without additions.</summary>
public sealed class TestPluginBuilder : BasePluginBuilder
{
    /// <summary>The kind name the tests register.</summary>
    public const string Kind = "test";

    /// <summary>Creates the builder of one plugin.</summary>
    /// <param name="plugin">The plugin.</param>
    /// <param name="core">What the core gives the builder.</param>
    private TestPluginBuilder(PluginIdentity plugin, CoreBuilderAccess core)
        : base(plugin, core)
    {
    }

    /// <summary>The factory the tests pass to <see cref="CorePluginSetup.AddKind{TPlugin, TBuilder}"/>.</summary>
    /// <param name="plugin">The plugin.</param>
    /// <param name="core">What the core gives the builder.</param>
    /// <returns>The builder.</returns>
    public static TestPluginBuilder Create(PluginIdentity plugin, CoreBuilderAccess core) => new(plugin, core);

    /// <summary>Defines the test kind on a plugin setup of the core.</summary>
    /// <param name="plugins">The plugin setup.</param>
    public static void Define(CorePluginSetup plugins)
    {
        ArgumentNullException.ThrowIfNull(plugins);
        plugins.AddKind<ITestPlugin, TestPluginBuilder>(Kind, Create);
    }
}

/// <summary>
/// The gate the blocking test plugins wait on. Tests that use it reset it at the start and release it in their cleanup,
/// so the
/// abandoned pool threads end. Thread-safe.
/// </summary>
public static class HangingGate
{
    /// <summary>The gate.</summary>
    private static readonly ManualResetEventSlim _Gate = new(false);

    /// <summary>Closes the gate.</summary>
    public static void Reset() => _Gate.Reset();

    /// <summary>Opens the gate: every blocked reader and handler goes on.</summary>
    public static void Release() => _Gate.Set();

    /// <summary>Blocks until the gate opens, at most 60 s.</summary>
    /// <returns><see langword="true"/> when the gate opened.</returns>
    public static bool Wait() => _Gate.Wait(TimeSpan.FromSeconds(60));
}
