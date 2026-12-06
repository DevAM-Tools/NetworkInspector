// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Helpers;

/// <summary>Composes the whole core for a test: the host identity <c>Test.Application</c> 1.0.0 over a temporary
/// settings folder.</summary>
internal static class TestComposition
{
    /// <summary>The host identity of the composition tests.</summary>
    internal static ApplicationIdentity Identity { get; } = new("Test.Application", "Test Application", "TestApplication", "1.0.0");

    /// <summary>Composes the core; fails the test with the problem when the start is refused.</summary>
    /// <param name="folder">The settings folder.</param>
    /// <param name="configure">Adds kinds, built-ins, or commands to the builder.</param>
    /// <param name="inventory">The application inventory; the small test inventory by default.</param>
    /// <param name="overrides">The <c>--set</c> values of the run.</param>
    /// <param name="acceptHash">The <c>--accept-licenses</c> hash, or null.</param>
    /// <param name="mode">How the run starts; no UI by default (a window mode restores and saves the UI state
    /// file).</param>
    /// <returns>The composition.</returns>
    /// <exception cref="InvalidOperationException">The start was refused.</exception>
    internal static async ValueTask<CoreComposition> BuildAsync(string folder, Action<CoreBuilder>? configure = null,
        Func<Stream?>? inventory = null,
        IReadOnlyList<RunOverride>? overrides = null, string? acceptHash = null, StartMode mode = StartMode.NoUi)
    {
        CoreStartResult start = await StartAsync(folder, configure, inventory, overrides, acceptHash, mode);
        if (start.Composition is null)
        {
            throw new InvalidOperationException(start.Problem);
        }

        return start.Composition;
    }

    /// <summary>Starts the core and returns the result, refused or not.</summary>
    /// <param name="folder">The settings folder.</param>
    /// <param name="configure">Adds kinds, built-ins, or commands to the builder.</param>
    /// <param name="inventory">The application inventory; the small test inventory by default.</param>
    /// <param name="overrides">The <c>--set</c> values of the run.</param>
    /// <param name="acceptHash">The <c>--accept-licenses</c> hash, or null.</param>
    /// <param name="mode">How the run starts.</param>
    /// <returns>The start result.</returns>
    internal static ValueTask<CoreStartResult> StartAsync(string folder, Action<CoreBuilder>? configure = null,
        Func<Stream?>? inventory = null,
        IReadOnlyList<RunOverride>? overrides = null, string? acceptHash = null, StartMode mode = StartMode.NoUi)
    {
        CoreBuilder builder = new(new CoreOptions(Identity, mode, folder, null, overrides ?? [], acceptHash))
        {
            ApplicationInventory = inventory ?? TestInventory.Stream,
        };
        configure?.Invoke(builder);
        return builder.BuildAsync(CancellationToken.None);
    }

    /// <summary>Defines the test kind and adds the given plugins as built-ins.</summary>
    /// <param name="builder">The builder.</param>
    /// <param name="plugins">Adds the plugins (calls of <see cref="CorePluginSetup.AddBuiltIn{TPlugin}"/>).</param>
    internal static void WithTestKind(CoreBuilder builder, Action<CorePluginSetup> plugins)
    {
        CorePluginSetup setup = builder.EnablePlugins();
        TestPluginBuilder.Define(setup);
        plugins(setup);
    }

    /// <summary>Composes the core with the test kind and the given built-ins.</summary>
    /// <param name="folder">The settings folder.</param>
    /// <param name="plugins">Adds the built-ins.</param>
    /// <returns>The composition.</returns>
    internal static ValueTask<CoreComposition> ComposeWithAsync(string folder, Action<CorePluginSetup> plugins) =>
        BuildAsync(folder, builder => WithTestKind(builder, plugins));

    /// <summary>Defines the test kind without built-ins (plugins come from the path scan).</summary>
    /// <param name="builder">The builder.</param>
    internal static void WithTestKindOnly(CoreBuilder builder) => TestPluginBuilder.Define(builder.EnablePlugins());

    /// <summary>Accepts the licenses as the person and loads the plugins.</summary>
    /// <param name="core">The composition.</param>
    /// <returns>A task that completes when every plugin settled.</returns>
    internal static async Task AcceptAndLoadAsync(CoreComposition core)
    {
        CommandResult<LicenseAcceptResult> accepted = await core.Licenses.AcceptAsync(core.Licenses.Hash, CommandOrigin
            .Ui);
        if (!accepted.IsOk)
        {
            throw new InvalidOperationException(accepted.Error.Message);
        }

        await core.StartPluginsWhenAcceptedAsync(CancellationToken.None).AsTask().WaitAsync(TimeSpan.FromSeconds(60));
    }

    /// <summary>A stream of the test inventory padded with spaces to exactly <paramref name="bytes"/> bytes.</summary>
    /// <param name="bytes">The size; at least the size of the inventory.</param>
    /// <returns>The stream.</returns>
    internal static MemoryStream PaddedInventory(long bytes)
    {
        MemoryStream stream = new();
        TestInventory.Value.Write(stream);
        while (stream.Length < bytes)
        {
            stream.WriteByte((byte)' ');
        }

        stream.Position = 0;
        return stream;
    }
}
