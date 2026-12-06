// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>The four built-in plugins as the loader sees them: records, contributions, and the stack they
/// build.</summary>
internal sealed class BuiltInPluginTests
{
    #region Helpers

    private static string[] _Names(PluginRecord record, ContributionKind kind) =>
        [.. record.Contributions.Where(entry => entry.Kind == kind).Select(static entry => entry.Name)];

    private static string _ExpectedVersion()
    {
        string informational = Expect.NotNull(typeof(NetworkInspectorBuiltIns).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()).InformationalVersion;
        int plus = informational.IndexOf('+', StringComparison.Ordinal);
        return plus < 0
            ? informational
            : informational[..plus];
    }

    private static string[] _ProtocolNames(Stack stack) => [.. stack.Protocols.ToArray().Select(static p => p.Name)
        .Order(StringComparer.Ordinal)];

    /// <summary>The name and the UI name of a row, as one text for an ordered comparison.</summary>
    /// <param name="identity">The row identity.</param>
    /// <returns><c>name|uiName</c>.</returns>
    private static string _NameAndUiName(PluginIdentity identity) => identity.Name + "|" + identity.UiName;

    /// <summary>The name and license of the inventory's own plugin entry, the entry the license column of the plugin
    /// list shows.</summary>
    /// <param name="licenses">The inventory; must hold exactly one plugin entry.</param>
    /// <returns><c>name:license</c>.</returns>
    private static string _OwnLicense(LicenseInventory? licenses)
    {
        LicenseEntry own = Expect.NotNull(licenses).Entries.Single(static entry => entry.Kind == LicenseEntryKind
            .Plugin);
        return own.Name + ":" + own.License;
    }

    #endregion

    #region Identity

    [Test]
    [Category("Slow")] // Slow by design: loads the four built-ins and their protocol tables.
    public async Task TheScanReadsTheIdentityAndLicenseOfEachBuiltInFromMetadata()
    {
        using LoaderHarness harness = new("builtins-scan");

        await harness.LoadAsync([], NetworkInspectorBuiltIns.Types);

        ScannedPlugin[] rows = [.. Expect.NotNull(harness.LastScan).Plugins];
        await Assert.That(rows.Select(static row => _NameAndUiName(Expect.NotNull(row.Identity))).ToArray())
            .IsEquivalentTo(
            ["NetworkInspector.StandardProtocols|Standard protocols", "NetworkInspector.FileSources|File sources",
                "NetworkInspector.RandomSource|Random source", "NetworkInspector.LiveSource|Live source",
                "NetworkInspector.Exporters|Exporters"], CollectionOrdering.Matching);
        foreach (ScannedPlugin row in rows)
        {
            await Assert.That(Expect.NotNull(row.Identity).Version).IsEqualTo(_ExpectedVersion());
            await Assert.That(_OwnLicense(row.Licenses)).IsEqualTo("NetworkInspector.BuiltInPlugins:MIT");
        }
    }

    #endregion

    #region Instances

    [Test]
    public async Task TypesListsTheFourEntryTypesInTheFixedOrder()
    {
        IReadOnlyList<Type> types = NetworkInspectorBuiltIns.Types;

        await Assert.That(types.Select(static type => Expect.NotNull(type.GetCustomAttribute<PluginEntryAttribute>())
            .Name).ToArray()).IsEquivalentTo(
            ["NetworkInspector.StandardProtocols", "NetworkInspector.FileSources", "NetworkInspector.RandomSource",
                "NetworkInspector.LiveSource", "NetworkInspector.Exporters"],
            CollectionOrdering.Matching);
        foreach (Type type in types)
        {
            await Assert.That(type.IsPublic && type.IsSealed && typeof(IPlugin).IsAssignableFrom(type)).IsTrue();
        }
    }

    #endregion

    #region Contributions

    [Test]
    [Category("Slow")] // Slow by design: loads the four built-ins and their protocol tables.
    public async Task TheLoaderRecordsFourLoadedBuiltInsWithTheirContributions()
    {
        using LoaderHarness harness = new("builtins-records");

        PluginLoadReport report = await harness.LoadAsync([], NetworkInspectorBuiltIns.Types);

        await Assert.That(report.Plugins.Count).IsEqualTo(5);
        foreach (PluginRecord record in report.Plugins)
        {
            string kinds = string.Join(",", record.Identity.Kinds);
            await Assert.That(Invariant(
                $"{record.Identity.Name}:{record.State}:{record.Identity.BuiltIn}:{kinds}:{record.Identity.Version}"))
                .IsEqualTo(Invariant($"{record.Identity.Name}:Loaded:True:networkinspector:{_ExpectedVersion()}"));
            await Assert.That(_OwnLicense(record.Licenses)).IsEqualTo("NetworkInspector.BuiltInPlugins:MIT");
        }

        PluginRecord protocols = report.Plugins.Single(static r => r.Identity.Name == "NetworkInspector.StandardProtocols");
        string[] protocolNames = _Names(protocols, NetworkInspectorContributionKinds.Protocol);
        await Assert.That(protocolNames).Contains("eth");
        await Assert.That(protocolNames).Contains("ip");
        await Assert.That(protocolNames).Contains("udp");
        await Assert.That(protocolNames).Contains("tcp");
        await Assert.That(protocolNames).Contains("dns");
        await Assert.That(protocolNames).Contains("http");
        await Assert.That(_Names(protocols, NetworkInspectorContributionKinds.Heuristic).Length).IsGreaterThanOrEqualTo(
            3);
        await Assert.That(_Names(protocols, NetworkInspectorContributionKinds.Reassembly)).Contains("dns");
        await Assert.That(_Names(protocols, NetworkInspectorContributionKinds.Reassembly)).Contains("http");
        await Assert.That(_Names(protocols, NetworkInspectorContributionKinds.Setting)).Contains("tcp.relative_sequence_numbers");
        await Assert.That(_Names(protocols, NetworkInspectorContributionKinds.Setting)).Contains("signal_message.config_file");

        // The file sources, the random source, and the exporters each register exactly their own kinds.
        PluginRecord fileSources = report.Plugins.Single(static r => r.Identity.Name == "NetworkInspector.FileSources");
        await Assert.That(_Names(fileSources, NetworkInspectorContributionKinds.Source))
            .IsEquivalentTo(["BLF", "PCAPNG", "PCAP", "ASC"], CollectionOrdering.Matching);
        string[] fileSourceSettings = _Names(fileSources, NetworkInspectorContributionKinds.Setting);
        await Assert.That(fileSourceSettings).Contains("cache.memoryBudget");
        await Assert.That(fileSourceSettings).Contains("cache.maxSpillSize");
        await Assert.That(_Names(report.Plugins.Single(static r => r.Identity.Name == "NetworkInspector.RandomSource"),
            NetworkInspectorContributionKinds.Source))
            .IsEquivalentTo(["Random"], CollectionOrdering.Matching);
        PluginRecord liveSource = report.Plugins.Single(static r => r.Identity.Name == "NetworkInspector.LiveSource");
        await Assert.That(_Names(liveSource, NetworkInspectorContributionKinds.Source))
            .IsEquivalentTo(["Live"], CollectionOrdering.Matching);
        await Assert.That(_Names(liveSource, NetworkInspectorContributionKinds.Setting).Order().ToArray())
            .IsEquivalentTo(["live.kernelBufferSize", "live.maxFilterLength", "live.maxInterfaces", "live.snapLength"], CollectionOrdering.Matching);
        await Assert.That(_Names(report.Plugins.Single(static r => r.Identity.Name == "NetworkInspector.Exporters"),
            NetworkInspectorContributionKinds.Exporter))
            .IsEquivalentTo(["BLF", "PCAPNG", "ASC", "CSV", "JSON", "Text", "PBF", "Parquet", "DuckDB"], CollectionOrdering.Matching);
        await Assert.That(harness.Registry.Sources.Count).IsEqualTo(6);
        await Assert.That(harness.Registry.FrameExporters.Count).IsEqualTo(3);
        await Assert.That(harness.Registry.PacketExporters.Count).IsEqualTo(6);
    }

    [Test]
    [Category("Slow")]
    public async Task ACopyOfTheAssemblyInAPluginFolderIsADuplicateNotASecondLoad()
    {
        using LoaderHarness harness = new("builtins-duplicate");
        string pluginFolder = Path.Combine(harness.Folder.Path, "plugins");
        TestPluginFiles.CopyInto(typeof(NetworkInspectorBuiltIns).Assembly.Location, pluginFolder);

        PluginLoadReport report = await harness.LoadAsync([pluginFolder], NetworkInspectorBuiltIns.Types);

        // The built-ins come first; the copies found in the folder lose against them by name.
        await Assert.That(report.Plugins.Count(static r => r.State == PluginState.Loaded && r.Identity.BuiltIn))
            .IsEqualTo(5);
        await Assert.That(report.Plugins.Where(static r => !r.Identity.BuiltIn).All(static r => r.State != PluginState
            .Loaded)).IsTrue();
        await Assert.That(harness.Registry.Sources.Count).IsEqualTo(6);
    }

    #endregion

    #region Stack

    [Test]
    public async Task TheBuiltInStackEqualsTheStackOfTheDirectRegistration()
    {
        using LoaderHarness harness = new("builtins-stack");
        await harness.LoadAsync([], NetworkInspectorBuiltIns.Types);
        using SettingsManager viaPluginSettings = new();
        using SettingsManager directSettings = new();
        StackBuilder viaPlugins = new(viaPluginSettings, new FrameInterfaceRegistry());
        StackBuilder direct = new(directSettings, new FrameInterfaceRegistry());

        IReadOnlyList<PluginContributionFailure> failures = harness.Registry.ApplyStackContributions(viaPlugins);
        direct.RegisterStandardProtocols();
        Stack pluginStack = viaPlugins.Build();
        Stack directStack = direct.Build();

        await Assert.That(failures).IsEmpty();
        await Assert.That(_ProtocolNames(pluginStack)).IsEquivalentTo(_ProtocolNames(directStack), CollectionOrdering
            .Matching);
        await Assert.That(pluginStack.Fields.ToArray().Select(static f => f.Name).Order(StringComparer.Ordinal)
            .ToArray())
            .IsEquivalentTo(directStack.Fields.ToArray().Select(static f => f.Name).Order(StringComparer.Ordinal)
                .ToArray(),
                CollectionOrdering.Matching);
        await Assert.That(pluginStack.ProtocolTableInfos.ToArray().Select(static t => t.Name).Order(StringComparer
            .Ordinal).ToArray())
            .IsEquivalentTo(directStack.ProtocolTableInfos.ToArray().Select(static t => t.Name).Order(StringComparer
                .Ordinal).ToArray(),
                CollectionOrdering.Matching);
    }

    [Test]
    public async Task ConfigurationWarningsAreLoggedOnceTheProtocolsPluginIsStarted()
    {
        using LoaderHarness harness = new("builtins-warning");
        using LifecycleContexts contexts = new();
        PluginLoadReport report = await harness.LoadAsync([], NetworkInspectorBuiltIns.Types);
        PluginRecord record = report.Plugins.Single(static r => r.Identity.Name == "NetworkInspector.StandardProtocols");
        IPlugin plugin = (IPlugin)Expect.NotNull(record.Instance);
        string missing = Path.Combine(harness.Folder.Path, "missing-signals.json");

        // The probe build at load time ran without a log: nothing was logged, and nothing is replayed at the start.
        await plugin.StartAsync(contexts.For(record), CancellationToken.None);
        await Assert.That(contexts.LogOf(record.Identity.Name)).IsEmpty();

        // A stack with a clean profile has nothing to report; a profile that points to a missing file makes the next
        // stack
        // report it. Every stack gets a settings manager of its own, as every session does.
        using SettingsManager clean = new();
        harness.Registry.ApplyStackContributions(new StackBuilder(clean, new()));
        await Assert.That(contexts.LogOf(record.Identity.Name)).IsEmpty();
        using SettingsManager broken = new();
        broken.PreloadValue("signal_message.config_file", SettingValue.String(missing));
        harness.Registry.ApplyStackContributions(new StackBuilder(broken, new()));

        IReadOnlyList<LogEntry> entries = contexts.LogOf(record.Identity.Name);
        await Assert.That(entries.Count).IsEqualTo(1);
        await Assert.That(entries[0].Level).IsEqualTo("Warning");
        await Assert.That(entries[0].Text).Contains("signal_message.config_file");

        // After the stop a late stack build writes nothing into the log.
        await plugin.StopAsync(CancellationToken.None);
        using SettingsManager late = new();
        late.PreloadValue("signal_message.config_file", SettingValue.String(missing));
        harness.Registry.ApplyStackContributions(new StackBuilder(late, new()));
        await Assert.That(contexts.LogOf(record.Identity.Name).Count).IsEqualTo(1);
    }

    #endregion
}
