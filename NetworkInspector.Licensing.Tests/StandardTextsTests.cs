// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing.Tests;

/// <summary>The shipped standard texts: the holder fill, the id check, and the recorded digests.</summary>
internal sealed class StandardTextsTests
{
    #region Fill

    [Test]
    public async Task EachRunLoadsItsOwnTemplateOnce()
    {
        using CollectorWorld world = new();
        string path = Path.Join(world.Root, "MIT.txt");
        File.WriteAllText(path, "first\n{holder}");
        StandardTexts first = new(world.Root);
        first.TryGet("MIT", "A", out _);
        File.WriteAllText(path, "second\n{holder}");
        first.TryGet("MIT", "B", out string? cached);
        new StandardTexts(world.Root).TryGet("MIT", "C", out string? fresh);
        await Assert.That(cached).IsEqualTo("first\nCopyright (c) B");
        await Assert.That(fresh).IsEqualTo("second\nCopyright (c) C");
    }

    [Test]
    [Arguments("Copyright (c) Someone", "Copyright (c) Someone")]
    [Arguments("copyright 2020 Someone", "copyright 2020 Someone")]
    [Arguments("© Someone", "© Someone")]
    [Arguments("(c) Someone", "(c) Someone")]
    [Arguments("Someone", "Copyright (c) Someone")]
    public async Task TheHolderLineIsFilledAsGivenOrWithCopyright(string holder, string line)
    {
        bool found = new StandardTexts(CollectorWorld.Texts).TryGet("MIT", holder, out string? text);

        await Assert.That(found).IsTrue();
        await Assert.That(text!.Split('\n')[2]).IsEqualTo(line);
        await Assert.That(text).StartsWith("MIT License\n");
    }

    [Test]
    public async Task ATemplateWithoutHolderIsUnchanged()
    {
        bool found = new StandardTexts(CollectorWorld.Texts).TryGet("Apache-2.0", "Someone", out string? text);
        string file = File.ReadAllText(Path.Join(CollectorWorld.Texts, "Apache-2.0.txt")).Replace("\r\n", "\n", StringComparison.Ordinal);

        await Assert.That(found).IsTrue();
        await Assert.That(text).IsEqualTo(file);
    }

    [Test]
    [Arguments("MIT OR Apache-2.0")]
    [Arguments("../MIT")]
    [Arguments("")]
    [Arguments("Unknown-License")]
    public async Task ALicenseThatIsNoSingleIdHasNoText(string license)
    {
        bool found = new StandardTexts(CollectorWorld.Texts).TryGet(license, "Someone", out string? text);

        await Assert.That(found).IsFalse();
        await Assert.That(text).IsNull();
    }

    #endregion

    #region Digests

    /// <summary>
    /// SHA-256 of each shipped text with LF line ends. Apache-2.0 is the fetched file unchanged; MIT and BSD-3-Clause
    /// have their
    /// holder line replaced by <c>{holder}</c>. Sync: docs/decisions/bundled-assets.md (Standard license texts).
    /// </summary>
    private static readonly Dictionary<string, string> _ShippedDigests = new(StringComparer.Ordinal)
    {
        ["Apache-2.0.txt"] = "074e6e32c86a4c0ef8b3ed25b721ca23aca83df277cd88106ef7177c354615ff",
        ["BSD-3-Clause.txt"] = "e97c73292cf9b08efb64b6513f8fc73c9890fe7abcea17fddfa23e2e1e023cf9",
        ["MIT.txt"] = "e8b54ebf5cd9d0ced306ca53044a6921051423c367c2774a9e9701ecd23f2a2e",
    };

    [Test]
    public async Task TheThreeShippedTextsMatchTheirRecordedSha256()
    {
        foreach ((string file, string digest) in _ShippedDigests)
        {
            string text = File.ReadAllText(Path.Join(CollectorWorld.Texts, file)).Replace("\r\n", "\n", StringComparison
                .Ordinal);
            string actual = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
            int holderLines = text.Split('\n').Count(static line => line == "{holder}");

            await Assert.That(actual).IsEqualTo(digest).Because(file);
            await Assert.That(text).DoesNotContain("<year>");
            await Assert.That(holderLines).IsEqualTo(file == "Apache-2.0.txt" ? 0 : 1);
        }
    }

    #endregion
}
