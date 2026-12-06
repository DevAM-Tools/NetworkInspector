// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing.Tests;

/// <summary>
/// The build package end to end: fixture projects are built with <c>dotnet build</c> against a private package feed,
/// and their
/// inventories or errors are checked.
/// </summary>
/// <remarks>
/// Release gate: every test builds a fixture project with MSBuild; never in the default run.
/// NotInParallel("license-fixture-builds"):
/// each starts an MSBuild with worker nodes, and parallel builds exhaust CPU and memory. The feed is written once per
/// class and
/// deleted after it.
/// </remarks>
[Explicit]
[Property("Gate", "release")]
[NotInParallel("license-fixture-builds")]
internal sealed class LicenseBuildTests
{
    #region Feed

    /// <summary>The private feed of the class; written in <see cref="WriteFeed"/>.</summary>
    private static string _Feed = string.Empty;

    /// <summary>Writes the test packages of the feed.</summary>
    [Before(Class)]
    public static void WriteFeed()
    {
        _Feed = Path.Join(TestRunTemp.Root, "ni-license-feed-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));
        LocalPackageFeed.Write(_Feed, "Ni.Test.NoHolder", "1.0.0", "<license type=\"expression\">MIT</license>");
        LocalPackageFeed.Write(_Feed, "Ni.Test.NoHolder", "1.0.1", "<license type=\"expression\">MIT</license>");
        LocalPackageFeed.Write(_Feed, "Ni.Test.Escape", "1.0.0",
            "<license type=\"file\">../../outside.txt</license><copyright>Copyright (c) Ni Test</copyright>");
        LocalPackageFeed.Write(_Feed, "Ni.Test.ContractDep", "1.0.0",
            "<license type=\"expression\">MIT</license><copyright>Copyright (c) Ni Contract</copyright>");
        LocalPackageFeed.Write(_Feed, "Ni.Test.Private", "1.0.0",
            "<license type=\"expression\">Apache-2.0</license><copyright>Copyright (c) Ni Private</copyright>");
    }

    /// <summary>Deletes the output roots of the class and the feed.</summary>
    [After(Class)]
    public static void DeleteFeed()
    {
        foreach (string root in _OutputRoots)
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }

        if (Directory.Exists(_Feed))
        {
            Directory.Delete(_Feed, recursive: true);
        }
    }

    /// <summary>A new empty output root for one build.</summary>
    private static string _NewOutputRoot()
    {
        string root = Path.Join(TestRunTemp.Root, "ni-license-build-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));
        _OutputRoots.Add(root);
        return root;
    }

    /// <summary>The output roots of this class run; deleted after the class (the tests run one at a time).</summary>
    private static readonly List<string> _OutputRoots = [];

    /// <summary>Reads the inventory a fixture build wrote.</summary>
    private static LicenseInventory _ReadInventory(string outputRoot, string fixture)
    {
        string path = Path.Join(outputRoot, "obj", fixture, "Release", "net10.0", LicenseInventory.ResourceName);
        using FileStream stream = File.OpenRead(path);
        if (!LicenseInventory.TryRead(stream, 16L << 20, out LicenseInventory? inventory, out string? problem))
        {
            throw new InvalidOperationException(problem);
        }

        return inventory;
    }

    /// <summary>The properties of a build without extra values.</summary>
    private static readonly Dictionary<string, string> _NoProperties = [];

    #endregion

    [Test, Property("Card", "TEST-LICENSE-BUILD-FAILS")]
    [Category("Slow")]
    public async Task ChangingOnlyTheKindUpdatesAnIncrementalBuild(CancellationToken cancellationToken)
    {
        string root = _NewOutputRoot();
        FixtureBuildResult first = await FixtureBuild.RunAsync("LicensedLib", root, _Feed, _NoProperties, cancellationToken);
        await Assert.That(first.ExitCode).IsEqualTo(0);
        Dictionary<string, string> plugin = new() { ["NiLicenseKind"] = "Plugin" };
        FixtureBuildResult second = await FixtureBuild.RunAsync("LicensedLib", root, _Feed, plugin, cancellationToken);
        await Assert.That(second.ExitCode).IsEqualTo(0);
        await Assert.That(_ReadInventory(root, "LicensedLib").Entries.Any(static entry => entry.Kind == LicenseEntryKind.Plugin))
            .IsTrue();
    }

    [Test]
    [Category("Slow")]
    public async Task PackedLicenseMapsToItsSourceAndTracksChanges(CancellationToken cancellationToken)
    {
        string root = _NewOutputRoot();
        Directory.CreateDirectory(root);
        string source = Path.Join(root, "notice.txt");
        Dictionary<string, string> properties = new() { ["FixtureLicenseSource"] = source };
        foreach (string notice in new[] { "Original notice", "Revised notice" })
        {
            await File.WriteAllTextAsync(source, notice, cancellationToken);
            FixtureBuildResult build = await FixtureBuild.RunAsync("LicensedLib", root, null, properties, cancellationToken);
            await Assert.That(build.ExitCode).IsEqualTo(0).Because(build.Output);
            await Assert.That(_ReadInventory(root, "LicensedLib").Entries.Single().Text).IsEqualTo(notice);
        }
    }

    #region Unknown facts

    [Test, Property("Card", "TEST-LICENSE-BUILD-FAILS")]
    [Category("Slow")]
    public async Task AMissingHolderFailsTheBuildUntilAnOverrideStatesIt(CancellationToken cancellationToken)
    {
        string outputRoot = _NewOutputRoot();
        FixtureBuildResult failed = await FixtureBuild.RunAsync("MissingFacts", outputRoot, _Feed, _NoProperties,
            cancellationToken);
        string overrides = Path.Join(outputRoot, "licenses.overrides.json");
        await File.WriteAllTextAsync(overrides,
            "{\"formatVersion\":1,\"overrides\":[{\"name\":\"Ni.Test.NoHolder\",\"version\":\"1.0.0\",\"license\":null,"
            + "\"holder\":\"Copyright (c) Ni Override\",\"textFile\":null,\"link\":null}]}", cancellationToken);

        FixtureBuildResult passed = await FixtureBuild.RunAsync("MissingFacts", outputRoot, _Feed,
            new Dictionary<string, string> { ["NiLicenseOverridesFile"] = overrides }, cancellationToken);
        LicenseInventory inventory = _ReadInventory(outputRoot, "MissingFacts");

        File.Delete(overrides);
        FixtureBuildResult removed = await FixtureBuild.RunAsync("MissingFacts", outputRoot, _Feed,
            new Dictionary<string, string> { ["NiLicenseOverridesFile"] = overrides }, cancellationToken);
        await Assert.That(removed.ExitCode).IsNotEqualTo(0);
        await Assert.That(removed.Output).Contains("NILIC001");

        await Assert.That(failed.ExitCode).IsNotEqualTo(0);
        await Assert.That(failed.Output).Contains("NILIC001: Ni.Test.NoHolder 1.0.0: holder unknown. State it in licenses.overrides.json.");
        await Assert.That(passed.ExitCode).IsEqualTo(0);
        await Assert.That(inventory.Entries.Single(static entry => entry.Name == "Ni.Test.NoHolder").Holder).IsEqualTo("Copyright (c) Ni Override");
    }

    [Test, Property("Card", "TEST-LICENSE-BUILD-OVERRIDE-VERSION")]
    [Category("Slow")]
    public async Task AnOverrideForAnotherVersionDoesNotApply(CancellationToken cancellationToken)
    {
        string outputRoot = _NewOutputRoot();
        _ = Directory.CreateDirectory(outputRoot);
        string overrides = Path.Join(outputRoot, "licenses.overrides.json");
        await File.WriteAllTextAsync(overrides,
            "{\"formatVersion\":1,\"overrides\":[{\"name\":\"Ni.Test.NoHolder\",\"version\":\"1.0.0\",\"license\":null,"
            + "\"holder\":\"Copyright (c) Ni Override\",\"textFile\":null,\"link\":null}]}", cancellationToken);

        FixtureBuildResult result = await FixtureBuild.RunAsync("MissingFacts", outputRoot, _Feed,
            new Dictionary<string, string> { ["NiLicenseOverridesFile"] = overrides, ["NiTestNoHolderVersion"] = "1.0.1" }, cancellationToken);

        await Assert.That(result.ExitCode).IsNotEqualTo(0);
        await Assert.That(result.Output).Contains("NILIC001: Ni.Test.NoHolder 1.0.1: holder unknown.");
    }

    [Test]
    [Category("Slow")]
    public async Task AProjectWithoutTheToolFailsWithNilic005(CancellationToken cancellationToken)
    {
        string outputRoot = _NewOutputRoot();

        FixtureBuildResult result = await FixtureBuild.RunAsync("LicensedLib", outputRoot, null,
            new Dictionary<string, string> { ["NiLicensingToolPath"] = Path.Join(outputRoot, "missing.dll") }, cancellationToken);

        await Assert.That(result.ExitCode).IsNotEqualTo(0);
        await Assert.That(result.Output).Contains("NILIC005");
    }

    #endregion

    #region Escape

    [Test, Property("Card", "TEST-LICENSE-BUILD-FILE-ESCAPE")]
    [Category("Slow")]
    public async Task ALicenseFileOutsideThePackageFailsAndReadsNothing(CancellationToken cancellationToken)
    {
        string outputRoot = _NewOutputRoot();
        _ = Directory.CreateDirectory(Path.Join(outputRoot, "packages"));
        await File.WriteAllTextAsync(Path.Join(outputRoot, "packages", "outside.txt"), "SECRET-OUTSIDE", cancellationToken);

        FixtureBuildResult result = await FixtureBuild.RunAsync("Escape", outputRoot, _Feed, _NoProperties,
            cancellationToken);

        await Assert.That(result.ExitCode).IsNotEqualTo(0);
        await Assert.That(result.Output).Contains("NILIC002");
        await Assert.That(result.Output).Contains("Ni.Test.Escape 1.0.0");
        await Assert.That(result.Output).Contains("../../outside.txt");
        await Assert.That(_AnyFileContains(Path.Join(outputRoot, "obj"), "SECRET-OUTSIDE")).IsFalse();
    }

    /// <summary>Whether a file under a folder holds a text; each file is scanned line by line with a bounded
    /// reader.</summary>
    private static bool _AnyFileContains(string folder, string text)
    {
        if (!Directory.Exists(folder))
        {
            return false;
        }

        foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            using StreamReader reader = new(file);
            char[] block = new char[65536];
            string carry = string.Empty;
            int read;
            while ((read = reader.Read(block, 0, block.Length)) > 0)
            {
                string window = carry + new string(block, 0, read);
                if (window.Contains(text, StringComparison.Ordinal))
                {
                    return true;
                }

                carry = window[Math.Max(0, window.Length - text.Length)..];
            }
        }

        return false;
    }

    #endregion

    #region Plugins

    [Test, Property("Card", "TEST-LICENSE-PLUGIN-SHARED-EXCLUDED")]
    [Category("Slow")]
    public async Task APluginInventoryLeavesOutItsHostProvidedReferences(CancellationToken cancellationToken)
    {
        string outputRoot = _NewOutputRoot();

        FixtureBuildResult result = await FixtureBuild.RunAsync("PluginWithShared", outputRoot, _Feed, _NoProperties,
            cancellationToken);
        string dll = Path.Join(outputRoot, "bin", "PluginWithShared", "Release", "net10.0", "PluginWithShared.dll");
        LicenseInventory? inventory = null;
        string? problem = result.Output;
        if (result.ExitCode == 0)
        {
            System.Runtime.Loader.AssemblyLoadContext context = new("license-plugin-test", isCollectible: true);
            try
            {
                // Loaded from a stream: the file stays unlocked, so the class cleanup can delete it.
                using FileStream image = File.OpenRead(dll);
                Assembly plugin = context.LoadFromStream(image);
                _ = LicenseInventory.TryReadEmbedded(plugin, 16L << 20, out inventory, out problem);
            }
            finally
            {
                context.Unload();
            }
        }

        await Assert.That(result.ExitCode).IsEqualTo(0).Because(problem ?? string.Empty);
        string privateRuntime = Path.Join(Path.GetDirectoryName(dll), "NetworkInspector.Licensing.dll");
        await Assert.That(File.Exists(privateRuntime)).IsTrue();
        string[] entries = [.. inventory!.Entries.Select(static entry => entry.Kind + " " + entry.Name + " " + entry
            .License)];
        await Assert.That(entries).IsEquivalentTo(["Plugin PluginWithShared MIT", "PluginDependency Ni.Test.Private Apache-2.0"]);
    }

    #endregion

    #region Application inventory

    [Test]
    [Category("Slow")]
    public async Task LicensedAppListsEveryShippedPackageTheRuntimeAndTheAsset(CancellationToken cancellationToken)
    {
        string outputRoot = _NewOutputRoot();

        FixtureBuildResult result = await FixtureBuild.RunAsync("LicensedApp", outputRoot, null, _NoProperties, cancellationToken);
        await Assert.That(result.ExitCode).IsEqualTo(0).Because(result.Output);
        LicenseInventory inventory = _ReadInventory(outputRoot, "LicensedApp");
        string[] names = [.. inventory.Entries.Select(static entry => entry.Kind + " " + entry.Name)];

        await Assert.That(names).IsEquivalentTo([
            "Application LicensedApp", "Asset Fixture Font", "Component CommunityToolkit.HighPerformance",
            "Component K4os.Compression.LZ4", "Component LicensedLib", "Component Microsoft.IO.RecyclableMemoryStream",
            "Component NetworkInspector.Licensing", "Component Parquet.Net", "Component Snappier", "Component ZstdSharp.Port",
            "Runtime Microsoft.NETCore.App",
        ]);
        LicenseEntry k4os = inventory.Entries.Single(static entry => entry.Name == "K4os.Compression.LZ4");
        await Assert.That(k4os.Holder).IsEqualTo("Copyright (c) 2017 Milosz Krajewski");
        LicenseEntry snappier = inventory.Entries.Single(static entry => entry.Name == "Snappier");
        await Assert.That(snappier.License).IsEqualTo("BSD-3-Clause");
        await Assert.That(snappier.Text).Contains("Redistribution and use in source and binary forms");
        await Assert.That(inventory.Entries.Single(static entry => entry.Name == "Snappier").RequiredBy).IsEqualTo("Parquet.Net");
    }

    [Test]
    [Category("Slow")]
    public async Task TheRuntimeEntryNamesTheFrameworkBandOnly(CancellationToken cancellationToken)
    {
        // Sync: build/NetworkInspector.Licensing.Build.targets (_NiFrameworkBand).
        string outputRoot = _NewOutputRoot();

        FixtureBuildResult result = await FixtureBuild.RunAsync("LicensedApp", outputRoot, null, _NoProperties, cancellationToken);
        await Assert.That(result.ExitCode).IsEqualTo(0).Because(result.Output);
        LicenseEntry runtime = _ReadInventory(outputRoot, "LicensedApp").Entries.Single(static entry => entry.Kind
            == LicenseEntryKind.Runtime);

        await Assert.That(runtime.Name).IsEqualTo("Microsoft.NETCore.App");
        await Assert.That(runtime.Version).IsEqualTo("10.0");
        await Assert.That(runtime.Holder).IsEqualTo(".NET Foundation and Contributors");
        await Assert.That(runtime.Link).IsEqualTo("https://github.com/dotnet/runtime");
    }

    [Test]
    [Category("Slow")]
    public async Task ASecondBuildWithoutChangesKeepsTheInventoryFile(CancellationToken cancellationToken)
    {
        string outputRoot = _NewOutputRoot();
        FixtureBuildResult first = await FixtureBuild.RunAsync("LicensedLib", outputRoot, null, _NoProperties, cancellationToken);
        string inventory = Path.Join(outputRoot, "obj", "LicensedLib", "Release", "net10.0", LicenseInventory.ResourceName);
        DateTime written = File.GetLastWriteTimeUtc(inventory);

        FixtureBuildResult second = await FixtureBuild.RunAsync("LicensedLib", outputRoot, null, _NoProperties, cancellationToken);
        string dll = Path.Join(outputRoot, "bin", "LicensedLib", "Release", "net10.0", "LicensedLib.dll");
        bool embedded;
        System.Runtime.Loader.AssemblyLoadContext context = new("license-embed-test", isCollectible: true);
        try
        {
            using FileStream image = File.OpenRead(dll);
            embedded = context.LoadFromStream(image).GetManifestResourceNames().Contains(LicenseInventory.ResourceName);
        }
        finally
        {
            context.Unload();
        }

        await Assert.That(first.ExitCode).IsEqualTo(0).Because(first.Output);
        await Assert.That(second.ExitCode).IsEqualTo(0).Because(second.Output);
        await Assert.That(File.GetLastWriteTimeUtc(inventory)).IsEqualTo(written);
        await Assert.That(embedded).IsTrue();
    }

    #endregion
}
