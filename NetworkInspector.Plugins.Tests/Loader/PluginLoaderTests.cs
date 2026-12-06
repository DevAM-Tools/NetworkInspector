// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>
/// The loader's own rules: option validation, cancellation, rows that pass through, the configure and commit of several
/// kinds (all or nothing), the release of a load context without a loaded plugin, and the load time.
/// </summary>
internal sealed class PluginLoaderTests
{
    #region Helpers

    /// <summary>Options of a test with one extra kind set.</summary>
    private static PluginLoaderOptions _Options(LoaderHarness harness, IReadOnlyList<Type>? builtIns = null,
        IReadOnlyList<PluginKind>? kinds = null) =>
        LoaderHarness.Options(harness.Registry, harness.CacheFile, builtIns, kinds);

    /// <summary>Loads through a fresh loader.</summary>
    private static async Task<PluginLoadReport> _LoadAsync(PluginLoaderOptions options, IReadOnlyList<string> paths)
    {
        PluginLoader loader = new(options);
        return await loader.LoadAsync(loader.Scan(paths, CancellationToken.None), CancellationToken.None);
    }

    /// <summary>A weak reference to the loaded assembly of a file; not inlined, so no strong reference stays on the
    /// stack.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference? _WeakAssembly(string path)
    {
        System.Reflection.Assembly? assembly = AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(candidate => !candidate.IsDynamic && string.Equals(candidate.Location, path,
                StringComparison.OrdinalIgnoreCase));
        return assembly is null
            ? null
            : new WeakReference(assembly);
    }

    #endregion

    #region Constructor

    [Test]
    public async Task ANullOptionsObjectIsRefused() =>
        await Assert.That(() => new PluginLoader(null!))
            .Throws<ArgumentNullException>(); // deliberate null: proves the guard

    [Test]
    public async Task EveryBrokenOptionIsRefused()
    {
        using LoaderHarness harness = new("loader-options");
        PluginLoaderOptions valid = _Options(harness);
        Limit wrongHolder = new LimitWriter(PluginLimits.StartTimeout).Limit;

        await Assert.That(() => new PluginLoader(valid with { ScanCacheFile = " " })).Throws<ArgumentException>();
        await Assert.That(() => new PluginLoader(valid with { ApplicationName = string.Empty }))
            .Throws<ArgumentException>();
        await Assert.That(() => new PluginLoader(valid with { ApplicationName = new string('a', 201) }))
            .Throws<ArgumentException>();
        await Assert.That(() => new PluginLoader(valid with { Kinds = [null!] }))
            .Throws<ArgumentException>(); // deliberate null entry
        await Assert.That(() => new PluginLoader(valid with { Kinds = [.. valid.Kinds, .. valid.Kinds] }))
            .Throws<ArgumentException>();
        await Assert.That(() => new PluginLoader(valid with { BuiltInPlugins = [null!] }))
            .Throws<ArgumentException>(); // deliberate null entry
        await Assert.That(() => new PluginLoader(valid with { BuiltInPlugins = [typeof(TestStageBuilder)] }))
            .Throws<ArgumentException>();
        await Assert.That(() => new PluginLoader(valid with { BuiltInPlugins = [typeof(NoEntryBuiltIn)] }))
            .Throws<ArgumentException>();
        await Assert.That(() => new PluginLoader(valid with { BuiltInPlugins = [typeof(NoConstructorBuiltIn)] }))
            .Throws<ArgumentException>();
        await Assert.That(() => new PluginLoader(valid with { BuiltInPlugins = [typeof(TwoKindsPlugin),
            typeof(TwoKindsPlugin)] }))
            .Throws<ArgumentException>();
        await Assert.That(() => new PluginLoader(valid with { Limits = valid.Limits with { MetadataSize =
            wrongHolder } })).Throws<ArgumentException>();
        await Assert.That(() => new PluginLoader(valid with { Limits = valid.Limits with { CallTimeout =
            wrongHolder } })).Throws<ArgumentException>();
        await Assert.That(() => new PluginLoader(valid with { Texts = null! }))
            .Throws<ArgumentNullException>(); // deliberate null
        await Assert.That(() => new PluginLoader(valid with { Kinds = null! }))
            .Throws<ArgumentNullException>(); // deliberate null
    }

    [Test]
    public async Task TheConstructorRefusesNothingForAnyHostVersion()
    {
        using LoaderHarness harness = new("loader-host-any");

        PluginLoader loader = new(_Options(harness) with { HostVersion = default });

        await Assert.That(loader.Scan([], CancellationToken.None).Plugins).IsEmpty();
    }

    #endregion

    #region Scan and load

    [Test]
    public async Task NullAndBlankPathsAndANullScanAreRefused()
    {
        using LoaderHarness harness = new("loader-paths");
        PluginLoader loader = new(_Options(harness));

        await Assert.That(() => loader.Scan(null!, CancellationToken.None))
            .Throws<ArgumentNullException>(); // deliberate null
        await Assert.That(() => loader.Scan([null!], CancellationToken.None))
            .Throws<ArgumentException>(); // deliberate null entry
        await Assert.That(() => loader.Scan([" "], CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(async () => await loader.LoadAsync(null!, CancellationToken.None))
            .Throws<ArgumentNullException>(); // deliberate null
    }

    [Test]
    public async Task ACancelledTokenThrowsBeforeAnythingIsLoadedOrWritten()
    {
        using LoaderHarness harness = new("loader-cancel");
        string folder = harness.Folder.FilePath("plugins");
        TestPluginFiles.CopyInto(TestPluginFiles.Sample, folder);
        PluginLoader loader = new(_Options(harness));
        using CancellationTokenSource cancelled = new();
        await cancelled.CancelAsync();

        await Assert.That(() => loader.Scan([folder], cancelled.Token)).Throws<OperationCanceledException>();
        await Assert.That(File.Exists(harness.CacheFile)).IsFalse();
    }

    [Test]
    public async Task ALoadCancelledBeforeConfigureThrowsAndPublishesNothing()
    {
        using LoaderHarness harness = new("loader-cancel-load");
        PluginLoader loader = new(_Options(harness, [typeof(FileSourcesPlugin)]));
        PluginScan scan = loader.Scan([], CancellationToken.None);
        using CancellationTokenSource cancelled = new();
        await cancelled.CancelAsync();

        await Assert.That(async () => await loader.LoadAsync(scan, cancelled.Token))
            .Throws<OperationCanceledException>();
        await Assert.That(harness.Registry.TryGetSource("pcapng", out _, out _)).IsFalse();
    }

    [Test]
    public async Task AScanOfAnotherLoaderWithForeignBuiltInsIsRefused()
    {
        using LoaderHarness harness = new("loader-foreign-scan");
        PluginScan scan = new PluginLoader(_Options(harness, [typeof(FileSourcesPlugin)])).Scan([], CancellationToken
            .None);
        PluginLoader other = new(_Options(harness));

        await Assert.That(async () => await other.LoadAsync(scan, CancellationToken.None)).Throws<ArgumentException>();
    }

    [Test]
    public async Task SkippedAndFailedScanRowsPassThroughWithTheirReason()
    {
        using LoaderHarness harness = new("loader-pass-through");
        string gone = harness.Folder.FilePath("gone");
        string folder = harness.Folder.FilePath("plugins");
        _ = VersionedPlugins.Write(folder, "Test.OldVersion", "1.0");

        PluginLoadReport report = await _LoadAsync(_Options(harness, kinds: [KindContracts.SampleKind()]), [gone,
            folder]);

        PluginRecord missing = report.Plugins.Single(record => record.Identity.Path == gone);
        await Assert.That(missing.State).IsEqualTo(PluginState.Failed);
        await Assert.That(missing.Reason).IsEqualTo("Configured plugin path not found.");
        await Assert.That(missing.Identity.Name).IsEqualTo("gone");
        PluginRecord skipped = report.Plugins.Single(record => record.Identity.Name == "Test.OldVersion");
        await Assert.That(skipped.State).IsEqualTo(PluginState.Skipped);
        await Assert.That(skipped.Reason).IsEqualTo("version '1.0' is not a semantic version");
        await Assert.That(skipped.Instance).IsNull();
    }

    [Test]
    public async Task TheHostVersionReachesTheSelection()
    {
        using LoaderHarness harness = new("loader-host-version");
        string folder = harness.Folder.FilePath("plugins");
        _ = VersionedPlugins.Write(folder, "Test.NeedsNewer", "1.0.0", requiresMinimum: "1.1.0");

        PluginLoadReport report = await harness.LoadAsync([folder], extraKinds: [KindContracts.SampleKind()],
            hostVersion: new SemanticVersion(1, 0, 0));

        await Assert.That(report.Plugins.Single().State).IsEqualTo(PluginState.Skipped);
        await Assert.That(report.Plugins.Single().Reason).IsEqualTo("needs Test Application 1.1.0 or newer, this is 1.0.0");
    }

    #endregion

    #region Kinds, configure, commit

    [Test]
    public async Task ABuilderFactoryThatThrowsFailsThePlugin()
    {
        using LoaderHarness harness = new("loader-factory-throws");

        PluginLoadReport report = await _LoadAsync(_Options(harness, [typeof(AlphaThrowsPlugin)], [LoaderTestKinds
            .ThrowingAlpha()]), []);

        PluginRecord record = report.Plugins.Single();
        await Assert.That(record.State).IsEqualTo(PluginState.Failed);
        await Assert.That(record.Reason).IsEqualTo("the builder of kind alpha could not be created: InvalidOperationException: factory boom");
    }

    [Test]
    public async Task ADiscardThatThrowsAppendsToTheReason()
    {
        using LoaderHarness harness = new("loader-discard-throws");
        LoaderTestKinds kinds = new();

        PluginLoadReport report = await _LoadAsync(
            _Options(harness, [typeof(AlphaThrowsPlugin)], [kinds.Alpha(static builder => builder.ThrowOnDiscard =
                true)]), []);

        PluginRecord record = report.Plugins.Single();
        await Assert.That(record.State).IsEqualTo(PluginState.Failed);
        await Assert.That(record.Reason).IsEqualTo(
            "Configure (alpha) failed: InvalidOperationException: configure boom; discard failed: InvalidOperationException: discard boom");
        await Assert.That(kinds.Builders.Single().Discarded).IsTrue();
    }

    [Test]
    public async Task APluginOfTwoKindsIsConfiguredOncePerKindAndCommittedWhole()
    {
        using LoaderHarness harness = new("loader-two-kinds");
        LoaderTestKinds kinds = new();

        PluginLoadReport report = await _LoadAsync(_Options(harness, [typeof(TwoKindsPlugin)], [kinds.Alpha(), kinds
            .Beta()]), []);

        PluginRecord record = report.Plugins.Single();
        await Assert.That(record.State).IsEqualTo(PluginState.Loaded);
        await Assert.That(record.Identity.Kinds).IsEquivalentTo(["alpha", "beta"]);
        await Assert.That(kinds.Builders.Select(static builder => builder.GetType())).IsEquivalentTo([
            typeof(AlphaBuilder), typeof(BetaBuilder)]);
        await Assert.That(kinds.Builders.All(static builder => builder.Committed && !builder.Discarded)).IsTrue();
    }

    [Test]
    public async Task TheSecondKindsCommitFailureWithdrawsTheFirstKindsCommit()
    {
        using LoaderHarness harness = new("loader-commit-withdraw");
        LoaderTestKinds kinds = new();

        PluginLoadReport report = await _LoadAsync(
            _Options(harness, [typeof(TwoKindsPlugin)], [kinds.Alpha(), kinds.Beta(static builder => builder
                .ThrowOnCommit = true)]), []);

        PluginRecord record = report.Plugins.Single();
        await Assert.That(record.State).IsEqualTo(PluginState.Failed);
        await Assert.That(record.Reason).IsEqualTo("Registration failed: InvalidOperationException: commit boom");
        await Assert.That(record.Contributions).IsEmpty();
        TestStageBuilder alpha = kinds.Builders[0];
        await Assert.That(alpha.Committed).IsTrue();
        await Assert.That(alpha.Discarded).IsTrue();
    }

    [Test]
    [Category("Slow")]
    // Other tests list the loaded assemblies (AppDomain.GetAssemblies) and would hold the collectible one alive.
    [NotInParallel]
    public async Task AContextWithoutALoadedPluginIsUnloaded()
    {
        // Slow by design: compiles a plugin and collects garbage until the collectible context is gone. The plugin
        // fails without
        // running code of its own (no parameterless constructor), so no exception of the plugin keeps its assembly
        // referenced.
        using LoaderHarness harness = new("loader-unload");
        string folder = harness.Folder.FilePath("plugins");
        string path = TestAssemblyCompiler.Compile(Path.Combine(folder, "Throws.dll"), "UnloadThrows",
            "namespace P { [NetworkInspector.Plugins.Abstractions.PluginEntry(\"Test.UnloadThrows\", \"Unload throws\", \"\")]\n"
            + "public sealed class Throws : NetworkInspector.Plugins.IPlugin { public Throws(int value) { _ = value; }\n"
            + "public void Configure(NetworkInspector.Plugins.IPluginBuilder builder) { } } }", informationalVersion: "1.0.0");

        PluginLoadReport report = await harness.LoadAsync([folder]);
        WeakReference? weak = _WeakAssembly(path);

        await Assert.That(report.Plugins.Single().State).IsEqualTo(PluginState.Failed);
        await Assert.That(report.Plugins.Single().Reason).IsEqualTo("Entry type 'P.Throws' needs a public parameterless constructor.");
        await Assert.That(weak).IsNotNull();
        for (int round = 0; round < 200 && weak!.IsAlive; round++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            await Task.Yield();
        }

        await Assert.That(weak!.IsAlive).IsFalse();
    }

    #endregion

    #region Load time

    [Test]
    [Category("Slow")]
    [NotInParallel] // Measures elapsed time: tests beside it would stretch the measured time.
    public async Task TheTimeOfAConstructorIsCountedOnceInTheLoadTime()
    {
        // The constructor spins for at least 1000 ms (a busy wait, so that no sleep and no clock fake is needed) and
        // runs once.
        // A load time of twice that or more can only mean that the same span was added twice; 1000 ms of headroom
        // covers the
        // rest of the load on a machine that runs every test module of the solution in parallel.
        using LoaderHarness harness = new("loader-construct-time");

        PluginRecord record = (await harness.LoadAsync([], [typeof(SlowConstructorPlugin)])).Plugins.Single();

        await Assert.That(record.State).IsEqualTo(PluginState.Loaded);
        await Assert.That(record.LoadTime).IsGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(1000));
        await Assert.That(record.LoadTime).IsLessThan(TimeSpan.FromMilliseconds(2000));
    }

    #endregion
}
