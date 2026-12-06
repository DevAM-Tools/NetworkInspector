// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>The quickstarts of the plugin package READMEs, run as tests so that the documented code cannot go
/// stale.</summary>
/// <remarks>
/// Sync: NetworkInspector.Plugins.Abstractions/README.md § Write a plugin kind and § Write a plugin (the nested types
/// and
/// the body of <see cref="DefineAPluginKind"/>); NetworkInspector.Plugins.Loader/README.md § Load, run, and stop
/// plugins (the body
/// of <see cref="ScanLoadStartStop"/>; the README reads the folder from <c>args[0]</c> and writes to the console, the
/// test uses an
/// empty folder and a <see cref="StringWriter"/>); NetworkInspector.Plugins.Registry/README.md § Quickstart (the body
/// of
/// <see cref="RegisterTheNetworkInspectorKind"/>). A change is made in the README and the test together.</remarks>
[NotInParallel("plugin-loader-console")]
public sealed class ReadmeQuickstartTests
{
    #region Plugins.Abstractions

    [Test, Property("Card", "TEST-DOC-README")]
    public async Task DefineAPluginKind()
    {
        ContributionRecorder recorder = new("Acme.Counter");
        SamplePluginBuilder builder = new("Acme.Counter", recorder);
        new AcmeCounterPlugin().Configure(builder);
        builder.Commit();

        await Assert.That(builder.Committed).IsTrue();
        await Assert.That(builder.Discarded).IsFalse();
        await Assert.That(typeof(AcmeCounterPlugin).GetCustomAttribute<PluginEntryAttribute>()!.Name).IsEqualTo("Acme.Counter");
    }

    /// <summary>
    /// The README's builder keeps the builder contract: while the plugin configures, neither call is allowed, and a
    /// committed
    /// builder is sealed. Catches a README sample that lets a plugin publish or withdraw itself.
    /// </summary>
    [Test]
    public async Task TheReadmeBuilderRefusesCallsWhileConfiguringAndAfterCommit()
    {
        ContributionRecorder recorder = new("Acme.Counter");
        SamplePluginBuilder builder = new("Acme.Counter", recorder);

        recorder.BeginConfigure();
        await Assert.That(builder.Commit).Throws<InvalidOperationException>();
        await Assert.That(builder.Discard).Throws<InvalidOperationException>();
        recorder.EndConfigure();
        builder.Commit();

        await Assert.That(builder.Commit).Throws<InvalidOperationException>();
        await Assert.That(builder.Committed).IsTrue();
        await Assert.That(builder.Discarded).IsFalse();
    }

    /// <summary>The builder of the README's kind: collects what a plugin declares; committed or discarded by the
    /// loader.</summary>
    public sealed class SamplePluginBuilder : IPluginBuilderStage
    {
        /// <summary>The recorder of the plugin's contributions.</summary>
        private readonly ContributionRecorder _Recorder;

        /// <summary>Creates the builder of one plugin.</summary>
        /// <param name="pluginName">The plugin.</param>
        /// <param name="recorder">Its recorder.</param>
        public SamplePluginBuilder(string pluginName, ContributionRecorder recorder)
        {
            PluginName = pluginName;
            _Recorder = recorder;
        }

        /// <inheritdoc/>
        public string PluginName { get; }

        /// <summary>Whether the loader committed the builder.</summary>
        public bool Committed { get; private set; }

        /// <summary>Whether the loader discarded the builder.</summary>
        public bool Discarded { get; private set; }

        /// <summary>Declares one item.</summary>
        /// <param name="item">The item.</param>
        public void Add(string item) => _Recorder.Record(new ContributionKind("item"), item, "");

        /// <inheritdoc/>
        /// <exception cref="InvalidOperationException">The plugin is still configuring, or the builder was committed or
        /// discarded.</exception>
        public void Commit()
        {
            // The loader decides: a plugin that calls this while it configures must not publish itself.
            if (_Recorder.IsConfiguring || Committed || Discarded)
            {
                throw new InvalidOperationException("The builder is sealed or its plugin is still configuring.");
            }

            Committed = true;
        }

        /// <inheritdoc/>
        /// <exception cref="InvalidOperationException">The plugin is still configuring.</exception>
        public void Discard()
        {
            if (_Recorder.IsConfiguring)
            {
                throw new InvalidOperationException("A plugin cannot discard its own builder.");
            }

            Discarded = true;
        }
    }

    /// <summary>The README's plugin kind.</summary>
    public interface ISamplePlugin : IPluginModule<SamplePluginBuilder>;

    /// <summary>The README's plugin.</summary>
    [PluginEntry("Acme.Counter", "Acme counter", "Counts Acme frames.")]
    [PluginRequiresHost("1.0.0", MaximumExclusive = "2.0.0")]
    public sealed class AcmeCounterPlugin : ISamplePlugin
    {
        /// <inheritdoc/>
        public void Configure(SamplePluginBuilder builder) => builder.Add("acme.counter");
    }

    #endregion

    #region Plugins.Loader

    [Test, Property("Card", "TEST-DOC-README"), Category("Slow")]
    public async Task ScanLoadStartStop()
    {
        using TempFolder temp = new("readme");
        string appFolder = Path.Combine(temp.Path, "my-analyzer");
        string pluginFolder = Path.Combine(temp.Path, "plugins");
        _ = Directory.CreateDirectory(pluginFolder);
        StringWriter output = new();

        // 1. Application settings: the plugin paths and the five plugin limits.
        using SettingsManager application = new();
        PluginPathsSetting.Register(application);
        PluginLimits.Register(application);
        Limit Live(LimitDefinition definition) => application.GetLiveLimit(definition.Key)!;
        PluginLimitTexts texts = PluginLimitTexts.WithChangeHint(static definition => Invariant($"Change {definition.Key} in the settings."));

        // 2. Scan by metadata (no plugin code runs), then load the kind networkinspector into a registry.
        using PluginRegistry registry = new();
        PluginLoader loader = new(new PluginLoaderOptions(Path.Combine(appFolder, "plugin-scan-cache.json"), "My Analyzer",
            new SemanticVersion(1, 0, 0), [NetworkInspectorPlugins.Kind(registry)], NetworkInspectorBuiltIns.Types,
            new PluginLoaderLimits(Live(PluginLimits.MetadataSize), Live(PluginLimits.CallTimeout)), texts));
        PluginScan scan = loader.Scan([pluginFolder], CancellationToken.None);
        PluginLoadReport report = await loader.LoadAsync(scan, CancellationToken.None);
        foreach (PluginRecord record in report.Plugins)
        {
            output.WriteLine(Invariant(
                $"{record.Identity.Name} {record.Identity.Version}: {record.State} {record.Reason}"));
        }

        // 3. Plugin settings, then a stack with every protocol of every loaded plugin.
        registry.ApplySettings(SettingScope.Application, application);
        using SettingsManager profile = new();
        registry.ApplySettings(SettingScope.Profile, profile);
        StackBuilder builder = new(new SettingsManager(), new FrameInterfaceRegistry());
        registry.ApplyStackContributions(builder);
        using Stack stack = builder.Build();

        // 4. Start the plugins (each bounded by plugins.startTimeout); each gets a context with its log, data folder,
        // and settings.
        Dictionary<string, PluginContext> contexts = new(StringComparer.OrdinalIgnoreCase);
        IPluginContext ContextFor(PluginRecord record)
        {
            string name = record.Identity.Name;
            if (!contexts.TryGetValue(name, out PluginContext? context))
            {
                string data = Path.Combine(appFolder, "plugins-data", StorageNames.ToStorageName(name));
                context = new PluginContext(name, new WriterLog(name, output), data, application, profile);
                contexts[name] = context;
            }

            return context;
        }

        report = await PluginLifecycle.StartAsync(report, registry.Disable, ContextFor,
            PluginLimits.TimeoutOf(Live(PluginLimits.StartTimeout)), texts, CancellationToken.None);

        // 5. Stop in reverse order (each bounded by plugins.stopTimeout), then release the contexts.
        await PluginLifecycle.StopAsync(report, ContextFor, PluginLimits.TimeoutOf(Live(PluginLimits.StopTimeout)),
            texts);
        foreach (PluginContext context in contexts.Values)
        {
            context.Dispose();
        }

        string printed = output.ToString();
        await Assert.That(printed).Contains("NetworkInspector.StandardProtocols ");
        await Assert.That(printed).Contains(": Loaded");
        await Assert.That(report.Plugins.All(static record => record.State == PluginState.Loaded)).IsTrue().Because(
            printed);
    }

    /// <summary>The README's console log, writing to the test's writer.</summary>
    /// <param name="plugin">The plugin.</param>
    /// <param name="output">The writer.</param>
    private sealed class WriterLog(string plugin, TextWriter output) : IPluginLog
    {
        /// <inheritdoc/>
        public void Info(string text) => output.WriteLine(Invariant($"Info {plugin}: {text}"));

        /// <inheritdoc/>
        public void Warning(string text) => output.WriteLine(Invariant($"Warning {plugin}: {text}"));

        /// <inheritdoc/>
        public void Error(string text, Exception? exception = null) => output.WriteLine(Invariant(
            $"Error {plugin}: {text} {exception?.Message}"));
    }

    #endregion

    #region Plugins.Registry

    [Test, Property("Card", "TEST-DOC-README")]
    public async Task RegisterTheNetworkInspectorKind()
    {
        using TempFolder temp = new("readme");
        string cacheFile = Path.Combine(temp.Path, "plugin-scan-cache.json");

        // README quickstart begins
        // The registry publishes what the plugins of the kind networkinspector contribute; the built-ins add the
        // standard sources.
        using PluginRegistry registry = new();
        PluginKind kind = NetworkInspectorPlugins.Kind(registry);
        using SettingsManager application = new();
        PluginLimits.Register(application);
        PluginLoader loader = new(new PluginLoaderOptions(cacheFile, "My Analyzer", new SemanticVersion(1, 0, 0), [kind],
            NetworkInspectorBuiltIns.Types, new PluginLoaderLimits(application.GetLiveLimit(PluginLimits.MetadataSize
                .Key)!,
                application.GetLiveLimit(PluginLimits.CallTimeout.Key)!), PluginLimitTexts.WithChangeHint(static _ =>
                    "Change it in the settings.")));
        PluginLoadReport report = await loader.LoadAsync(loader.Scan([], CancellationToken.None), CancellationToken
            .None);
        bool hasFiles = registry.TryGetSource("pcapng", out _, out _);
        // README quickstart ends

        await Assert.That(report.Plugins.Count).IsGreaterThan(0);
        await Assert.That(hasFiles).IsTrue();
    }

    #endregion
}
