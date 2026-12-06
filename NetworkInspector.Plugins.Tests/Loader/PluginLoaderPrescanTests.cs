// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>
/// The metadata scan seen through the loader: only plugin assemblies are loaded, junk files are skipped quietly, and
/// entry
/// types are found by the plugin interfaces in their own interface list.
/// </summary>
internal sealed class PluginLoaderPrescanTests
{
    #region Constants

    private static readonly string[] _TwoNames = ["Two.A", "Two.B"];

    #endregion

    #region Only plugins load

    [Test]
    [ClassDataSource<RuntimeDllFolder>(Shared = SharedType.PerTestSession)]
    [Category("Slow")]
    public async Task OnlyThePluginAssemblyIsLoadedFromAFolderWithTwoHundredOtherDlls(RuntimeDllFolder runtime)
    {
        using LoaderHarness harness = new("prescan");
        string folder = harness.Folder.FilePath("plugins");
        runtime.CopyTo(folder);
        string sample = TestPluginFiles.CopyInto(TestPluginFiles.Sample, folder);

        // Plugin folders are searched directly only: the copy keeps the runtime files in a/ and b/, so both are listed
        // too.
        PluginLoadReport report = await harness.LoadAsync([folder, Path.Combine(folder, "a"), Path.Combine(folder, "b")]);

        await Assert.That(report.Summary.CandidateFiles).IsEqualTo(RuntimeDllFolder.FileCount + 1);
        await Assert.That(report.Summary.InspectedFiles).IsEqualTo(RuntimeDllFolder.FileCount + 1);
        await Assert.That(report.Summary.CachedFiles).IsEqualTo(0);
        await Assert.That(report.Summary.PluginAssemblies).IsEqualTo(1);
        await Assert.That(report.Plugins.Count).IsEqualTo(1);
        await Assert.That(report.Plugins[0].Identity.Name).IsEqualTo("Sample.Protocol");
        await Assert.That(report.Plugins[0].State).IsEqualTo(PluginState.Loaded);

        // Nothing but the plugin was loaded from the folder: candidates were inspected through metadata only.
        string[] loaded =
        [
            .. AppDomain.CurrentDomain.GetAssemblies()
                .Select(static assembly => assembly.IsDynamic ? string.Empty : assembly.Location)
                .Where(location => location.StartsWith(folder, StringComparison.OrdinalIgnoreCase)),
        ];
        await Assert.That(loaded).IsEquivalentTo([sample]);
    }

    [Test]
    [Category("Slow")]
    public async Task JunkFilesAreSkippedQuietly()
    {
        using LoaderHarness harness = new("junk");
        string folder = harness.Folder.FilePath("plugins");
        Directory.CreateDirectory(folder);
        NativePeWriter.Write(Path.Combine(folder, "native.dll"));
        File.WriteAllBytes(Path.Combine(folder, "garbage.dll"), System.Security.Cryptography.RandomNumberGenerator.GetBytes(4096));
        File.WriteAllBytes(Path.Combine(folder, "empty.dll"), []);
        TestAssemblyCompiler.Compile(Path.Combine(folder, "module.dll"), "module", "public class Unused { }", null, OutputKind.NetModule);
        TestPluginFiles.CopyInto(TestPluginFiles.Sample, folder);

        PluginLoadReport first = await harness.LoadAsync([folder]);
        PluginLoadReport second = await harness.LoadAsync([folder]);

        await Assert.That(first.Summary.CandidateFiles).IsEqualTo(5);
        await Assert.That(first.Summary.InspectedFiles).IsEqualTo(5);
        await Assert.That(first.Summary.PluginAssemblies).IsEqualTo(1);
        await Assert.That(first.Plugins.Count).IsEqualTo(1);
        await Assert.That(first.Plugins[0].Identity.Name).IsEqualTo("Sample.Protocol");

        // The junk files are cached like any other file: the second scan reads none.
        await Assert.That(second.Summary.CachedFiles).IsEqualTo(5);
        await Assert.That(second.Summary.InspectedFiles).IsEqualTo(0);
    }

    #endregion

    #region Entry types by interface

    [Test]
    [Category("Slow")]
    public async Task TwoEntryTypesOfOneAssemblyLoadIntoOneContext()
    {
        using LoaderHarness harness = new("two-entries");
        string folder = harness.Folder.FilePath("plugins");
        TestAssemblyCompiler.Compile(Path.Combine(folder, "TwoEntries.dll"), "TwoEntries", """
            using NetworkInspector.Plugins;
            using NetworkInspector.Plugins.Abstractions;
            [PluginEntry("Two.A", "A", "")]
            public sealed class A : IPlugin { public void Configure(IPluginBuilder b) { } }
            [PluginEntry("Two.B", "B", "")]
            public sealed class B : IPlugin { public void Configure(IPluginBuilder b) { } }
            """, informationalVersion: "1.0.0");

        PluginLoadReport report = await harness.LoadAsync([folder]);

        await Assert.That(report.Plugins.Select(static record => record.Identity.Name).ToArray()).IsEquivalentTo(
            _TwoNames);
        await Assert.That(report.Plugins.All(static record => record.State == PluginState.Loaded)).IsTrue();
        AssemblyLoadContext? first = AssemblyLoadContext.GetLoadContext(Expect.NotNull(report.Plugins[0].Instance)
            .GetType().Assembly);
        AssemblyLoadContext? second = AssemblyLoadContext.GetLoadContext(Expect.NotNull(report.Plugins[1].Instance)
            .GetType().Assembly);
        await Assert.That(first).IsSameReferenceAs(second);
    }

    [Test]
    public async Task InterfacesAndAbstractBasesAreNotEntryTypes()
    {
        using LoaderHarness harness = new("interfaces");
        string folder = harness.Folder.FilePath("plugins");
        TestAssemblyCompiler.Compile(Path.Combine(folder, "Interfaces.dll"), "Interfaces", """
            using NetworkInspector.Plugins;
            public interface IMyPlugin : IPlugin { }
            public abstract class PluginBase : IPlugin
            {
                public virtual void Configure(IPluginBuilder b) { }
            }
            """);

        PluginLoadReport report = await harness.LoadAsync([folder]);

        await Assert.That(report.Plugins).IsEmpty();
        await Assert.That(report.Summary.PluginAssemblies).IsEqualTo(0);
    }

    [Test]
    public async Task AClassThatOnlyInheritsTheInterfaceIsNotAnEntryType()
    {
        // The documented pitfall: the scan reads the class's own interface list, so an inherited interface is
        // invisible.
        using LoaderHarness harness = new("derived-only");
        string folder = harness.Folder.FilePath("plugins");
        TestAssemblyCompiler.Compile(Path.Combine(folder, "DerivedOnly.dll"), "DerivedOnly", """
            using NetworkInspector.Plugins;
            public abstract class PluginBase : IPlugin
            {
                public virtual void Configure(IPluginBuilder b) { }
            }
            public sealed class Derived : PluginBase { }
            """);

        PluginLoadReport report = await harness.LoadAsync([folder]);

        await Assert.That(report.Plugins).IsEmpty();
    }

    [Test]
    public async Task AnInterfaceDefinedInThePluginAssemblyDoesNotCount()
    {
        // A plugin cannot define its own IPlugin: the interface must be a type reference into the contract assembly.
        using LoaderHarness harness = new("own-iplugin");
        string folder = harness.Folder.FilePath("plugins");
        TestAssemblyCompiler.Compile(Path.Combine(folder, "OwnIPlugin.dll"), "OwnIPlugin", """
            namespace NetworkInspector.Plugins
            {
                public interface IPlugin { }
            }
            public sealed class Own : NetworkInspector.Plugins.IPlugin { }
            public static class Touch
            {
                // Forces a reference to the real contract assembly, so the cheap reject does not decide this case.
                public static object Error() => new NetworkInspector.Plugins.PluginError(NetworkInspector.Plugins.PluginErrorCode.Failed, "a", null);
            }
            """);

        PluginLoadReport report = await harness.LoadAsync([folder]);

        await Assert.That(report.Plugins).IsEmpty();
    }

    [Test]
    public async Task AnAssemblyThatReferencesTheContractWithoutAnEntryTypeIsNotAPlugin()
    {
        using LoaderHarness harness = new("uses-contract");
        string folder = harness.Folder.FilePath("plugins");
        TestAssemblyCompiler.Compile(Path.Combine(folder, "UsesContractOnly.dll"), "UsesContractOnly", """
            public static class Uses
            {
                public static object Error() => new NetworkInspector.Plugins.PluginError(NetworkInspector.Plugins.PluginErrorCode.Failed, "a", null);
            }
            """);

        PluginLoadReport report = await harness.LoadAsync([folder]);

        await Assert.That(report.Plugins).IsEmpty();
        await Assert.That(report.Summary.PluginAssemblies).IsEqualTo(0);
    }

    [Test]
    [ClassDataSource<KindContracts>(Shared = SharedType.PerTestSession)]
    public async Task MixedKindsOfOneAssemblyAreRecordedInOneCacheEntry(KindContracts contracts)
    {
        using LoaderHarness harness = new("mixed");
        string folder = harness.Folder.FilePath("plugins");
        string mixed = TestAssemblyCompiler.Compile(Path.Combine(folder, "Mixed.dll"), "Mixed", """
            using NetworkInspector.Plugins;
            using NetworkInspector.Plugins.Abstractions;
            [PluginEntry("Mixed.Ni", "Mixed ni", "")]
            public sealed class MixedNi : IPlugin
            {
                public void Configure(IPluginBuilder b) { }
            }
            [PluginEntry("Mixed.Other", "Mixed other", "")]
            public sealed class MixedOther : Other.Contract.IOtherPlugin
            {
                public void Configure(Other.Contract.OtherPluginBuilder b) { }
            }
            """, KindContracts.ReferencePaths, informationalVersion: "1.0.0");

        PluginLoadReport report = await harness.LoadAsync([folder]);

        // Under the kind networkinspector the first class loads and the other is skipped without loading anything for
        // it.
        await Assert.That(contracts).IsNotNull();
        await Assert.That(report.Plugins.Single(static record => record.Identity.Name == "Mixed.Ni").State).IsEqualTo(
            PluginState.Loaded);
        PluginRecord skipped = report.Plugins.Single(static record => record.Identity.Name == "Mixed.Other");
        await Assert.That(skipped.State).IsEqualTo(PluginState.Skipped);
        await Assert.That(skipped.Reason).IsEqualTo("needs plugin kind other, which Test Application does not define");

        // Both entry types are in one cache entry.
        using JsonDocument cache = JsonDocument.Parse(await File.ReadAllTextAsync(harness.CacheFile));
        JsonElement entry = cache.RootElement.GetProperty("files").EnumerateArray()
            .Single(file => string.Equals(file.GetProperty("path").GetString(), mixed, StringComparison.OrdinalIgnoreCase));
        string[] types = [.. entry.GetProperty("types").EnumerateArray().Select(static type => type.GetProperty("name")
            .GetString() ?? string.Empty)];
        await Assert.That(types).IsEquivalentTo(["Mixed.Ni", "Mixed.Other"]);
    }

    #endregion
}
