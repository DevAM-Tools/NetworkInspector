// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>
/// Two compiled plugin kind contracts of applications that are not Network Inspector:
/// <c>Sample.Application.Contract</c>
/// (<c>ISamplePlugin</c>, <c>SamplePluginBuilder</c>) and <c>Other.Contract</c> (<c>IOtherPlugin</c>,
/// <c>OtherPluginBuilder</c>,
/// <c>OtherCalls</c>). Compiled once per test run into a temporary folder and loaded into the default context, so a
/// scanned
/// plugin's reference to them matches the kinds by assembly name. Thread-safe: the state is built once (a thread-safe
/// lazy).
/// </summary>
/// <remarks>
/// A session fixture (<see cref="IAsyncInitializer"/>) and static accessors over the same lazy state:
/// <c>VersionedPlugins</c>
/// compiles plugins against the contracts without a fixture instance.
/// </remarks>
internal sealed class KindContracts : IAsyncInitializer
{
    #region Sources

    /// <summary>The sample application's contract.</summary>
    private const string _SampleSource = """
        using NetworkInspector.Plugins.Abstractions;
        using NetworkInspector.Plugins.Loader;
        namespace Sample.Application.Contract
        {
            public sealed class SamplePluginBuilder : IPluginBuilderStage
            {
                private readonly ContributionRecorder _Recorder;
                public SamplePluginBuilder(string pluginName, ContributionRecorder recorder) { PluginName = pluginName; _Recorder = recorder; }
                public string PluginName { get; }
                public bool Committed { get; private set; }
                public bool Discarded { get; private set; }
                public void Add(string item) { _Recorder.Record(new ContributionKind("item"), item, ""); }
                public void Commit() { Committed = true; }
                public void Discard() { Discarded = true; }
            }

            public interface ISamplePlugin : IPluginModule<SamplePluginBuilder> { }
        }
        """;

    /// <summary>A second application's contract.</summary>
    private const string _OtherSource = """
        using NetworkInspector.Plugins.Abstractions;
        using NetworkInspector.Plugins.Loader;
        namespace Other.Contract
        {
            public sealed class OtherPluginBuilder : IPluginBuilderStage
            {
                public OtherPluginBuilder(string pluginName, ContributionRecorder recorder) { PluginName = pluginName; }
                public string PluginName { get; }
                public void Commit() { }
                public void Discard() { }
            }

            public interface IOtherPlugin : IPluginModule<OtherPluginBuilder> { }

            public static class OtherCalls { public static int Configured; }
        }
        """;

    #endregion

    #region State

    /// <summary>The compiled and loaded contracts.</summary>
    /// <param name="Folder">The temporary folder.</param>
    /// <param name="SamplePath">The sample contract assembly.</param>
    /// <param name="OtherPath">The other contract assembly.</param>
    /// <param name="Sample">The loaded sample contract.</param>
    /// <param name="Other">The loaded other contract.</param>
    private sealed record State(string Folder, string SamplePath, string OtherPath, System.Reflection.Assembly Sample,
        System.Reflection.Assembly Other);

    /// <summary>Built once on first use; thread-safe.</summary>
    private static readonly Lazy<State> _State = new(_Build, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Compiles both contracts and loads them into the default context.</summary>
    /// <returns>The state.</returns>
    private static State _Build()
    {
        string folder = TestRunTemp.CreateFolder("ni-kind-contracts-").FullName;
        string sample = TestAssemblyCompiler.Compile(Path.Combine(folder, "Sample.Application.Contract.dll"), "Sample.Application.Contract", _SampleSource);
        string other = TestAssemblyCompiler.Compile(Path.Combine(folder, "Other.Contract.dll"), "Other.Contract", _OtherSource);
        return new State(folder, sample, other, System.Reflection.Assembly.LoadFrom(sample), System.Reflection.Assembly
            .LoadFrom(other));
    }

    /// <summary>Paths of the two contract assemblies, for compiling plugins against them.</summary>
    internal static IReadOnlyList<string> ReferencePaths => [_State.Value.SamplePath, _State.Value.OtherPath];

    /// <summary>The loaded sample contract assembly.</summary>
    internal static System.Reflection.Assembly SampleAssembly => _State.Value.Sample;

    /// <summary>The loaded other contract assembly.</summary>
    internal static System.Reflection.Assembly OtherAssembly => _State.Value.Other;

    /// <summary>Builds the contracts for the session.</summary>
    /// <returns>A completed task.</returns>
    public Task InitializeAsync()
    {
        _ = _State.Value;
        return Task.CompletedTask;
    }

    #endregion

    #region Kinds

    /// <summary>The kind <c>sample</c> over <c>ISamplePlugin</c>.</summary>
    /// <returns>The kind.</returns>
    internal static PluginKind SampleKind() => _Kind("sample", SampleAssembly, "Sample.Application.Contract.ISamplePlugin",
        "Sample.Application.Contract.SamplePluginBuilder");

    /// <summary>The kind <c>other</c> over <c>IOtherPlugin</c>.</summary>
    /// <returns>The kind.</returns>
    internal static PluginKind OtherKind() => _Kind("other", OtherAssembly, "Other.Contract.IOtherPlugin", "Other.Contract.OtherPluginBuilder");

    /// <summary>A kind of a loaded contract, built through the generic helper.</summary>
    /// <param name="name">The kind name.</param>
    /// <param name="contract">The contract assembly.</param>
    /// <param name="pluginInterface">The interface's full name.</param>
    /// <param name="builder">The builder's full name.</param>
    /// <returns>The kind.</returns>
    private static PluginKind _Kind(string name, System.Reflection.Assembly contract, string pluginInterface,
        string builder)
    {
        Type plugin = contract.GetType(pluginInterface, throwOnError: true)!; // Non-null: throwOnError.
        Type builderType = contract.GetType(builder, throwOnError: true)!; // Non-null: throwOnError.
        MethodInfo create = typeof(KindContracts).GetMethod(nameof(_CreateKind), BindingFlags.NonPublic | BindingFlags
            .Static)!; // Non-null: declared below.
        return (PluginKind)create.MakeGenericMethod(plugin, builderType).Invoke(null, [
            name])!; // Non-null: the helper returns a kind.
    }

    /// <summary>A typed kind whose factory creates the builder with the plugin name and the recorder.</summary>
    /// <typeparam name="TPlugin">The plugin interface.</typeparam>
    /// <typeparam name="TBuilder">The builder.</typeparam>
    /// <param name="name">The kind name.</param>
    /// <returns>The kind.</returns>
    private static PluginKind<TPlugin, TBuilder> _CreateKind<TPlugin, TBuilder>(string name)
        where TPlugin : class, IPluginModule<TBuilder> where TBuilder : class, IPluginBuilderStage =>
        new PluginKind<TPlugin, TBuilder>(name, static (identity, recorder) => (TBuilder)Activator.CreateInstance(
            typeof(TBuilder), identity.Name, recorder)!);

    #endregion
}
