// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>
/// Lets a test hand plugin instances to the loader, which takes built-ins as entry types: per plugin name one
/// forwarding
/// entry type <c>[PluginEntry(name)]</c> is compiled once per test run (cached) and loaded from bytes; its constructor
/// takes the
/// instance the current test registered under that name, and every member forwards to it. The instances live in an
/// <see cref="AsyncLocal{T}"/>, which flows into the loader's pool-thread calls, so parallel tests never see each
/// other's
/// instances. Thread-safe.
/// </summary>
public static class InstanceBridge
{
    /// <summary>The instances of the current test flow by plugin name.</summary>
    private static readonly AsyncLocal<IReadOnlyDictionary<string, IPlugin>?> _Current = new();

    /// <summary>The forwarding types by plugin name; compiled once.</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<Type>> _Types = new(
        StringComparer.Ordinal);

    /// <summary>Called by a forwarding type's constructor: the instance the current test registered under the
    /// name.</summary>
    /// <param name="name">The plugin name.</param>
    /// <returns>The instance.</returns>
    /// <exception cref="InvalidOperationException">The current test registered no instance of that name.</exception>
    public static IPlugin Take(string name)
    {
        IReadOnlyDictionary<string, IPlugin>? current = _Current.Value;
        return current is not null && current.TryGetValue(name, out IPlugin? plugin)
            ? plugin
            : throw new InvalidOperationException("No test instance is registered for " + name + ".");
    }

    /// <summary>Registers the instances for the current flow and returns their forwarding entry types in the same
    /// order.</summary>
    /// <param name="instances">Plugin instances with distinct <see cref="INamedTestPlugin.Name"/> values.</param>
    /// <returns>The entry types for <see cref="PluginLoaderOptions.BuiltInPlugins"/>.</returns>
    internal static IReadOnlyList<Type> Register(IReadOnlyList<INamedTestPlugin> instances)
    {
        Dictionary<string, IPlugin> byName = new(StringComparer.Ordinal);
        List<Type> types = new(instances.Count);
        foreach (INamedTestPlugin instance in instances)
        {
            string name = instance.Name;
            byName.Add(name, instance);
            types.Add(_Types.GetOrAdd(name, static key => new Lazy<Type>(() => _Compile(key))).Value);
        }

        _Current.Value = byName;
        return types;
    }

    /// <summary>Compiles the forwarding type of one name and loads it from bytes (no file stays locked).</summary>
    /// <param name="name">The plugin name.</param>
    /// <returns>The forwarding type.</returns>
    private static Type _Compile(string name)
    {
        string literal = SymbolDisplay.FormatLiteral(name, quote: true);
        string unique = "Bridge.N" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture);
        string source = "namespace " + unique + "\n{\n"
            + "    [NetworkInspector.Plugins.Abstractions.PluginEntry(" + literal + ", " + literal + ", \"\")]\n"
            + "    public sealed class Forward : NetworkInspector.Plugins.IPlugin\n    {\n"
            + "        private readonly NetworkInspector.Plugins.IPlugin _Inner = NetworkInspector.Plugins.Tests.InstanceBridge.Take(" + literal + ");\n"
            + "        public void Configure(NetworkInspector.Plugins.IPluginBuilder builder) => _Inner.Configure(builder);\n"
            + "        public System.Threading.Tasks.ValueTask StartAsync(NetworkInspector.Plugins.Abstractions.IPluginContext context, "
            + "System.Threading.CancellationToken cancellationToken) => _Inner.StartAsync(context, cancellationToken);\n"
            + "        public System.Threading.Tasks.ValueTask StopAsync(System.Threading.CancellationToken cancellationToken) => "
            + "_Inner.StopAsync(cancellationToken);\n"
            + "    }\n}\n";
        string folder = TestRunTemp.CreateFolder("ni-bridge-").FullName;
        try
        {
            string path = TestAssemblyCompiler.Compile(Path.Combine(folder, "Bridge.dll"),
                unique, source, [typeof(InstanceBridge).Assembly.Location],
                informationalVersion: "1.0.0");
            return System.Reflection.Assembly.Load(File.ReadAllBytes(path)).GetType(unique + ".Forward",
                throwOnError: true)!; // Non-null: throwOnError.
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
