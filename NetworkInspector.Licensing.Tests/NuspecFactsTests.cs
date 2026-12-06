// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing.Tests;

/// <summary>Reading the license facts of a nuspec.</summary>
internal sealed class NuspecFactsTests
{
    /// <summary>Writes a nuspec to a temporary file.</summary>
    private static string _Write(string xml)
    {
        string path = Path.Join(TestRunTemp.Root, "ni-nuspec-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture) + ".nuspec");
        File.WriteAllText(path, xml);
        return path;
    }

    [Test]
    [Arguments("http://schemas.microsoft.com/packaging/2010/07/nuspec.xsd")]
    [Arguments("http://schemas.microsoft.com/packaging/2011/08/nuspec.xsd")]
    [Arguments("http://schemas.microsoft.com/packaging/2012/06/nuspec.xsd")]
    [Arguments("http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd")]
    public async Task EachNuspecNamespaceIsRead(string xmlNamespace)
    {
        string path = _Write("<?xml version=\"1.0\"?><package xmlns=\"" + xmlNamespace + "\"><metadata><id>P</id>"
            + "<license type=\"expression\">MIT</license><copyright>Copyright (c) P</copyright><authors>A</authors>"
            + "<projectUrl>https://example.org</projectUrl><licenseUrl>https://example.org/l</licenseUrl></metadata></package>");
        try
        {
            bool read = NuspecFacts.TryRead(path, out NuspecFacts? facts, out string? problem);

            await Assert.That(read).IsTrue().Because(problem ?? string.Empty);
            await Assert.That(facts).IsEqualTo(new NuspecFacts("MIT", null, "Copyright (c) P", "A", "https://example.org", "https://example.org/l"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public async Task ADtdIsRefused()
    {
        string path = _Write("<?xml version=\"1.0\"?><!DOCTYPE package [<!ENTITY x \"boom\">]>"
            + "<package><metadata><copyright>&x;</copyright></metadata></package>");
        try
        {
            bool read = NuspecFacts.TryRead(path, out NuspecFacts? facts, out string? problem);

            await Assert.That(read).IsFalse();
            await Assert.That(facts).IsNull();
            await Assert.That(problem!).StartsWith(path + ": ");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public async Task AnAuthorsOnlyPackageHasTheAuthorsAsHolder()
    {
        using CollectorWorld world = new();
        world.Package("AuthorsOnly", "1.0.0", "<license type=\"expression\">MIT</license><authors>  Some Author  </authors>").Direct("AuthorsOnly");

        CollectorRun run = world.Run();

        await Assert.That(run.ExitCode).IsEqualTo(0).Because(run.Errors);
        await Assert.That(run.Inventory!.Entries.Single(static entry => entry.Name == "AuthorsOnly").Holder).IsEqualTo("Some Author");
    }

    [Test]
    public async Task AFileLicenseAndElementsWithoutWhiteSpaceBetweenThemAreRead()
    {
        // Elements that follow each other without white space: a read element must not swallow the next one.
        string path = _Write("<package><metadata><license type=\"file\">LICENSE.md</license><copyright>C</copyright><authors>A</authors></metadata></package>");
        try
        {
            bool read = NuspecFacts.TryRead(path, out NuspecFacts? facts, out _);

            await Assert.That(read).IsTrue();
            await Assert.That(facts).IsEqualTo(new NuspecFacts(null, "LICENSE.md", "C", "A", null, null));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
