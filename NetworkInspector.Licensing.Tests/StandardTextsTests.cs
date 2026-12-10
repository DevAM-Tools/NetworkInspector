// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing.Tests;

/// <summary>The shipped standard texts: holder fill, compound expression composition, id check, and recorded
/// digests.</summary>
internal sealed class StandardTextsTests
{
    #region Fill and composition

    [Test]
    public async Task EachRunReadsItsConfiguredTextsFolder()
    {
        using CollectorWorld world = new();
        string textsDir = Path.Join(world.Root, "custom-texts");
        _ = Directory.CreateDirectory(textsDir);
        string templatePath = Path.Join(textsDir, "MIT.txt");
        await File.WriteAllTextAsync(templatePath, "first\n{holder}");
        world.TextsFolder = textsDir;
        world.Package("One", "1.0.0", "<license type=\"expression\">MIT</license><copyright>A</copyright>").Direct("One");

        CollectorRun first = world.Run();
        await File.WriteAllTextAsync(templatePath, "second\n{holder}");
        CollectorRun second = world.Run();

        await Assert.That(first.ExitCode).IsEqualTo(0).Because(first.Errors);
        await Assert.That(second.ExitCode).IsEqualTo(0).Because(second.Errors);
        await Assert.That(first.Inventory!.Entries.Single(static item => item.Name == "One").Text)
            .IsEqualTo("first\nCopyright (c) A");
        await Assert.That(second.Inventory!.Entries.Single(static item => item.Name == "One").Text)
            .IsEqualTo("second\nCopyright (c) A");
    }

    [Test]
    [Arguments("Copyright (c) Someone", "Copyright (c) Someone")]
    [Arguments("copyright 2020 Someone", "copyright 2020 Someone")]
    [Arguments("© Someone", "© Someone")]
    [Arguments("(c) Someone", "(c) Someone")]
    [Arguments("Someone", "Copyright (c) Someone")]
    public async Task TheHolderLineIsFilledAsGivenOrWithCopyright(string holder, string line)
    {
        using CollectorWorld world = new();
        world.Package("HolderPkg", "1.0.0",
            "<license type=\"expression\">MIT</license><copyright>" + holder + "</copyright>").Direct("HolderPkg");

        CollectorRun run = world.Run();

        await Assert.That(run.ExitCode).IsEqualTo(0).Because(run.Errors);
        string text = run.Inventory!.Entries.Single(static item => item.Name == "HolderPkg").Text;
        await Assert.That(text.Split('\n')[2]).IsEqualTo(line);
        await Assert.That(text).StartsWith("MIT License\n");
    }

    [Test]
    [Arguments("Apache-2.0", "Apache License\n", "END OF TERMS AND CONDITIONS")]
    [Arguments("Zlib", "zlib License\n", "source distribution.")]
    public async Task ApacheAndZlibTemplatesFillHolderWithoutBoilerplatePlaceholders(string license, string prefix,
        string suffix)
    {
        using CollectorWorld world = new();
        world.Package("StaticPkg", "1.0.0",
            "<license type=\"expression\">" + license + "</license><copyright>Someone</copyright>").Direct("StaticPkg");

        CollectorRun run = world.Run();

        await Assert.That(run.ExitCode).IsEqualTo(0).Because(run.Errors);
        string text = run.Inventory!.Entries.Single(static item => item.Name == "StaticPkg").Text;
        await Assert.That(text).StartsWith(prefix);
        await Assert.That(text).Contains("Copyright (c) Someone");
        await Assert.That(text).DoesNotContain("[yyyy]");
        await Assert.That(text).DoesNotContain("[name of copyright owner]");
        await Assert.That(text.TrimEnd()).EndsWith(suffix);
    }

    [Test, Property("Card", "TEST-LICENSING-BUILD-FACTS")]
    [Arguments("MIT OR Apache-2.0")]
    [Arguments("(BSD-2-Clause AND ISC) OR Zlib")]
    public async Task CompoundExpressionsOfKnownBundledTemplatesComposeDeterministically(string expression)
    {
        using CollectorWorld world = new();
        world.Package("DualPkg", "1.0.0",
            "<license type=\"expression\">" + expression + "</license><copyright>Copyright (c) Dual</copyright>")
            .Direct("DualPkg");

        CollectorRun run = world.Run();

        await Assert.That(run.ExitCode).IsEqualTo(0).Because(run.Errors);
        string text = run.Inventory!.Entries.Single(static item => item.Name == "DualPkg").Text;
        await Assert.That(text).Contains("\n\n---\n\n");
        await Assert.That(text).Contains("Copyright (c) Dual");
    }

    [Test]
    [Arguments("mit")]
    [Arguments("MIT OR mit")]
    [Arguments("MIT OR Unknown-License")]
    [Arguments("Apache-2.0 WITH LLVM-exception")]
    [Arguments("../MIT")]
    [Arguments("MIT OR ../Apache-2.0")]
    [Arguments("Unknown-License")]
    public async Task AnUnsupportedOrUnknownLicenseReportsUnknownText(string license)
    {
        using CollectorWorld world = new();
        world.Package("Compound", "1.0.0",
            "<license type=\"expression\">" + license + "</license><copyright>Someone</copyright>").Direct("Compound");

        CollectorRun run = world.Run();

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Errors).Contains("NILIC001");
        await Assert.That(run.Errors).Contains("Compound 1.0.0: text unknown.");
    }

    #endregion

    #region Digests

    /// <summary>
    /// SHA-256 of each shipped text with LF line ends. Every shipped template carries one <c>{holder}</c> line and zero
    /// unpopulated template placeholders (<c>&lt;year&gt;</c>, <c>[yyyy]</c>). Sync: docs/decisions/bundled-assets.md
    /// (Standard license texts).
    /// </summary>
    private static readonly Dictionary<string, (string Digest, int HolderLines)> _ShippedDigests =
        new(StringComparer.Ordinal)
    {
        ["Apache-2.0.txt"] = ("f839dcfee55364667842a490c13ddf891b287775be726771d418dc7ab31d1101", 1),
        ["BSD-2-Clause.txt"] = ("c4110b1eacc548d5be63e795aef15f0279f22b5e5688878f63f5776b4cb36089", 1),
        ["BSD-3-Clause.txt"] = ("e97c73292cf9b08efb64b6513f8fc73c9890fe7abcea17fddfa23e2e1e023cf9", 1),
        ["ISC.txt"] = ("e2388d05cfe1df4b3bddbf4be25838a7e3061f9ea20488463500195126ff8cc3", 1),
        ["MIT.txt"] = ("e8b54ebf5cd9d0ced306ca53044a6921051423c367c2774a9e9701ecd23f2a2e", 1),
        ["Zlib.txt"] = ("546870fe787b1db2107e4b33244a53a0fbead4f9b3b245dbaec93ff6107c9414", 1),
    };

    [Test]
    public async Task TheSixShippedTextsMatchTheirRecordedSha256()
    {
        foreach ((string file, (string digest, int expectedHolders)) in _ShippedDigests)
        {
            string text = File.ReadAllText(Path.Join(CollectorWorld.Texts, file)).Replace("\r\n", "\n", StringComparison
                .Ordinal);
            string actual = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
            int holderLines = text.Split('\n').Count(static line => line == "{holder}");

            await Assert.That(actual).IsEqualTo(digest).Because(file);
            await Assert.That(text).DoesNotContain("<year>");
            await Assert.That(text).DoesNotContain("[yyyy]");
            await Assert.That(text).DoesNotContain("[name of copyright owner]");
            await Assert.That(holderLines).IsEqualTo(expectedHolders);
        }
    }

    #endregion
}
