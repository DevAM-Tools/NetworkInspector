// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>
/// One misbehaving plugin never takes the application down: every failure kind of the test plugin assembly becomes a
/// Failed
/// record with a reason, the healthy plugin next to it loads, and nothing of a failed plugin is published.
/// </summary>
internal sealed class PluginIsolationTests
{
    #region Constants

    private const string _Namespace = "NetworkInspector.Plugins.Tests.TestPlugins.";

    #endregion

    #region Helpers

    // Loads the whole test plugin assembly from a private copy.
    private static async Task<PluginLoadReport> _LoadAllAsync(LoaderHarness harness)
    {
        string folder = harness.Folder.FilePath("plugins");
        TestPluginFiles.CopyInto(TestPluginFiles.TestPlugins, folder);
        return await harness.LoadAsync([folder]);
    }

    #endregion

    #region Failure kinds

    [Test]
    public async Task AThrowingStaticConstructorFailsOnlyThatPlugin()
    {
        using LoaderHarness harness = new("isolation-cctor");

        PluginLoadReport report = await _LoadAllAsync(harness);

        PluginRecord failed = report.Plugins.Single(static record => record.Identity.Name == "Test.StaticCtorThrows");
        await Assert.That(failed.State).IsEqualTo(PluginState.Failed);
        await Assert.That(Expect.NotNull(failed.Reason)).Contains("static constructor threw");
        await Assert.That(Expect.NotNull(failed.Reason)).Contains("static boom");
        await Assert.That(report.Plugins.Single(static record => record.Identity.EntryType == _Namespace + "HealthyTestPlugin").State)
            .IsEqualTo(PluginState.Loaded);
    }

    [Test]
    public async Task AThrowingConfigureFailsThePluginAndPublishesNothing()
    {
        using LoaderHarness harness = new("isolation-configure");

        PluginLoadReport report = await _LoadAllAsync(harness);

        PluginRecord failed = report.Plugins.Single(static record => record.Identity.Name == "Test.ConfigureThrows");
        await Assert.That(failed.State).IsEqualTo(PluginState.Failed);
        await Assert.That(failed.Reason).IsEqualTo("Configure (networkinspector) failed: InvalidOperationException: configure boom");
        await Assert.That(failed.Contributions).IsEmpty();
        await Assert.That(harness.Registry.TryGetSource("TestConfigureThrows", out _, out string? problem)).IsFalse();
        await Assert.That(Expect.NotNull(problem)).StartsWith("Unknown source kind 'TestConfigureThrows'.");
    }

    [Test]
    public async Task AFailingStackContributionOrSettingsRegistrationFailsAtCommit()
    {
        using LoaderHarness harness = new("isolation-stack");

        PluginLoadReport report = await _LoadAllAsync(harness);

        PluginRecord stack = report.Plugins.Single(static record => record.Identity.Name == "Test.StackThrows");
        PluginRecord settings = report.Plugins.Single(static record => record.Identity.Name == "Test.SettingsThrows");
        await Assert.That(stack.State).IsEqualTo(PluginState.Failed);
        await Assert.That(Expect.NotNull(stack.Reason)).StartsWith("Registration failed:");
        await Assert.That(Expect.NotNull(stack.Reason)).Contains("stack boom");
        await Assert.That(settings.State).IsEqualTo(PluginState.Failed);
        await Assert.That(Expect.NotNull(settings.Reason)).StartsWith("Registration failed:");
        await Assert.That(Expect.NotNull(settings.Reason)).Contains("settings boom");

        // A real stack never runs the failed contributions; the healthy plugin's contribution ran.
        using SettingsManager manager = new();
        StackBuilder builder = new(manager, new FrameInterfaceRegistry());
        IReadOnlyList<PluginContributionFailure> failures = harness.Registry.ApplyStackContributions(builder);
        await Assert.That(failures).IsEmpty();
        await Assert.That(builder.GetProtocolId("test.healthy")).IsNotNull();
    }

    [Test]
    public async Task MisdeclaredEntryTypesGetClearReasons()
    {
        using LoaderHarness harness = new("isolation-entry");

        PluginLoadReport report = await _LoadAllAsync(harness);

        PluginRecord internalType = report.Plugins.Single(static record => record.Identity.EntryType == _Namespace
            + "InternalPlugin");
        PluginRecord generic = report.Plugins.Single(static record => record.Identity.EntryType.StartsWith(_Namespace
            + "GenericPlugin", StringComparison.Ordinal));
        PluginRecord noConstructor = report.Plugins.Single(static record => record.Identity.Name == "Test.NoDefaultCtor");
        await Assert.That(internalType.Reason).IsEqualTo(Invariant($"Entry type '{_Namespace}InternalPlugin' must be public."));
        await Assert.That(Expect.NotNull(generic.Reason)).EndsWith("must not be generic.");
        await Assert.That(noConstructor.Reason).IsEqualTo(Invariant($"Entry type '{_Namespace}NoDefaultCtorPlugin' needs a public parameterless constructor."));
        await Assert.That(new[] { internalType, generic, noConstructor }.All(static record => record.State
            == PluginState.Failed)).IsTrue();

        // An abstract base class is a base, not an entry type: no record at all.
        await Assert.That(report.Plugins.Any(static record => record.Identity.EntryType.Contains("AbstractPluginBase", StringComparison
            .Ordinal))).IsFalse();
    }

    [Test]
    public async Task ASecondPluginWithTheSameNameAndVersionIsSkippedAndTheFirstStaysLoaded()
    {
        // Both plugins live in the test plugin assembly, so both have its version; HealthyTestPlugin sorts first by
        // entry type.
        using LoaderHarness harness = new("isolation-duplicate");

        PluginLoadReport report = await _LoadAllAsync(harness);

        PluginRecord duplicate = report.Plugins.Single(static record => record.Identity.EntryType == _Namespace + "LateDuplicateNamePlugin");
        PluginRecord healthy = report.Plugins.Single(static record => record.Identity.EntryType == _Namespace + "HealthyTestPlugin");
        await Assert.That(duplicate.State).IsEqualTo(PluginState.Skipped);
        await Assert.That(duplicate.Reason).IsEqualTo("the same version was found first at " + healthy.Identity.Path);
        await Assert.That(healthy.State).IsEqualTo(PluginState.Loaded);
    }

    [Test]
    public async Task ABuiltInWinsTheNameAgainstAnExternalPlugin()
    {
        using LoaderHarness harness = new("isolation-builtin-name");
        List<string> calls = [];
        LifePlugin builtIn = new("Test.Healthy", calls);
        string folder = harness.Folder.FilePath("plugins");
        TestPluginFiles.CopyInto(TestPluginFiles.TestPlugins, folder);

        PluginLoadReport report = await harness.LoadAsync([folder], [builtIn]);

        PluginRecord[] named = [.. report.Plugins.Where(static record => record.Identity.Name == "Test.Healthy")];
        PluginRecord loaded = named.Single(static record => record.State == PluginState.Loaded);
        await Assert.That(loaded.Identity.BuiltIn).IsTrue();
        await Assert.That(named.Where(static record => !record.Identity.BuiltIn).Select(static record => record.Reason
            ?? string.Empty))
            .IsEquivalentTo(["a built-in plugin has this name", "a built-in plugin has this name"]);
    }

    [Test]
    public async Task NamesCompareIgnoringCase()
    {
        // Built-ins compete only with each other, by the same rule as files: equal versions keep the first in load
        // order.
        using LoaderHarness harness = new("isolation-case");

        PluginLoadReport report = await harness.LoadAsync([], [typeof(CaseBuiltInUpper), typeof(CaseBuiltInLower)]);

        await Assert.That(report.Plugins[0].State).IsEqualTo(PluginState.Loaded);
        await Assert.That(report.Plugins[1].State).IsEqualTo(PluginState.Skipped);
        await Assert.That(report.Plugins[1].Reason).IsEqualTo("the same version was found first at " + typeof(CaseBuiltInUpper).Assembly.Location);
    }

    [Test, Property("Card", "TEST-PLUGIN-ISOLATION")]
    [Category("Slow")]
    public async Task EveryFailingPluginIsAOneLineFailedRowAndPublishesNothingWhileTheHealthyOneLoads()
    {
        // Slow by design: compiles two plugins. Their files sort after the test plugin assembly, so HealthyTestPlugin
        // owns
        // the source kind TestHealthy before the conflicting plugin commits.
        using LoaderHarness harness = new("isolation-card");
        using LifecycleContexts contexts = new();
        string folder = harness.Folder.FilePath("plugins");
        TestPluginFiles.CopyInto(TestPluginFiles.TestPlugins, folder);
        const string Common = """
            using System.Diagnostics.CodeAnalysis;
            using NetworkInspector.Core.Interfaces;
            using NetworkInspector.Plugins;
            namespace Iso
            {
                public static class None
                {
                    public static bool Create(SourceRequest request, [NotNullWhen(true)] out IFrameSource? source, [NotNullWhen(false)] out PluginError? error)
                    {
                        source = null;
                        error = new PluginError(PluginErrorCode.Failed, "none");
                        return false;
                    }
                }

            """;
        _ = TestAssemblyCompiler.Compile(Path.Combine(folder, "zz-Conflict.dll"), "IsoConflict", Common + """
                [NetworkInspector.Plugins.Abstractions.PluginEntry("Test.Conflict", "Conflict", "")]
                public sealed class Conflict : IPlugin
                {
                    public void Configure(IPluginBuilder builder) =>
                        builder.AddSource(new SourceRegistration("TestHealthy", "Taken", "Taken already.", [], false, static _ => { }, None.Create));
                }
            }
            """, informationalVersion: "1.0.0");
        _ = TestAssemblyCompiler.Compile(Path.Combine(folder, "zz-EarlyCommit.dll"), "IsoEarlyCommit", Common + """
                [NetworkInspector.Plugins.Abstractions.PluginEntry("Test.EarlyCommitter", "Early committer", "")]
                public sealed class EarlyCommit : IPlugin
                {
                    public void Configure(IPluginBuilder builder)
                    {
                        builder.AddSource(new SourceRegistration("TestEarlyCommit", "Early", "Committed by the plugin.", [], false, static _ => { },
                            None.Create));
                        builder.Commit();
                    }
                }
            }
            """, informationalVersion: "1.0.0");

        PluginLoadReport loaded = await harness.LoadAsync([folder]);
        PluginLoadReport started = await PluginLifecycle.StartAsync(loaded, harness.Registry.Disable, contexts.For,
            TimeSpan.FromSeconds(5),
            LoaderHarness.Texts, CancellationToken.None);

        string[] failing = ["Test.StaticCtorThrows", "Test.ConfigureThrows", "Test.StartThrows", "Test.Conflict", "Test.EarlyCommitter"];
        foreach (string name in failing)
        {
            PluginRecord record = started.Plugins.Single(record => record.Identity.Name == name);
            await Assert.That(record.State).IsEqualTo(PluginState.Failed);
            await Assert.That(Expect.NotNull(record.Reason)).DoesNotContain("\n");
            await Assert.That(record.Reason!).DoesNotContain("   at ");
        }

        await Assert.That(started.Plugins.Single(static record => record.Identity.Name == "Test.EarlyCommitter").Reason!)
            .Contains("Commit is the application's call");
        foreach (string kind in new[] { "TestConfigureThrows", "TestStartThrows", "TestEarlyCommit" })
        {
            await Assert.That(harness.Registry.TryGetSource(kind, out _, out _)).IsFalse();
        }

        PluginRecord healthy = started.Plugins.Single(static record => record.Identity.EntryType == _Namespace + "HealthyTestPlugin");
        await Assert.That(healthy.State).IsEqualTo(PluginState.Loaded);
        await Assert.That(harness.Registry.TryGetSource("TestHealthy", out SourceRegistration? source, out _)).IsTrue();
        await Assert.That(healthy.Contributions.Any(entry => entry.Name == Expect.NotNull(source).Kind)).IsTrue();
    }

    [Test]
    public async Task APluginThatCommitsInsideConfigureFailsAndPublishesNothing()
    {
        using LoaderHarness harness = new("isolation-early-commit");
        ScriptedPlugin early = new("Test.EarlyCommit", static builder =>
        {
            builder.AddSource(ScriptedPlugin.Source("TestEarlyCommit"));
            builder.Commit();
        });
        ScriptedPlugin healthy = new("Test.AfterEarly", static builder => builder.AddSource(ScriptedPlugin.Source("TestAfterEarly")));

        PluginLoadReport report = await harness.LoadAsync([], [early, healthy]);

        PluginRecord failed = report.Plugins.Single(static record => record.Identity.Name == "Test.EarlyCommit");
        await Assert.That(failed.State).IsEqualTo(PluginState.Failed);
        await Assert.That(Expect.NotNull(failed.Reason)).Contains("Commit is the application's call");
        await Assert.That(harness.Registry.TryGetSource("TestEarlyCommit", out _, out _)).IsFalse();
        await Assert.That(report.Plugins.Single(static record => record.Identity.Name == "Test.AfterEarly").State).IsEqualTo(
            PluginState.Loaded);
        await Assert.That(harness.Registry.TryGetSource("TestAfterEarly", out _, out _)).IsTrue();
    }

    [Test]
    public async Task APluginThatDiscardsInsideConfigureFails()
    {
        using LoaderHarness harness = new("isolation-early-discard");
        ScriptedPlugin early = new("Test.EarlyDiscard", static builder => builder.Discard());

        PluginLoadReport report = await harness.LoadAsync([], [early]);

        PluginRecord failed = report.Plugins.Single();
        await Assert.That(failed.State).IsEqualTo(PluginState.Failed);
        await Assert.That(Expect.NotNull(failed.Reason)).Contains("Discard is the application's call");
    }

    [Test]
    public async Task ASecondCommitOfTheSameBuilderIsRefused()
    {
        using LoaderHarness harness = new("isolation-commit-twice");
        IPluginBuilder? kept = null;
        ScriptedPlugin plugin = new("Test.Kept", builder => kept = builder);

        PluginLoadReport report = await harness.LoadAsync([], [plugin]);

        await Assert.That(report.Plugins.Single().State).IsEqualTo(PluginState.Loaded);
        await Assert.That(() => Expect.NotNull(kept).Commit()).Throws<InvalidOperationException>()
            .WithMessage("The builder was already committed or discarded.");
    }

    #endregion
}
