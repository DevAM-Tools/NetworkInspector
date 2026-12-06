// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>Load contexts: one collectible context per plugin assembly, shared contracts, and private
/// dependencies.</summary>
[Category("Slow")]
internal sealed class PluginLoadContextTests
{
    #region Contexts

    [Test]
    public async Task EachPluginAssemblyGetsItsOwnCollectibleContextAndSharesTheContract()
    {
        using LoaderHarness harness = new("context");
        string folder = harness.Folder.FilePath("plugins");
        TestPluginFiles.CopyInto(TestPluginFiles.Sample, folder);
        TestPluginFiles.CopyInto(TestPluginFiles.TestPlugins, folder);

        // A copy of Core next to the plugins must be ignored: the application's Core is the one in the default context.
        string coreCopy = TestPluginFiles.CopyInto(typeof(StackBuilder).Assembly.Location, folder);
        PluginLoadReport report = await harness.LoadAsync([folder]);

        PluginRecord sample = report.Plugins.Single(static record => record.Identity.Name == "Sample.Protocol");
        PluginRecord healthy = report.Plugins.Single(static record => record.Identity.EntryType.EndsWith("HealthyTestPlugin",
            StringComparison.Ordinal));
        AssemblyLoadContext? sampleContext = AssemblyLoadContext.GetLoadContext(Expect.NotNull(sample.Instance)
            .GetType().Assembly);
        AssemblyLoadContext? healthyContext = AssemblyLoadContext.GetLoadContext(Expect.NotNull(healthy.Instance)
            .GetType().Assembly);

        await Assert.That(sampleContext).IsTypeOf<PluginLoadContext>();
        await Assert.That(Expect.NotNull(sampleContext).IsCollectible).IsTrue();
        await Assert.That(healthyContext).IsNotSameReferenceAs(sampleContext);
        await Assert.That(sampleContext).IsNotSameReferenceAs(AssemblyLoadContext.Default);

        // One type identity for the contract: the plugin implements the very IPlugin of this test process.
        await Assert.That(Expect.NotNull(sample.Instance).GetType().GetInterfaces()).Contains(typeof(IPlugin));
        await Assert.That(AppDomain.CurrentDomain.GetAssemblies().Any(assembly => !assembly.IsDynamic
            && string.Equals(assembly.Location, coreCopy, StringComparison.OrdinalIgnoreCase))).IsFalse();
    }

    [Test]
    public async Task
        APluginRegistersASettingAndALimitThroughTheSettingsLibraryOfTheApplicationEvenWhenItsFolderShipsOwnCopies()
    {
        using LoaderHarness harness = new("settings-identity");
        string folder = harness.Folder.FilePath("plugins");

        // The plugin folder ships its own copies of both libraries. The loader must ignore them: a copy would be a
        // second
        // SettingsRegistrar and a second LimitDefinition, and the cast of the application's registrar to the plugin's
        // would fail.
        string settingsCopy = TestPluginFiles.CopyInto(typeof(SettingsRegistrar).Assembly.Location, folder);
        string limitsCopy = TestPluginFiles.CopyInto(typeof(LimitValue).Assembly.Location, folder);
        TestAssemblyCompiler.Compile(Path.Combine(folder, "IdentityPlugin.dll"), "IdentityPlugin", """
            using NetworkInspector.Core.Settings;
            using NetworkInspector.Limits;
            using NetworkInspector.Limits.Utility;
            using NetworkInspector.Plugins;
            using NetworkInspector.Settings;
            [NetworkInspector.Plugins.Abstractions.PluginEntry("Test.Identity", "Identity", "")]
            public sealed class IdentityPlugin : IPlugin
            {
                private static readonly LimitDefinition _MaxItems = new("test.identity.maxItems", LimitUnits.Count,
                    100, 1, 1000, new LimitTexts("Largest list", "The largest list.", "A hostile list.",
                        "A clear refusal.", "Smaller values refuse sooner: 10 refuses 11.", "Larger values allow more: 1000 allows 999.",
                        "Every list passes."));
                public void Configure(IPluginBuilder builder) => builder.AddSettings(SettingScope.Application, static registrar =>
                {
                    registrar.RegisterI64Setting("test.identity.level", "Level", "test.identity", 7);
                    registrar.RegisterLimit(_MaxItems);
                });
            }
            """);

        PluginLoadReport report = await harness.LoadAsync([folder]);
        using SettingsManager application = new();
        IReadOnlyList<PluginContributionFailure> failures = harness.Registry.ApplySettings(SettingScope.Application,
            application);

        PluginRecord identity = report.Plugins.Single(static record => record.Identity.Name == "Test.Identity");
        await Assert.That(identity.State).IsEqualTo(PluginState.Loaded);
        await Assert.That(failures).IsEmpty();
        await Assert.That(application.GetI64Setting("test.identity.level")).IsEqualTo(7L);
        await Assert.That(application.GetLimit("test.identity.maxItems")).IsEqualTo((LimitValue?)LimitValue.Of(100));
        await Assert.That(AppDomain.CurrentDomain.GetAssemblies().Any(assembly => !assembly.IsDynamic
            && (string.Equals(assembly.Location, settingsCopy, StringComparison.OrdinalIgnoreCase)
                || string.Equals(assembly.Location, limitsCopy, StringComparison.OrdinalIgnoreCase)))).IsFalse();
    }

    [Test]
    public async Task APrivateDependencyResolvesFromThePluginFolder()
    {
        using LoaderHarness harness = new("private-dep");
        string folder = harness.Folder.FilePath("plugins");
        string dependency = TestAssemblyCompiler.Compile(Path.Combine(folder, "PrivateDep.dll"), "PrivateDep", """
            namespace PrivateDep
            {
                public static class Helper { public static string Value => "private-42"; }
            }
            """);
        TestAssemblyCompiler.Compile(Path.Combine(folder, "PrivateDepPlugin.dll"), "PrivateDepPlugin", """
            using NetworkInspector.Plugins;
            [NetworkInspector.Plugins.Abstractions.PluginEntry("Private.Dep", "Private dependency", "")]
            public sealed class PrivateDepPlugin : IPlugin
            {
                public string PrivateValue => PrivateDep.Helper.Value;
                public void Configure(IPluginBuilder builder) { }
            }
            """, [dependency]);

        PluginLoadReport report = await harness.LoadAsync([folder]);

        PluginRecord plugin = report.Plugins.Single();
        await Assert.That(plugin.State).IsEqualTo(PluginState.Loaded);
        IPlugin instance = (IPlugin)Expect.NotNull(plugin.Instance);
        await Assert.That(Expect.NotNull(instance.GetType().GetProperty("PrivateValue")).GetValue(instance)).IsEqualTo("private-42");

        // The dependency lives in the plugin's context, loaded from the plugin folder.
        Assembly loadedDependency = AppDomain.CurrentDomain.GetAssemblies()
            .Single(assembly => !assembly.IsDynamic && string.Equals(assembly.Location, dependency, StringComparison
                .OrdinalIgnoreCase));
        AssemblyLoadContext? pluginContext = AssemblyLoadContext.GetLoadContext(instance.GetType().Assembly);
        await Assert.That(AssemblyLoadContext.GetLoadContext(loadedDependency)).IsSameReferenceAs(pluginContext);
    }

    /// <summary>
    /// A loaded plugin keeps its load context across garbage collections: the first use of a private dependency after
    /// the
    /// collections still resolves. Catches a loader that holds no reference to the collectible context, whose finalizer
    /// then
    /// unloads it ("AssemblyLoadContext is unloading").
    /// </summary>
    [Test]
    public async Task APrivateDependencyLoadsAfterAGarbageCollection()
    {
        using LoaderHarness harness = new("private-dep-gc");
        string folder = harness.Folder.FilePath("plugins");
        string dependency = TestAssemblyCompiler.Compile(Path.Combine(folder, "PrivateDep.dll"), "PrivateDep",
            "namespace PrivateDep { public static class Helper { public static string Value => \"private-42\"; } }");
        TestAssemblyCompiler.Compile(Path.Combine(folder, "PrivateDepPlugin.dll"), "PrivateDepPlugin", """
            using NetworkInspector.Plugins;
            [NetworkInspector.Plugins.Abstractions.PluginEntry("Private.Dep", "Private dependency", "")]
            public sealed class PrivateDepPlugin : IPlugin
            {
                public string PrivateValue => PrivateDep.Helper.Value;
                public void Configure(IPluginBuilder builder) { }
            }
            """, [dependency]);
        IPlugin instance = (IPlugin)Expect.NotNull((await harness.LoadAsync([folder])).Plugins.Single().Instance);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        await Assert.That(Expect.NotNull(instance.GetType().GetProperty("PrivateValue")).GetValue(instance)).IsEqualTo("private-42");
    }

    [Test]
    public async Task TheContextNameStartsWithThePrefix()
    {
        using LoaderHarness harness = new("context-prefix");
        string folder = harness.Folder.FilePath("plugins");
        TestPluginFiles.CopyInto(TestPluginFiles.Sample, folder);

        PluginRecord sample = (await harness.LoadAsync([folder])).Plugins.Single();
        AssemblyLoadContext context = Expect.NotNull(AssemblyLoadContext.GetLoadContext(Expect.NotNull(sample.Instance)
            .GetType().Assembly));

        await Assert.That(PluginLoadContext.NamePrefix).IsEqualTo("Plugin:");
        await Assert.That(Expect.NotNull(context.Name)).StartsWith(PluginLoadContext.NamePrefix);
    }

    [Test, Property("Card", "TEST-PLUGIN-PRIVATE-DEPS")]
    public async Task PrivateLibrariesStayPrivateAndANewerContractFailsBeforeAnyCode()
    {
        using LoaderHarness harness = new("private-deps-card");
        string abstractions = typeof(IPluginModule).Assembly.Location;

        // Two plugins, each with its own Test.PrivateLib (1.0.0 and 2.0.0) and a copy of the abstractions in its
        // folder.
        string[] folders = new string[2];
        for (int index = 0; index < 2; index++)
        {
            string version = Invariant($"{index + 1}.0.0");
            string folder = harness.Folder.FilePath("p" + (index + 1));
            folders[index] = folder;
            string library = TestAssemblyCompiler.Compile(Path.Combine(folder, "Test.PrivateLib.dll"), "Test.PrivateLib",
                "[assembly: System.Reflection.AssemblyVersion(\"" + version + ".0\")]\nnamespace Test.PrivateLib { public static class Marker { "
                + "public static string Version => typeof(Marker).Assembly.GetName().Version!.ToString(3); } }");
            TestPluginFiles.CopyInto(abstractions, folder);
            TestAssemblyCompiler.Compile(Path.Combine(folder, "P" + (index + 1) + ".dll"), "P" + (index + 1),
                "[NetworkInspector.Plugins.Abstractions.PluginEntry(\"Test.P" + (index + 1) + "\", \"P\", \"\")]\n"
                + "public sealed class Private" + (index + 1) + " : NetworkInspector.Plugins.IPlugin {\n"
                + "  public string PrivateVersion => Test.PrivateLib.Marker.Version;\n"
                + "  public void Configure(NetworkInspector.Plugins.IPluginBuilder builder) { } }", [library], informationalVersion: "1.0.0");
        }

        // A plugin built against a newer abstractions assembly: compiled against this one, then its reference raised to
        // the next
        // major version in the metadata (the AssemblyRef row starts with the major version, two bytes little-endian).
        Version available = Expect.NotNull(typeof(IPluginModule).Assembly.GetName().Version);
        Version newer = new(available.Major + 1, available.Minor, available.Build, available.Revision);
        string newerFolder = harness.Folder.FilePath("newer");
        string marker = Path.Combine(newerFolder, "ctor-ran.txt");
        string newerPlugin = TestAssemblyCompiler.Compile(Path.Combine(newerFolder, "Newer.dll"), "Newer",
            "[NetworkInspector.Plugins.Abstractions.PluginEntry(\"Test.NewerContract\", \"Newer contract\", \"\")]\n"
            + "public sealed class NewerContract : NetworkInspector.Plugins.IPlugin {\n"
            + "  public NewerContract() { System.IO.File.WriteAllText(" + SymbolDisplay.FormatLiteral(marker, quote: true) + ", \"ran\"); }\n"
            + "  public void Configure(NetworkInspector.Plugins.IPluginBuilder builder) { } }", informationalVersion: "1.0.0");
        _RaiseReference(newerPlugin, "NetworkInspector.Plugins.Abstractions", (ushort)newer.Major);

        PluginLoadReport report = await harness.LoadAsync([.. folders, newerFolder]);

        foreach ((string name, string version) in new[] { ("Test.P1", "1.0.0"), ("Test.P2", "2.0.0") })
        {
            PluginRecord record = report.Plugins.Single(record => record.Identity.Name == name);
            IPluginModule instance = Expect.NotNull(record.Instance);
            await Assert.That(record.State).IsEqualTo(PluginState.Loaded);
            await Assert.That(instance.GetType().GetProperty("PrivateVersion")!.GetValue(instance)).IsEqualTo(version);
            System.Reflection.Assembly contract = Expect.NotNull(instance.GetType().GetInterface(nameof(IPluginModule)))
                .Assembly;
            await Assert.That(contract).IsSameReferenceAs(typeof(IPluginModule).Assembly);
        }

        PluginRecord failed = report.Plugins.Single(static record => record.Identity.Name == "Test.NewerContract");
        await Assert.That(failed.State).IsEqualTo(PluginState.Failed);
        await Assert.That(Expect.NotNull(failed.Reason)).Contains("built against NetworkInspector.Plugins.Abstractions " + newer);
        await Assert.That(failed.Reason!).Contains("this application provides " + available);
        await Assert.That(File.Exists(marker)).IsFalse();
    }
    /// <summary>The metadata table of assembly references.</summary>
    private const System.Reflection.Metadata.Ecma335.TableIndex _AssemblyRef = System.Reflection.Metadata.Ecma335
        .TableIndex.AssemblyRef;


    /// <summary>Raises the major version of one assembly reference of a compiled file in place.</summary>
    /// <param name="path">The compiled file.</param>
    /// <param name="referenceName">The referenced assembly's name.</param>
    /// <param name="major">The new major version.</param>
    private static void _RaiseReference(string path, string referenceName, ushort major)
    {
        long offset;
        using (FileStream read = File.OpenRead(path))
        using (PEReader pe = new(read))
        {
            MetadataReader reader = pe.GetMetadataReader();
            AssemblyReferenceHandle handle = reader.AssemblyReferences.Single(candidate =>
                reader.StringComparer.Equals(reader.GetAssemblyReference(candidate).Name, referenceName));
            int row = System.Reflection.Metadata.Ecma335.MetadataTokens.GetRowNumber(handle);
            offset = pe.PEHeaders.MetadataStartOffset
                + System.Reflection.Metadata.Ecma335.MetadataReaderExtensions.GetTableMetadataOffset(reader,
                    _AssemblyRef)
                + ((row - 1) * System.Reflection.Metadata.Ecma335.MetadataReaderExtensions.GetTableRowSize(reader,
                    _AssemblyRef));
        }

        using FileStream write = new(path, FileMode.Open, FileAccess.Write);
        write.Position = offset;
        Span<byte> bytes = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, major);
        write.Write(bytes);
    }

    #endregion

    #region Versions of shared assemblies

    [Test]
    public async Task APluginBuiltAgainstANewerSharedAssemblyFailsWithBothVersionsBeforeItsCodeRuns()
    {
        using LoaderHarness harness = new("newer-shared");
        string available = string.Create(CultureInfo.InvariantCulture,
            $"{Expect.NotNull(typeof(NetworkInspectorBuiltIns).Assembly.GetName().Version)}");

        // NetworkInspector.Protocols is an assembly of the application (it comes from the default context); the plugin
        // is
        // compiled against a stand-in of version 99 that is not shipped, exactly like a plugin built for a newer
        // release.
        PluginRecord record = await _LoadAgainstSharedVersionAsync(harness, "99.0.0.0");

        await Assert.That(record.State).IsEqualTo(PluginState.Failed);
        await Assert.That(Expect.NotNull(record.Reason)).Contains("NetworkInspector.Protocols 99.0.0.0");
        await Assert.That(Expect.NotNull(record.Reason)).Contains("this application provides " + available);
        await Assert.That(Expect.NotNull(record.Reason)).Contains("update the application");

        // No plugin code ran: the instance was never created; the record carries the identity the scan read from
        // metadata.
        await Assert.That(record.Instance).IsNull();
        await Assert.That(record.Identity.Name).IsEqualTo("Versioned.Plugin");
    }

    [Test]
    public async Task APluginBuiltAgainstAnOlderSharedAssemblyLoadsWithTheApplicationsCopy()
    {
        using LoaderHarness harness = new("older-shared");

        PluginRecord record = await _LoadAgainstSharedVersionAsync(harness, "0.0.1.0");

        await Assert.That(record.State).IsEqualTo(PluginState.Loaded);
        await Assert.That(record.Identity.Name).IsEqualTo("Versioned.Plugin");
    }

    #endregion

    #region Helpers

    /// <summary>
    /// Compiles a stand-in of <c>NetworkInspector.Protocols</c> with <paramref name="version"/> outside the plugin
    /// folder, then a
    /// plugin that references it (from a method that never runs, so only the reference matters), and loads the plugin
    /// folder.
    /// </summary>
    /// <param name="harness">The loader harness of the test.</param>
    /// <param name="version">The assembly version of the stand-in the plugin is built against.</param>
    /// <returns>The record of the one plugin.</returns>
    private static async Task<PluginRecord> _LoadAgainstSharedVersionAsync(LoaderHarness harness, string version)
    {
        string standIn = TestAssemblyCompiler.Compile(harness.Folder.FilePath(Path.Combine("build", "NetworkInspector.Protocols.dll")),
            "NetworkInspector.Protocols", "[assembly: System.Reflection.AssemblyVersion(\"" + version + "\")]\n"
            + "namespace VersionProbe { public static class Marker { public static string Text => \"stand-in\"; } }");
        string folder = harness.Folder.FilePath("plugins");
        TestAssemblyCompiler.Compile(Path.Combine(folder, "VersionedPlugin.dll"), "VersionedPlugin", """
            using NetworkInspector.Plugins;
            [NetworkInspector.Plugins.Abstractions.PluginEntry("Versioned.Plugin", "Versioned", "")]
            public sealed class VersionedPlugin : IPlugin
            {
                public void Configure(IPluginBuilder builder) { }
                public static string NeverCalled() => VersionProbe.Marker.Text;
            }
            """, [standIn]);

        return (await harness.LoadAsync([folder])).Plugins.Single();
    }

    #endregion
}
