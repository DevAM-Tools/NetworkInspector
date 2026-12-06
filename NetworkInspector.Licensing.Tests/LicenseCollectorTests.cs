// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing.Tests;

/// <summary>The collector in process on synthetic worlds: closure, facts, overrides, assets, runtime entries, and
/// output.</summary>
internal sealed class LicenseCollectorTests
{
    #region Helpers

    /// <summary>Nuspec metadata with an MIT expression and a copyright.</summary>
    private static string _Mit(string holder = "Copyright (c) Someone") =>
        "<license type=\"expression\">MIT</license><copyright>" + holder + "</copyright>";

    /// <summary>The names of an inventory, kind first, in its order.</summary>
    private static string[] _Names(CollectorRun run) => [.. run.Inventory!.Entries.Select(static entry => entry.Kind
        + " " + entry.Name)];

    #endregion

    #region Closure

    [Test]
    public async Task TheClosureListsTransitivePackagesWithTheirDirectReference()
    {
        using CollectorWorld world = new();
        world.Package("Top", "1.0.0", _Mit(), ["Middle"]).Package("Middle", "2.0.0", _Mit(), ["Bottom"]).Package("Bottom", "3.0.0", _Mit())
            .Direct("Top");

        CollectorRun run = world.Run();

        await Assert.That(run.ExitCode).IsEqualTo(0).Because(run.Errors);
        await Assert.That(run.Inventory!.Entries.Single(static entry => entry.Name == "Top").RequiredBy).IsNull();
        await Assert.That(run.Inventory.Entries.Single(static entry => entry.Name == "Middle").RequiredBy).IsEqualTo("Top");
        await Assert.That(run.Inventory.Entries.Single(static entry => entry.Name == "Bottom").RequiredBy).IsEqualTo("Top");
    }

    [Test]
    public async Task PrivateRuntimePackagesAreIncludedWithTheirDependencies()
    {
        using CollectorWorld world = new();
        world.Package("Analyzer", "1.0.0", _Mit(), ["AnalyzerDep"]).Package("AnalyzerDep", "1.0.0", _Mit()).Package("Shipped", "1.0.0", _Mit())
            .Direct("Analyzer", "All").Direct("Shipped");

        CollectorRun run = world.Run(LicenseEntryKind.Component);

        await Assert.That(_Names(run)).IsEquivalentTo(["Component Example.App", "Component Analyzer", "Component AnalyzerDep", "Component Shipped"]);
    }

    [Test]
    public async Task APackageThatShipsNothingIsNotListedButItsDependenciesAre()
    {
        using CollectorWorld world = new();
        world.Package("Meta", "1.0.0", _Mit(), ["Real"], files: []).Package("Real", "1.0.0", _Mit()).Direct("Meta");

        CollectorRun run = world.Run(LicenseEntryKind.Component);

        await Assert.That(_Names(run)).IsEquivalentTo(["Component Example.App", "Component Real"]);
    }

    [Test]
    public async Task ABuildOnlyPackageIsSkipped()
    {
        // Like Avalonia.BuildServices: its target entry holds only build/ files, which the synthetic world does not
        // list as shipped.
        using CollectorWorld world = new();
        world.Package("Avalonia.BuildServices", "0.0.31", _Mit(), files: []).Package("App.Lib", "1.0.0", _Mit())
            .Direct("Avalonia.BuildServices", "All").Direct("App.Lib");

        CollectorRun run = world.Run(LicenseEntryKind.Component);

        await Assert.That(_Names(run)).IsEquivalentTo(["Component App.Lib", "Component Example.App"]);
    }

    [Test]
    public async Task APlaceholderFileDoesNotCountAsShipped()
    {
        using CollectorWorld world = new();
        world.Package("Placeholder", "1.0.0", _Mit(), files: ["lib/net10.0/_._"]).Direct("Placeholder");

        CollectorRun run = world.Run(LicenseEntryKind.Component);

        await Assert.That(_Names(run)).IsEquivalentTo(["Component Example.App"]);
    }

    [Test]
    public async Task ASharedProjectAndItsClosureAreLeftOut()
    {
        using CollectorWorld world = new();
        world.Project("Contract", ["ContractDep"]).Package("ContractDep", "1.0.0", _Mit()).Package("Private", "1.0.0", _Mit())
            .DirectProject("Contract", "shared").Direct("Private");

        CollectorRun run = world.Run(LicenseEntryKind.Plugin);

        await Assert.That(_Names(run)).IsEquivalentTo(["Plugin Example.App", "PluginDependency Private"]);
    }

    [Test]
    public async Task AnIgnoredProjectIsLeftOut()
    {
        using CollectorWorld world = new();
        world.Project("BuildHelper").Project("Library").DirectProject("BuildHelper", "ignore").DirectProject("Library");

        CollectorRun run = world.Run(LicenseEntryKind.Component);

        await Assert.That(_Names(run)).IsEquivalentTo(["Component Example.App", "Component Library"]);
    }

    [Test]
    public async Task AnIgnoredToolProjectIsLeftOutEvenWhenReachedThroughAnotherProject()
    {
        using CollectorWorld world = new();
        world.Project("Library", ["NetworkInspector.Licensing.Build"]).Project("NetworkInspector.Licensing.Build").DirectProject("Library");

        CollectorRun run = world.Run(LicenseEntryKind.Component);

        await Assert.That(_Names(run)).IsEquivalentTo(["Component Example.App", "Component Library"]);
    }

    [Test]
    public async Task AnUnknownTargetFrameworkReportsNilic003()
    {
        using CollectorWorld world = new();
        world.TargetKey = "net9.0";

        CollectorRun run = world.Run();

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Errors).Contains("error NILIC003:");
        await Assert.That(run.Errors).Contains("no target net10.0");
    }

    #endregion

    #region Facts

    [Test]
    public async Task AProjectWithoutFactsReportsLicenseAndHolderUnknown()
    {
        using CollectorWorld world = new();
        world.Project("NoFacts", factsLine: null).DirectProject("NoFacts");

        CollectorRun run = world.Run();

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Errors).Contains("NILIC001: NoFacts 1.0.0: license unknown. State it in licenses.overrides.json.");
        await Assert.That(run.Errors).Contains("NILIC001: NoFacts 1.0.0: holder unknown. State it in licenses.overrides.json.");
        await Assert.That(run.Errors).DoesNotContain("text unknown");
    }

    [Test]
    public async Task TheSelfEntryNamesTheProjectPropertyToSet()
    {
        using CollectorWorld world = new();
        world.SelfLine = "self\t" + world.ProjectPath("App") + "\tExample.App\t1.0.0\tMIT\t\t\t";
        CollectorRun withoutHolder = world.Run();
        world.SelfLine = "self\t" + world.ProjectPath("App") + "\tExample.App\t1.0.0\tMIT\t\tExample Authors\t";

        CollectorRun withAuthors = world.Run();

        await Assert.That(withoutHolder.ExitCode).IsEqualTo(1);
        await Assert.That(withoutHolder.Errors).Contains(
            "NILIC001: Example.App 1.0.0: holder unknown. Set Copyright in the project or state it in licenses.overrides.json.");
        await Assert.That(withAuthors.ExitCode).IsEqualTo(0).Because(withAuthors.Errors);
        await Assert.That(withAuthors.Inventory!.Entries.Single(static entry => entry.Name == "Example.App").Holder).IsEqualTo("Example Authors");
    }

    [Test]
    public async Task TheSelfLicenseFileIsReadWithoutTheFolderCheck()
    {
        using CollectorWorld world = new();
        string license = Path.Join(world.Root, "elsewhere", "LICENSE.txt");
        _ = Directory.CreateDirectory(Path.GetDirectoryName(license)!);
        File.WriteAllText(license, "Own license text.");
        world.SelfLine = "self\t" + world.ProjectPath("App") + "\tExample.App\t1.0.0\t\t" + license + "\tCopyright (c) Example\t";

        CollectorRun run = world.Run();

        LicenseEntry self = run.Inventory!.Entries.Single(static entry => entry.Name == "Example.App");
        await Assert.That(self.License).IsEqualTo("custom");
        await Assert.That(self.Text).IsEqualTo("Own license text.");
    }

    [Test]
    public async Task ALicenseUrlOnlyPackageReportsLicenseUnknownAndKeepsTheUrlAsLink()
    {
        using CollectorWorld world = new();
        world.Package("Old", "1.0.0", "<licenseUrl>https://example.org/license</licenseUrl><authors>Old Author</authors>").Direct("Old");
        CollectorRun failed = world.Run();
        world.OverridesJson = "{\"formatVersion\":1,\"overrides\":[{\"name\":\"Old\",\"version\":\"1.0.0\",\"license\":\"MIT\","
            + "\"holder\":null,\"textFile\":null,\"link\":null}]}";

        CollectorRun passed = world.Run();

        await Assert.That(failed.Errors).Contains("NILIC001: Old 1.0.0: license unknown.");
        await Assert.That(passed.ExitCode).IsEqualTo(0).Because(passed.Errors);
        LicenseEntry old = passed.Inventory!.Entries.Single(static entry => entry.Name == "Old");
        await Assert.That(old.Link).IsEqualTo("https://example.org/license");
        await Assert.That(old.Holder).IsEqualTo("Old Author");
        await Assert.That(old.Text).Contains("Copyright (c) Old Author");
    }

    [Test]
    public async Task AFileLicenseReadsTheTextInsideThePackageAndIsCustom()
    {
        using CollectorWorld world = new();
        world.Package("FileLicensed", "1.0.0", "<license type=\"file\">docs/LICENSE.txt</license><copyright>Copyright (c) File</copyright>")
            .Direct("FileLicensed");
        string file = Path.Join(world.PackageFolder("FileLicensed", "1.0.0"), "docs", "LICENSE.txt");
        _ = Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "Package license text.");

        CollectorRun run = world.Run();

        LicenseEntry entry = run.Inventory!.Entries.Single(static entry => entry.Name == "FileLicensed");
        await Assert.That(entry.License).IsEqualTo("custom");
        await Assert.That(entry.Text).IsEqualTo("Package license text.");
    }

    [Test]
    public async Task AnEscapingLicenseFileIsRefusedBeforeItIsOpened()
    {
        using CollectorWorld world = new();
        world.Package("Escape", "1.0.0", "<license type=\"file\">../../outside.txt</license><copyright>Copyright (c) Escape</copyright>")
            .Direct("Escape");
        File.WriteAllText(Path.Join(world.Packages, "outside.txt"), "SECRET");

        CollectorRun run = world.Run();

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Errors).Contains("NILIC002: Escape 1.0.0: license file '../../outside.txt' leaves the package folder.");
        await Assert.That(File.Exists(world.Output)).IsFalse();
    }

    [Test]
    public async Task AnAbsoluteLicenseFilePathIsRefusedLikeAnEscape()
    {
        using CollectorWorld world = new();
        string outside = Path.Join(world.Root, "secret.txt");
        File.WriteAllText(outside, "SECRET");
        world.Package("Absolute", "1.0.0", "<license type=\"file\">" + outside + "</license><copyright>Copyright (c) Absolute</copyright>")
            .Direct("Absolute");

        CollectorRun run = world.Run();

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Errors).Contains("NILIC002: Absolute 1.0.0: license file '" + outside + "' leaves the package folder.");
    }

    [Test]
    public async Task ACompoundExpressionHasNoStandardTextAndReportsTextUnknown()
    {
        using CollectorWorld world = new();
        world.Package("Dual", "1.0.0", "<license type=\"expression\">MIT OR Apache-2.0</license><copyright>Copyright (c) Dual</copyright>")
            .Direct("Dual");

        CollectorRun run = world.Run();

        await Assert.That(run.Errors).Contains("NILIC001: Dual 1.0.0: text unknown. State it in licenses.overrides.json.");
    }

    [Test]
    public async Task AMissingHolderReportsOnlyTheHolder()
    {
        using CollectorWorld world = new();
        world.Package("NoHolder", "1.0.0", "<license type=\"expression\">MIT</license>").Direct("NoHolder");

        CollectorRun run = world.Run();

        string[] lines = run.Errors.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        await Assert.That(lines.Length).IsEqualTo(1);
        await Assert.That(lines[0]).Contains("NILIC001: NoHolder 1.0.0: holder unknown.");
    }

    #endregion

    #region Overrides

    [Test]
    public async Task AnOverrideReplacesOnlyTheFactsItStates()
    {
        using CollectorWorld world = new();
        world.Package("Pkg", "1.0.0", _Mit("Copyright (c) Original") + "<projectUrl>https://example.org/pkg</projectUrl>").Direct("Pkg");
        world.OverridesJson = "{\"formatVersion\":1,\"overrides\":[{\"name\":\"pkg\",\"version\":\"1.0.0\",\"license\":null,"
            + "\"holder\":\"Copyright (c) Override\",\"textFile\":null,\"link\":null}]}";

        CollectorRun run = world.Run();

        LicenseEntry entry = run.Inventory!.Entries.Single(static entry => entry.Name == "Pkg");
        await Assert.That(entry.Holder).IsEqualTo("Copyright (c) Override");
        await Assert.That(entry.License).IsEqualTo("MIT");
        await Assert.That(entry.Link).IsEqualTo("https://example.org/pkg");
    }

    [Test]
    public async Task AnOverrideTextFileIsReadRelativeToTheOverrideFile()
    {
        using CollectorWorld world = new();
        world.Package("Pkg", "1.0.0", "<license type=\"expression\">LicenseRef-Own</license><copyright>Copyright (c) Own</copyright>").Direct("Pkg");
        _ = Directory.CreateDirectory(Path.Join(world.Root, "app", "licenses"));
        File.WriteAllText(Path.Join(world.Root, "app", "licenses", "Pkg.txt"), "Stated text.");
        world.OverridesJson = "{\"formatVersion\":1,\"overrides\":[{\"name\":\"Pkg\",\"version\":\"1.0.0\",\"license\":null,"
            + "\"holder\":null,\"textFile\":\"licenses/Pkg.txt\",\"link\":null}]}";

        CollectorRun run = world.Run();

        await Assert.That(run.Inventory!.Entries.Single(static entry => entry.Name == "Pkg").Text).IsEqualTo("Stated text.");
    }

    /// <summary>
    /// An override text outside the <c>licenses/</c> folder next to the override file fails the run, also one that
    /// leaves the
    /// folder with <c>..</c>: the build tracks only that folder, so a change elsewhere would leave a stale inventory.
    /// </summary>
    [Test]
    [Arguments("texts/Pkg.txt")]
    [Arguments("licenses/../Pkg.txt")]
    public async Task AnOverrideTextOutsideTheLicensesFolderIsRefused(string textFile)
    {
        using CollectorWorld world = new();
        world.Package("Pkg", "1.0.0", "<license type=\"expression\">LicenseRef-Own</license><copyright>Copyright (c) Own</copyright>").Direct("Pkg");
        _ = Directory.CreateDirectory(Path.Join(world.Root, "app", "texts"));
        File.WriteAllText(Path.Join(world.Root, "app", "texts", "Pkg.txt"), "Stated text.");
        File.WriteAllText(Path.Join(world.Root, "app", "Pkg.txt"), "Stated text.");
        world.OverridesJson = "{\"formatVersion\":1,\"overrides\":[{\"name\":\"Pkg\",\"version\":\"1.0.0\",\"license\":null,\"holder\":null,\"textFile\":\""
            + textFile + "\",\"link\":null}]}";

        CollectorRun run = world.Run();

        await Assert.That(run.Errors).Contains("error NILIC003: licenses.overrides.json: the text file of Pkg 1.0.0 must lie in licenses/ next to it.");
    }

    [Test]
    public async Task TwoOverridesForOneVersionAreRefused()
    {
        using CollectorWorld world = new();
        world.OverridesJson = "{\"formatVersion\":1,\"overrides\":["
            + "{\"name\":\"Pkg\",\"version\":\"1.0.0\",\"license\":\"MIT\",\"holder\":null,\"textFile\":null,\"link\":null},"
            + "{\"name\":\"PKG\",\"version\":\"1.0.0\",\"license\":\"MIT\",\"holder\":null,\"textFile\":null,\"link\":null}]}";

        CollectorRun run = world.Run();

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Errors).Contains("NILIC003:");
        await Assert.That(run.Errors).Contains("two overrides for PKG 1.0.0.");
    }

    #endregion

    #region Assets, kinds, and runtime

    [Test]
    public async Task AnAssetWithoutHolderReportsNilic004()
    {
        using CollectorWorld world = new();
        string text = Path.Join(world.Root, "font.txt");
        File.WriteAllText(text, "Font license.");
        world.Asset(text, "Font\t1.0\tOFL-1.1\t\t");

        CollectorRun run = world.Run();

        await Assert.That(run.Errors).Contains("NILIC004: asset " + text + ": Holder missing.");
    }

    [Test]
    public async Task RuntimeEntriesOnlyForAnApplication()
    {
        using CollectorWorld world = new();
        RuntimeFramework core = new("Microsoft.NETCore.App", "10.0");

        CollectorRun application = world.Run(LicenseEntryKind.Application, core, new RuntimeFramework("Microsoft.AspNetCore.App", "10.0"));
        CollectorRun component = world.Run(LicenseEntryKind.Component, core);

        await Assert.That(_Names(application)).IsEquivalentTo(
            ["Application Example.App", "Runtime Microsoft.AspNetCore.App", "Runtime Microsoft.NETCore.App"]);
        await Assert.That(application.Inventory!.Entries.Single(static entry => entry.Name == "Microsoft.AspNetCore.App").Link)
            .IsEqualTo("https://github.com/dotnet/aspnetcore");
        await Assert.That(_Names(component)).IsEquivalentTo(["Component Example.App"]);
    }

    [Test]
    public async Task AnIndependentFrameworkNeedsVersionSpecificFacts()
    {
        using CollectorWorld world = new();
        RuntimeFramework framework = new("Example.Runtime", "2.7");
        CollectorRun missing = world.Run(LicenseEntryKind.Application, framework);
        await Assert.That(missing.Errors).Contains("NILIC001");
        world.OverridesJson = """
            {"formatVersion":1,"overrides":[{"name":"Example.Runtime","version":"2.7","license":"MIT","holder":"Example","textFile":null,"link":null}]}
            """;
        CollectorRun resolved = world.Run(LicenseEntryKind.Application, framework);
        await Assert.That(resolved.Inventory!.Entries.Single(static entry => entry.Kind == LicenseEntryKind.Runtime)
            .Holder).IsEqualTo("Example");
    }

    [Test]
    public async Task PluginDependenciesHaveTheirKind()
    {
        using CollectorWorld world = new();
        world.Package("Dep", "1.0.0", _Mit()).Direct("Dep").Project("Helper").DirectProject("Helper");

        CollectorRun run = world.Run(LicenseEntryKind.Plugin);

        await Assert.That(_Names(run)).IsEquivalentTo(["Plugin Example.App", "PluginDependency Dep", "PluginDependency Helper"]);
    }

    #endregion

    #region Output

    [Test]
    public async Task AFailedRunDeletesAnOldOutput()
    {
        using CollectorWorld world = new();
        CollectorRun first = world.Run();
        world.Package("NoHolder", "1.0.0", "<license type=\"expression\">MIT</license>").Direct("NoHolder");

        CollectorRun second = world.Run();

        await Assert.That(first.ExitCode).IsEqualTo(0);
        await Assert.That(second.ExitCode).IsEqualTo(1);
        await Assert.That(File.Exists(world.Output)).IsFalse();
    }

    [Test]
    public async Task TwoRunsWriteTheSameBytes()
    {
        using CollectorWorld world = new();
        world.Package("B", "1.0.0", _Mit()).Package("A", "1.0.0", _Mit()).Direct("B").Direct("A");

        _ = world.Run();
        byte[] first = File.ReadAllBytes(world.Output);
        _ = world.Run();
        byte[] second = File.ReadAllBytes(world.Output);

        await Assert.That(second.SequenceEqual(first)).IsTrue();
    }

    [Test]
    public async Task AMalformedFactsLineNamesItsLineNumber()
    {
        using CollectorWorld world = new();
        world.RawProjectLine("project\tonly-three\tcolumns");

        CollectorRun run = world.Run();

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Errors).Contains("projects.tsv line 2: 3 columns, 'project' has 8.");
    }

    [Test]
    public async Task AWrongHeaderOrAnUnknownLineKindIsReported()
    {
        using CollectorWorld world = new();
        string wrongHeader = Path.Join(world.Root, "wrong.tsv");
        File.WriteAllLines(wrongHeader, ["#ni-license-facts 2", "self\ta\tb\tc\td\te\tf\tg"]);
        string unknownKind = Path.Join(world.Root, "unknown.tsv");
        File.WriteAllLines(unknownKind, ["#ni-license-facts 1", "bogus\tx"]);
        string assetKind = Path.Join(world.Root, "assets-bad.tsv");
        File.WriteAllLines(assetKind, ["#ni-license-assets 1", "font\tx\ty\tz\tw\tv\tu"]);

        bool header = FactsFiles.TryReadFacts(wrongHeader, out _, out string? headerProblem);
        bool kind = FactsFiles.TryReadFacts(unknownKind, out _, out string? kindProblem);
        bool asset = FactsFiles.TryReadAssets(assetKind, out _, out string? assetProblem);
        bool missing = FactsFiles.TryReadFacts(Path.Join(world.Root, "none.tsv"), out _, out string? missingProblem);

        await Assert.That(header).IsFalse();
        await Assert.That(headerProblem).IsEqualTo(wrongHeader + " line 1: the header is not '#ni-license-facts 1'.");
        await Assert.That(kind).IsFalse();
        await Assert.That(kindProblem).IsEqualTo(unknownKind + " line 2: unknown line kind 'bogus'.");
        await Assert.That(asset).IsFalse();
        await Assert.That(assetProblem).IsEqualTo(assetKind + " line 2: unknown line kind 'font'.");
        await Assert.That(missing).IsFalse();
        await Assert.That(missingProblem!).EndsWith("none.tsv: the file was not found.");
    }

    [Test]
    [Arguments("{\"formatVersion\":2,\"overrides\":[]}", "format version 2; this version reads 1.")]
    [Arguments("{\"formatVersion\":1,\"overrides\":[{\"name\":\"\",\"version\":\"1.0\",\"license\":null,\"holder\":null,\"textFile\":null,\"link\":null}]}",
        "an override needs a name and a version.")]
    [Arguments("{\"formatVersion\":1,\"overrides\":[{\"name\":\"P\",\"version\":\"1.0\"}]}", "not valid JSON: ")]
    [Arguments("{\"formatVersion\":1,\"overrides\":[null]}", "override 0 is null.")]
    [Arguments("null", "the document is null.")]
    public async Task ABrokenOverrideFileIsReportedWithItsPath(string json, string problemPart)
    {
        using CollectorWorld world = new();
        world.OverridesJson = json;

        CollectorRun run = world.Run();

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Errors).Contains("licenses.overrides.json : error NILIC003: ");
        await Assert.That(run.Errors).Contains(problemPart);
    }

    [Test]
    public async Task MissingRestoreMembersReportTheFileAndRemoveOldOutput()
    {
        using CollectorWorld world = new();
        _ = world.Run();
        string assets = Path.Join(world.Root, "app", "project.assets.json");
        File.WriteAllText(assets, """{"targets":{"net10.0":{}}}""");
        CollectOptions options = new(assets, "net10.0", null, world.Packages, LicenseEntryKind.Component,
            Path.Join(world.Root, "self.tsv"), Path.Join(world.Root, "projects.tsv"), null, null, CollectorWorld.Texts, [], world.Output);
        using StringWriter errors = new();
        int exit = LicenseCollector.Run(options, errors);
        await Assert.That(exit).IsEqualTo(1);
        await Assert.That(errors.ToString()).Contains(assets + ": unexpected content");
        await Assert.That(File.Exists(world.Output)).IsFalse();
    }

    [Test]
    public async Task ContainmentUsesTheLocationOfTheOpenFile()
    {
        using CollectorWorld world = new();
        string path = Path.Join(world.Root, "notice.txt");
        File.WriteAllText(path, "notice");
        using FileStream file = File.OpenRead(path);
        await Assert.That(ConfinedFile.IsInside(file, world.Root)).IsTrue();
        await Assert.That(ConfinedFile.IsInside(file, world.Packages)).IsFalse();
    }

    /// <summary>
    /// On Windows the permitted folder may be spelled in another letter case than the file system stores (a Git Bash
    /// working
    /// directory gives <c>e:\</c>, the handle reports <c>E:\</c>); the file is still inside. Other systems compare
    /// ordinally.
    /// </summary>
    /// <returns>A task that completes when all assertions pass.</returns>
    [Test]
    public async Task ContainmentIgnoresLetterCaseOnWindowsOnly()
    {
        using CollectorWorld world = new();
        string path = Path.Join(world.Root, "notice.txt");
        File.WriteAllText(path, "notice");
        using FileStream file = File.OpenRead(path);
        string flipped = _FlipCase(world.Root);

        bool inside = ConfinedFile.IsInside(file, flipped);

        await Assert.That(inside).IsEqualTo(OperatingSystem.IsWindows());
    }

    /// <summary>Swaps upper and lower case of every letter, so the result differs from <paramref name="text"/> in each
    /// letter.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text with swapped letter case.</returns>
    private static string _FlipCase(string text) => string.Create(text.Length, text, static (span, source) =>
    {
        for (int i = 0; i < source.Length; i++)
        {
            char ch = source[i];
            span[i] = char.IsUpper(ch)
                ? char.ToLowerInvariant(ch)
                : char.ToUpperInvariant(ch);
        }
    });

    [Test]
    public async Task AMissingAssetsFileReportsNilic003()
    {
        using CollectorWorld world = new();
        CollectOptions options = new(Path.Join(world.Root, "missing.json"), "net10.0", null, world.Packages, LicenseEntryKind.Component,
            Path.Join(world.Root, "s.tsv"), Path.Join(world.Root, "p.tsv"), null, null, CollectorWorld.Texts, [], world.Output);
        File.WriteAllLines(options.SelfFactsFile, ["#ni-license-facts 1"]);
        File.WriteAllLines(options.ProjectFactsFile, ["#ni-license-facts 1"]);
        using StringWriter errors = new();

        int exit = LicenseCollector.Run(options, errors);

        await Assert.That(exit).IsEqualTo(1);
        await Assert.That(errors.ToString()).Contains("missing.json : error NILIC003: " + options.AssetsFile + ": the file was not found.");
    }

    [Test]
    [Category("Slow")]
    public async Task ATextAbove16MiBIsRefused()
    {
        // Slow by design: the test writes a 16 MiB + 1 character file.
        using CollectorWorld world = new();
        string text = Path.Join(world.Root, "huge.txt");
        await File.WriteAllTextAsync(text, new string('x', (16 * 1024 * 1024) + 1));
        world.Asset(text, "Huge\t1.0\tOFL-1.1\tCopyright (c) Huge\t");

        CollectorRun run = world.Run();

        await Assert.That(run.Errors).Contains(text + ": the text is larger than 16 MiB.");
    }

    /// <summary>
    /// The 16 MiB bound counts bytes on disk, not characters: 6 Mi three-byte characters (18 MiB, 6 Mi characters) are
    /// refused.
    /// Catches a bound measured in decoded characters.
    /// </summary>
    [Test]
    [Category("Slow")] // Slow by design: the test writes an 18 MiB file.
    public async Task AMultiByteTextAbove16MiBOnDiskIsRefused()
    {
        using CollectorWorld world = new();
        string text = Path.Join(world.Root, "wide.txt");
        await File.WriteAllTextAsync(text, new string('€', 6 * 1024 * 1024), new UTF8Encoding(false));
        world.Asset(text, "Wide\t1.0\tOFL-1.1\tCopyright (c) Wide\t");

        CollectorRun run = world.Run();

        await Assert.That(run.Errors).Contains(text + ": the text is larger than 16 MiB.");
    }

    /// <summary>A text of exactly 16 MiB on disk is read: the bound is inclusive.</summary>
    [Test]
    [Category("Slow")] // Slow by design: the test writes a 16 MiB file.
    public async Task ATextOfExactly16MiBIsRead()
    {
        using CollectorWorld world = new();
        string text = Path.Join(world.Root, "full.txt");
        await File.WriteAllTextAsync(text, new string('x', 16 * 1024 * 1024));
        world.Asset(text, "Full\t1.0\tOFL-1.1\tCopyright (c) Full\t");

        CollectorRun run = world.Run();

        await Assert.That(run.Errors).DoesNotContain(text + ": the text is larger than 16 MiB.");
    }

    #endregion
}
