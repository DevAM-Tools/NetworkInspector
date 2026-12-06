// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>A built-in that logs its start and stop, for the load order card.</summary>
[PluginEntry("test.order.builtin", "Order built-in", "")]
public sealed class OrderBuiltInPlugin : IPlugin
{
    /// <summary>The context of the start, for the stop line.</summary>
    private IPluginContext? _Context;

    /// <inheritdoc/>
    public void Configure(IPluginBuilder builder)
    {
    }

    /// <inheritdoc/>
    public ValueTask StartAsync(IPluginContext context, CancellationToken cancellationToken)
    {
        _Context = context;
        context.Log.Info("start " + nameof(OrderBuiltInPlugin));
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc/>
    public ValueTask StopAsync(CancellationToken cancellationToken)
    {
        _Context?.Log.Info("stop " + nameof(OrderBuiltInPlugin));
        return ValueTask.CompletedTask;
    }
}

/// <summary>Load order: built-ins first, then files by path, entry types by name; the stop is the exact reverse of the
/// start.</summary>
[Category("Slow")] // Slow by design: compiles two plugin assemblies (Roslyn).
internal sealed class PluginLoadOrderTests
{
    /// <summary>A plugin source that logs <c>start</c> and <c>stop</c> with its type name.</summary>
    private static string _Source(string ns, params string[] types) =>
        "namespace " + ns + " {\n" + string.Concat(types.Select(type =>
            "[NetworkInspector.Plugins.Abstractions.PluginEntry(\"" + ns + "." + type + "\", \"" + type + "\", \"\")]\n"
            + "public sealed class " + type + " : NetworkInspector.Plugins.IPlugin {\n"
            + "  private NetworkInspector.Plugins.Abstractions.IPluginContext? _Context;\n"
            + "  public void Configure(NetworkInspector.Plugins.IPluginBuilder builder) { }\n"
            + "  public System.Threading.Tasks.ValueTask StartAsync(NetworkInspector.Plugins.Abstractions.IPluginContext context, "
            + "System.Threading.CancellationToken token) { _Context = context; context.Log.Info(\"start " + ns + "." + type + "\"); "
            + "return System.Threading.Tasks.ValueTask.CompletedTask; }\n"
            + "  public System.Threading.Tasks.ValueTask StopAsync(System.Threading.CancellationToken token) { _Context!.Log.Info(\"stop "
            + ns + "." + type + "\"); return System.Threading.Tasks.ValueTask.CompletedTask; }\n}\n")) + "}\n";

    [Test, Property("Card", "TEST-PLUGIN-LOAD-ORDER")]
    public async Task StartFollowsTheLoadOrderAndStopIsItsReverse()
    {
        using LoaderHarness harness = new("load-order");
        using TempFolder data = new("load-order-data");
        using SettingsManager application = new();
        using SettingsManager profile = new();
        string z = harness.Folder.FilePath("z");
        string m = harness.Folder.FilePath("m");
        _ = TestAssemblyCompiler.Compile(Path.Combine(z, "A.dll"), "A", _Source("A", "Plugin"), informationalVersion: "1.0.0");
        _ = TestAssemblyCompiler.Compile(Path.Combine(m, "B.dll"), "B", _Source("B", "Second", "First"), informationalVersion: "1.0.0");
        CapturingPluginLog log = new();
        Dictionary<string, PluginContext> contexts = new(StringComparer.OrdinalIgnoreCase);
        IPluginContext ContextFor(PluginRecord record)
        {
            if (!contexts.TryGetValue(record.Identity.Name, out PluginContext? context))
            {
                context = new PluginContext(record.Identity.Name, log, data.FilePath(record.Identity.Name), application,
                    profile);
                contexts.Add(record.Identity.Name, context);
            }

            return context;
        }

        PluginLoadReport loaded = await harness.LoadAsync([z, m], [typeof(OrderBuiltInPlugin)]);
        PluginLoadReport started = await PluginLifecycle.StartAsync(loaded, harness.Registry.Disable, ContextFor,
            TimeSpan.FromSeconds(5),
            LoaderHarness.Texts, CancellationToken.None);
        await PluginLifecycle.StopAsync(started, ContextFor, TimeSpan.FromSeconds(5), LoaderHarness.Texts);
        foreach (PluginContext context in contexts.Values)
        {
            context.Dispose();
        }

        string[] lines = [.. log.Entries.Select(static entry => entry.Text)];
        await Assert.That(lines).IsEquivalentTo([
            "start OrderBuiltInPlugin", "start B.First", "start B.Second", "start A.Plugin",
            "stop A.Plugin", "stop B.Second", "stop B.First", "stop OrderBuiltInPlugin",
        ], CollectionOrdering.Matching);
    }
}
