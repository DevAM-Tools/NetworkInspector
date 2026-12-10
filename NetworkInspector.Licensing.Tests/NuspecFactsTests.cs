// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing.Tests;

/// <summary>Reading the license facts of a nuspec through the public build CLI.</summary>
internal sealed class NuspecFactsTests
{
    [Test]
    [Arguments("http://schemas.microsoft.com/packaging/2010/07/nuspec.xsd")]
    [Arguments("http://schemas.microsoft.com/packaging/2011/08/nuspec.xsd")]
    [Arguments("http://schemas.microsoft.com/packaging/2012/06/nuspec.xsd")]
    [Arguments("http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd")]
    public async Task EachNuspecNamespaceIsRead(string xmlNamespace)
    {
        string raw = "<?xml version=\"1.0\"?><package xmlns=\"" + xmlNamespace + "\"><metadata><id>P</id>"
            + "<version>1.0.0</version><license type=\"expression\">MIT</license><copyright>Copyright (c) P</copyright>"
            + "<authors>A</authors><projectUrl>https://example.org</projectUrl>"
            + "<licenseUrl>https://example.org/l</licenseUrl></metadata></package>";
        using CollectorWorld world = new();
        world.Package("P", "1.0.0", string.Empty, rawNuspecXml: raw).Direct("P");

        CollectorRun run = world.Run();

        await Assert.That(run.ExitCode).IsEqualTo(0).Because(run.Errors);
        LicenseEntry entry = run.Inventory!.Entries.Single(static item => item.Name == "P");
        await Assert.That(entry.License).IsEqualTo("MIT");
        await Assert.That(entry.Holder).IsEqualTo("Copyright (c) P");
        await Assert.That(entry.Link).IsEqualTo("https://example.org");
    }

    [Test, Property("Card", "TEST-LICENSING-BUILD-FACTS")]
    public async Task ADtdIsRefused()
    {
        string raw = "<?xml version=\"1.0\"?><!DOCTYPE package [<!ENTITY x \"boom\">]>"
            + "<package><metadata><copyright>&x;</copyright></metadata></package>";
        using CollectorWorld world = new();
        world.Package("DtdPkg", "1.0.0", string.Empty, rawNuspecXml: raw).Direct("DtdPkg");

        CollectorRun run = world.Run();

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Errors).Contains("NILIC003");
        await Assert.That(run.Errors).Contains("dtdpkg.nuspec");
    }

    [Test]
    public async Task AnAuthorsOnlyPackageHasTheAuthorsAsHolder()
    {
        using CollectorWorld world = new();
        world.Package("AuthorsOnly", "1.0.0",
            "<license type=\"expression\">MIT</license><authors>  Some Author  </authors>").Direct("AuthorsOnly");

        CollectorRun run = world.Run();

        await Assert.That(run.ExitCode).IsEqualTo(0).Because(run.Errors);
        await Assert.That(run.Inventory!.Entries.Single(static entry => entry.Name == "AuthorsOnly").Holder)
            .IsEqualTo("Some Author");
    }

    [Test]
    public async Task AFileLicenseAndElementsWithoutWhiteSpaceBetweenThemAreRead()
    {
        string raw = "<package><metadata><license type=\"file\">LICENSE.md</license><copyright>C</copyright>"
            + "<authors>A</authors></metadata></package>";
        using CollectorWorld world = new();
        world.Package("Adjacent", "1.0.0", string.Empty, rawNuspecXml: raw).Direct("Adjacent");
        await File.WriteAllTextAsync(Path.Join(world.PackageFolder("Adjacent", "1.0.0"), "LICENSE.md"),
            "Custom license text");

        CollectorRun run = world.Run();

        await Assert.That(run.ExitCode).IsEqualTo(0).Because(run.Errors);
        LicenseEntry entry = run.Inventory!.Entries.Single(static item => item.Name == "Adjacent");
        await Assert.That(entry.License).IsEqualTo("custom");
        await Assert.That(entry.Holder).IsEqualTo("C");
        await Assert.That(entry.Text).IsEqualTo("Custom license text");
    }

    [Test]
    public async Task NestedElementsInsideDependenciesDoNotOverwriteMetadata()
    {
        string xml = "<license type=\"expression\">MIT</license><copyright>Copyright (c) Real</copyright>"
            + "<dependencies><group><license type=\"expression\">GPL-3.0</license>"
            + "<copyright>Fake Nested Holder</copyright><projectUrl>https://evil.example</projectUrl></group></dependencies>";
        using CollectorWorld world = new();
        world.Package("Nested", "1.0.0", xml).Direct("Nested");

        CollectorRun run = world.Run();

        await Assert.That(run.ExitCode).IsEqualTo(0).Because(run.Errors);
        LicenseEntry entry = run.Inventory!.Entries.Single(static item => item.Name == "Nested");
        await Assert.That(entry.License).IsEqualTo("MIT");
        await Assert.That(entry.Holder).IsEqualTo("Copyright (c) Real");
        await Assert.That(entry.Link).IsNull();
    }
}
