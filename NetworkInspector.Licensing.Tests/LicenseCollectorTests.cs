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
    public async Task DesignOnlyContentFilesAreExcludedWhileCopiedContentAndTransitiveRuntimeShip()
    {
        using CollectorWorld world = new();
        world
            .Package("DesignOnly", "1.0.0", _Mit(), dependencies: ["ShippedChild"], files: [],
                contentFiles: [("contentFiles/any/any/readme.md", "None", false)])
            .Package("CopiedContent", "1.0.0", _Mit(), files: [],
                contentFiles: [("contentFiles/any/any/data.json", "None", true)])
            .Package("ShippedChild", "1.0.0", _Mit())
            .Direct("DesignOnly")
            .Direct("CopiedContent");

        CollectorRun run = world.Run(LicenseEntryKind.Component);

        await Assert.That(run.ExitCode).IsEqualTo(0);
        await Assert.That(_Names(run)).IsEquivalentTo([
            "Component Example.App",
            "Component CopiedContent",
            "Component ShippedChild",
        ]);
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
    public async Task ACompoundExpressionWithAnUnknownTemplateReportsTextUnknown()
    {
        using CollectorWorld world = new();
        world.Package("Dual", "1.0.0",
            "<license type=\"expression\">MIT OR Custom-Unknown</license><copyright>Copyright (c) Dual</copyright>")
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
        RuntimeFrameworkArg core = new("Microsoft.NETCore.App", "10.0");

        CollectorRun application = world.Run(LicenseEntryKind.Application, core,
            new RuntimeFrameworkArg("Microsoft.AspNetCore.App", "10.0"));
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
        RuntimeFrameworkArg framework = new("Example.Runtime", "2.7");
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
        _ = world.Run();
        string assets = Path.Join(world.Root, "app", "project.assets.json");
        string wrongHeader = Path.Join(world.Root, "wrong.tsv");
        File.WriteAllLines(wrongHeader, ["#ni-license-facts 2", "self\ta\tb\tc\td\te\tf\tg"]);
        string unknownKind = Path.Join(world.Root, "unknown.tsv");
        File.WriteAllLines(unknownKind, ["#ni-license-facts 1", "bogus\tx"]);
        string assetKind = Path.Join(world.Root, "assets-bad.tsv");
        File.WriteAllLines(assetKind, ["#ni-license-assets 1", "font\tx\ty\tz\tw\tv\tu"]);

        using StringWriter badInputs = new();
        int badExit = LicenseBuildCli.Run(
            [
                "collect", "--assets", assets, "--tfm", "net10.0", "--packages", world.Packages,
                "--kind", "Component", "--self", wrongHeader, "--projects", unknownKind,
                "--assets-list", assetKind, "--texts", CollectorWorld.Texts, "--out", world.Output,
            ],
            badInputs);

        using StringWriter missingSelf = new();
        int missingExit = LicenseBuildCli.Run(
            [
                "collect", "--assets", assets, "--tfm", "net10.0", "--packages", world.Packages,
                "--kind", "Component", "--self", Path.Join(world.Root, "none.tsv"),
                "--projects", Path.Join(world.Root, "projects.tsv"),
                "--texts", CollectorWorld.Texts, "--out", world.Output,
            ],
            missingSelf);

        await Assert.That(badExit).IsEqualTo(1);
        await Assert.That(badInputs.ToString())
            .Contains(wrongHeader + " line 1: the header is not '#ni-license-facts 1'.");
        await Assert.That(badInputs.ToString()).Contains(unknownKind + " line 2: unknown line kind 'bogus'.");
        await Assert.That(badInputs.ToString()).Contains(assetKind + " line 2: unknown line kind 'font'.");
        await Assert.That(missingExit).IsEqualTo(1);
        await Assert.That(missingSelf.ToString()).Contains("none.tsv: the file was not found.");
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
        using StringWriter errors = new();
        int exit = LicenseBuildCli.Run(
            [
                "collect", "--assets", assets, "--tfm", "net10.0", "--packages", world.Packages,
                "--kind", "Component", "--self", Path.Join(world.Root, "self.tsv"),
                "--projects", Path.Join(world.Root, "projects.tsv"), "--texts", CollectorWorld.Texts,
                "--out", world.Output,
            ],
            errors);
        await Assert.That(exit).IsEqualTo(1);
        await Assert.That(errors.ToString()).Contains(assets + ": unexpected content");
        await Assert.That(File.Exists(world.Output)).IsFalse();
    }

    [Test, Property("Card", "TEST-LICENSING-BUILD-CONFINEMENT")]
    public async Task ContainmentAcceptsJunctionedPackagesRootAndRefusesEscapingJunction()
    {
        using CollectorWorld world = new();
        string linkedRoot = Path.Join(world.Root, "linked-packages");
        try
        {
            await Assert.That(DirectoryLinkHelper.TryCreate(linkedRoot, world.Packages)).IsTrue();

            world.Package("InsidePkg", "1.0.0", "<license type=\"file\">LICENSE.txt</license><copyright>C</copyright>")
                .Direct("InsidePkg");
            await File.WriteAllTextAsync(Path.Join(world.PackageFolder("InsidePkg", "1.0.0"), "LICENSE.txt"),
                "Valid text inside junctioned root");
            world.PackagesRootOverride = linkedRoot;

            CollectorRun okRun = world.Run();

            await Assert.That(okRun.ExitCode).IsEqualTo(0).Because(okRun.Errors);
            await Assert.That(okRun.Inventory!.Entries.Single(static entry => entry.Name == "InsidePkg").Text)
                .IsEqualTo("Valid text inside junctioned root");

            // Now add a junctioned subfolder inside the package pointing outside the package folder.
            string outside = Path.Join(world.Root, "secret-dir");
            _ = Directory.CreateDirectory(outside);
            await File.WriteAllTextAsync(Path.Join(outside, "secret.txt"), "top secret");
            using CollectorWorld escapeWorld = new();
            escapeWorld.Package("EscapePkg", "1.0.0",
                "<license type=\"file\">sub/secret.txt</license><copyright>C</copyright>").Direct("EscapePkg");
            string subLink = Path.Join(escapeWorld.PackageFolder("EscapePkg", "1.0.0"), "sub");
            try
            {
                await Assert.That(DirectoryLinkHelper.TryCreate(subLink, outside)).IsTrue();

                CollectorRun escapeRun = escapeWorld.Run();

                await Assert.That(escapeRun.ExitCode).IsEqualTo(1);
                await Assert.That(escapeRun.Errors).Contains("NILIC002");
                await Assert.That(escapeRun.Errors).Contains("leaves its permitted folder.");
            }
            finally
            {
                if (Directory.Exists(subLink))
                {
                    Directory.Delete(subLink, recursive: false);
                }
            }
        }
        finally
        {
            if (Directory.Exists(linkedRoot))
            {
                Directory.Delete(linkedRoot, recursive: false);
            }
        }
    }

    [Test]
    public async Task ContainmentAcceptsFlippedCaseRootOnWindows()
    {
        using CollectorWorld world = new();
        world.Package("CasePkg", "1.0.0", "<license type=\"file\">LICENSE.txt</license><copyright>C</copyright>")
            .Direct("CasePkg");
        await File.WriteAllTextAsync(Path.Join(world.PackageFolder("CasePkg", "1.0.0"), "LICENSE.txt"),
            "Package license text");
        world.PackagesRootOverride = OperatingSystem.IsWindows()
            ? _FlipCase(world.Packages)
            : world.Packages;

        CollectorRun run = world.Run();

        await Assert.That(run.ExitCode).IsEqualTo(0).Because(run.Errors);
        await Assert.That(run.Inventory!.Entries.Single(static entry => entry.Name == "CasePkg").Text)
            .IsEqualTo("Package license text");
    }

    [Test, Property("Card", "TEST-LICENSING-BUILD-CONFINEMENT")]
    public async Task PackagePathEscapeIsRefused()
    {
        using CollectorWorld world = new();
        string outside = Path.Join(world.Root, "outside-pkg");
        _ = Directory.CreateDirectory(outside);
        await File.WriteAllTextAsync(Path.Join(outside, "evil.nuspec"),
            "<package><metadata><license type=\"expression\">MIT</license><copyright>C</copyright></metadata></package>");
        world.Package("Evil", "1.0.0", string.Empty, packagePathOverride: "../outside-pkg").Direct("Evil");

        CollectorRun run = world.Run();

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Errors).Contains("NILIC003");
        await Assert.That(run.Errors).Contains("package folder of Evil 1.0.0 not found");
    }

    [Test, Property("Card", "TEST-LICENSING-BUILD-CONFINEMENT")]
    public async Task PackageInputsFileIsNotWrittenWhenCollectionFails()
    {
        using CollectorWorld world = new();
        string inputsFile = Path.Join(world.Root, "obj", "package-inputs.txt");
        world.PackageInputsFile = inputsFile;
        world.Package("BadLink", "1.0.0", "<license type=\"file\">LICENSE.txt</license><copyright>C</copyright>")
            .Direct("BadLink");
        await File.WriteAllTextAsync(Path.Join(world.PackageFolder("BadLink", "1.0.0"), "LICENSE.txt"), "   \r\n\t  ");

        CollectorRun run = world.Run();

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Errors).Contains("the text is empty.");
        await Assert.That(File.Exists(inputsFile)).IsFalse();
    }

    [Test, Property("Card", "TEST-LICENSING-BUILD-OVERRIDES")]
    public async Task BlankAndNoOpOverridesAreRefused()
    {
        using CollectorWorld blankWorld = new();
        blankWorld.OverridesJson = """
            {"formatVersion":1,"overrides":[{"name":"Pkg","version":"1.0","license":"   ","holder":null,"textFile":null,"link":null}]}
            """;
        CollectorRun blankRun = blankWorld.Run();

        using CollectorWorld noopWorld = new();
        noopWorld.OverridesJson = """
            {"formatVersion":1,"overrides":[{"name":"Pkg","version":"1.0","license":null,"holder":null,"textFile":null,"link":null}]}
            """;
        CollectorRun noopRun = noopWorld.Run();

        await Assert.That(blankRun.ExitCode).IsEqualTo(1);
        await Assert.That(blankRun.Errors).Contains("has a blank value.");
        await Assert.That(noopRun.ExitCode).IsEqualTo(1);
        await Assert.That(noopRun.Errors).Contains("must state at least one fact.");
    }

    [Test]
    public async Task TransitiveDependencyOrderDoesNotChangeRequiredBy()
    {
        using CollectorWorld first = new();
        first.Package("Root", "1.0.0", _Mit(), dependencies: ["Zeta", "Alpha"]).Direct("Root");
        first.Package("Zeta", "1.0.0", _Mit(), dependencies: ["Shared"]).Package("Alpha", "1.0.0", _Mit(),
            dependencies: ["Shared"]).Package("Shared", "1.0.0", _Mit());

        using CollectorWorld second = new();
        second.Package("Root", "1.0.0", _Mit(), dependencies: ["Alpha", "Zeta"]).Direct("Root");
        second.Package("Alpha", "1.0.0", _Mit(), dependencies: ["Shared"]).Package("Zeta", "1.0.0", _Mit(),
            dependencies: ["Shared"]).Package("Shared", "1.0.0", _Mit());

        CollectorRun firstRun = first.Run();
        CollectorRun secondRun = second.Run();

        await Assert.That(firstRun.ExitCode).IsEqualTo(0).Because(firstRun.Errors);
        await Assert.That(secondRun.ExitCode).IsEqualTo(0).Because(secondRun.Errors);
        await Assert.That(firstRun.Inventory!.Entries)
            .IsEquivalentTo(secondRun.Inventory!.Entries, CollectionOrdering.Matching);
    }

    [Test]
    public async Task UnsafePackageLinksAreOmitted()
    {
        using CollectorWorld world = new();
        world.Package("Creds", "1.0.0",
            "<license type=\"expression\">MIT</license><copyright>C</copyright><projectUrl>https://user:pass@example.org</projectUrl>")
            .Direct("Creds");

        CollectorRun run = world.Run();

        await Assert.That(run.ExitCode).IsEqualTo(0).Because(run.Errors);
        await Assert.That(run.Inventory!.Entries.Single(static entry => entry.Name == "Creds").Link).IsNull();
    }

    [Test, Property("Card", "TEST-LICENSING-BUILD-FACTS")]
    public async Task AutoDiscoveryCombinesRootLicenseFilesExtractsHolderAndRejectsInvalidUtf8()
    {
        string realApache = await File.ReadAllTextAsync(Path.Join(CollectorWorld.Texts, "Apache-2.0.txt"));
        using CollectorWorld world = new();
        world.Package("AutoDual", "1.0.0", "<license type=\"expression\">MIT OR Apache-2.0</license>")
            .Direct("AutoDual");
        string pkgDir = world.PackageFolder("AutoDual", "1.0.0");
        await File.WriteAllTextAsync(Path.Join(pkgDir, "LICENSE-MIT"),
            "MIT License\n\nCopyright (c) Auto Corp\n\nPermission is granted.");
        await File.WriteAllTextAsync(Path.Join(pkgDir, "LICENSE-APACHE"), realApache);

        CollectorRun okRun = world.Run();

        await Assert.That(okRun.ExitCode).IsEqualTo(0).Because(okRun.Errors);
        LicenseEntry entry = okRun.Inventory!.Entries.Single(static item => item.Name == "AutoDual");
        await Assert.That(entry.Holder).IsEqualTo("Copyright (c) Auto Corp");
        await Assert.That(entry.Text).Contains("Apache License");
        await Assert.That(entry.Text).Contains("\n\n---\n\nMIT License");

        // Standalone Apache-2.0 text (with clause 4(c)) without copyright/authors must NOT fabricate clause 4(c) as
        // holder; it must fail closed with NILIC001 holder unknown.
        using CollectorWorld apacheOnly = new();
        apacheOnly.Package("ApacheNoHolder", "1.0.0", "<license type=\"expression\">Apache-2.0</license>")
            .Direct("ApacheNoHolder");
        await File.WriteAllTextAsync(Path.Join(apacheOnly.PackageFolder("ApacheNoHolder", "1.0.0"), "LICENSE"),
            realApache);

        CollectorRun apacheRun = apacheOnly.Run();

        await Assert.That(apacheRun.ExitCode).IsEqualTo(1);
        await Assert.That(apacheRun.Errors).Contains("NILIC001");
        await Assert.That(apacheRun.Errors).Contains("ApacheNoHolder 1.0.0: holder unknown.");

        // Non-UTF-8 license file must fail closed with NILIC003.
        using CollectorWorld badUtf8 = new();
        badUtf8.Package("BadBytes", "1.0.0",
            "<license type=\"file\">LICENSE.txt</license><copyright>C</copyright>").Direct("BadBytes");
        await File.WriteAllBytesAsync(Path.Join(badUtf8.PackageFolder("BadBytes", "1.0.0"), "LICENSE.txt"),
            [0xFF, 0xFE, 0x80, 0x81]);

        CollectorRun badRun = badUtf8.Run();

        await Assert.That(badRun.ExitCode).IsEqualTo(1);
        await Assert.That(badRun.Errors).Contains("NILIC003");
        await Assert.That(badRun.Errors).Contains("not valid UTF-8");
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
        string self = Path.Join(world.Root, "s.tsv");
        string projects = Path.Join(world.Root, "p.tsv");
        string missing = Path.Join(world.Root, "missing.json");
        File.WriteAllLines(self, ["#ni-license-facts 1"]);
        File.WriteAllLines(projects, ["#ni-license-facts 1"]);
        using StringWriter errors = new();

        int exit = LicenseBuildCli.Run(
            [
                "collect", "--assets", missing, "--tfm", "net10.0", "--packages", world.Packages,
                "--kind", "Component", "--self", self, "--projects", projects,
                "--texts", CollectorWorld.Texts, "--out", world.Output,
            ],
            errors);

        await Assert.That(exit).IsEqualTo(1);
        await Assert.That(errors.ToString()).Contains("missing.json : error NILIC003: " + missing + ": the file was not found.");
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

    #region Companion notices and notices output

    [Test]
    public async Task CompanionNoticeAndThirdPartyFilesAreAppendedInOrdinalOrder()
    {
        using CollectorWorld world = new();
        string inputsFile = Path.Join(world.Root, "obj", "inputs.txt");
        world.PackageInputsFile = inputsFile;
        world.Package("ApachePkg", "1.0.0",
            "<license type=\"expression\">Apache-2.0</license><copyright>Copyright (c) Apache Org</copyright>")
            .Direct("ApachePkg");
        string folder = world.PackageFolder("ApachePkg", "1.0.0");
        string noticePath = Path.Join(folder, "NOTICE");
        string thirdPartyPath = Path.Join(folder, "THIRD-PARTY-NOTICES.txt");
        string patentsPath = Path.Join(folder, "PATENTS.txt");
        await File.WriteAllTextAsync(noticePath, "ApachePkg NOTICE attribution.");
        await File.WriteAllTextAsync(thirdPartyPath, "Embedded C library notice.\fPage 2 notice.");
        await File.WriteAllTextAsync(patentsPath, "Additional patent grant.");

        CollectorRun run = world.Run();

        await Assert.That(run.ExitCode).IsEqualTo(0).Because(run.Errors);
        LicenseEntry entry = run.Inventory!.Entries.Single(static item => item.Name == "ApachePkg");
        await Assert.That(entry.Text).Contains("Copyright (c) Apache Org");
        await Assert.That(entry.Text).DoesNotContain("[yyyy]");
        int noticeIdx = entry.Text.IndexOf("ApachePkg NOTICE attribution.", StringComparison.Ordinal);
        int patentsIdx = entry.Text.IndexOf("Additional patent grant.", StringComparison.Ordinal);
        int thirdIdx = entry.Text.IndexOf("Embedded C library notice.\nPage 2 notice.", StringComparison.Ordinal);
        await Assert.That(noticeIdx).IsGreaterThan(0);
        await Assert.That(patentsIdx).IsGreaterThan(noticeIdx);
        await Assert.That(thirdIdx).IsGreaterThan(patentsIdx);
        string[] tracked = await File.ReadAllLinesAsync(inputsFile);
        await Assert.That(tracked).Contains(noticePath);
        await Assert.That(tracked).Contains(thirdPartyPath);
        await Assert.That(tracked).Contains(patentsPath);
    }

    [Test]
    public async Task ExplicitLicenseFileAlsoCollectsCompanionNoticesWithoutDuplication()
    {
        using CollectorWorld world = new();
        world.Package("NativePkg", "1.0.0",
            "<license type=\"file\">LICENSE.txt</license><copyright>Copyright (c) Native</copyright>")
            .Package("NoticeOnly", "1.0.0",
                "<license type=\"file\">NOTICE.txt</license><copyright>Copyright (c) NoticeOnly</copyright>")
            .Direct("NativePkg")
            .Direct("NoticeOnly");
        string nativeFolder = world.PackageFolder("NativePkg", "1.0.0");
        await File.WriteAllTextAsync(Path.Join(nativeFolder, "LICENSE.txt"), "Wrapper MIT text.");
        await File.WriteAllTextAsync(Path.Join(nativeFolder, "ThirdPartyNotices.txt"), "Bundled native BSD text.");
        string noticeFolder = world.PackageFolder("NoticeOnly", "1.0.0");
        await File.WriteAllTextAsync(Path.Join(noticeFolder, "NOTICE.txt"), "Sole notice license.");

        CollectorRun run = world.Run();

        await Assert.That(run.ExitCode).IsEqualTo(0).Because(run.Errors);
        LicenseEntry native = run.Inventory!.Entries.Single(static item => item.Name == "NativePkg");
        LicenseEntry sole = run.Inventory.Entries.Single(static item => item.Name == "NoticeOnly");
        await Assert.That(native.Text).IsEqualTo("Wrapper MIT text.\n\n---\n\nBundled native BSD text.");
        await Assert.That(sole.Text).IsEqualTo("Sole notice license.");
    }

    [Test]
    public async Task InvalidUtf8InCompanionNoticeFailsClosedWithNilic003()
    {
        using CollectorWorld world = new();
        world.Package("BadNotice", "1.0.0", _Mit()).Direct("BadNotice");
        await File.WriteAllBytesAsync(Path.Join(world.PackageFolder("BadNotice", "1.0.0"), "NOTICE.txt"),
            [0xFF, 0xFE, 0x41]);

        CollectorRun run = world.Run();

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Errors).Contains("NILIC003");
        await Assert.That(run.Errors).Contains("not valid UTF-8");
    }

    [Test]
    public async Task NoticesOutputWritesDeterministicFileAndDeletesStaleOnFailure()
    {
        using CollectorWorld world = new();
        string noticesPath = Path.Join(world.Root, "obj", LicenseInventory.NoticesFileName);
        world.NoticesOutputFile = noticesPath;
        world.Package("Good", "1.0.0", _Mit()).Direct("Good");

        CollectorRun ok = world.Run();

        await Assert.That(ok.ExitCode).IsEqualTo(0).Because(ok.Errors);
        await Assert.That(File.Exists(noticesPath)).IsTrue();
        string written = await File.ReadAllTextAsync(noticesPath);
        await Assert.That(written).IsEqualTo(ok.Inventory!.FormatNoticesText());

        world.Package("Broken", "1.0.0", "<license type=\"expression\">MIT</license>").Direct("Broken");
        CollectorRun failed = world.Run();

        await Assert.That(failed.ExitCode).IsEqualTo(1);
        await Assert.That(File.Exists(noticesPath)).IsFalse();
        await Assert.That(File.Exists(world.Output)).IsFalse();
    }

    #endregion
}
