// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing.Tests;

/// <summary>The tool's command line.</summary>
internal sealed class CollectOptionsTests
{
    /// <summary>A complete command line with every option.</summary>
    private static readonly string[] _All =
    [
        "collect", "--assets", "a.json", "--tfm", "net10.0", "--rid", "win-x64", "--packages", "p", "--kind", "Plugin",
        "--self", "s.tsv", "--projects", "r.tsv", "--assets-list", "l.tsv", "--overrides", "o.json", "--texts", "t",
        "--framework", "Microsoft.NETCore.App=10.0", "--framework", "Microsoft.AspNetCore.App=10.0", "--out", "x.json",
    ];

    [Test]
    public async Task AllOptionsParse()
    {
        bool parsed = CollectOptions.TryParse(_All, out CollectOptions? options, out string? usage);

        await Assert.That(parsed).IsTrue().Because(usage ?? string.Empty);
        await Assert.That(options!.Kind).IsEqualTo(LicenseEntryKind.Plugin);
        await Assert.That(options.RuntimeIdentifier).IsEqualTo("win-x64");
        await Assert.That(options.AssetsListFile).IsEqualTo("l.tsv");
        await Assert.That(options.Frameworks).IsEquivalentTo(
            [new RuntimeFramework("Microsoft.NETCore.App", "10.0"), new RuntimeFramework("Microsoft.AspNetCore.App", "10.0")]);
        await Assert.That(options.OutputFile).IsEqualTo("x.json");
    }

    [Test]
    public async Task AnUnknownOptionIsUsage()
    {
        bool parsed = CollectOptions.TryParse([.. _All, "--color", "red"], out _, out string? usage);

        await Assert.That(parsed).IsFalse();
        await Assert.That(usage!).StartsWith("Unknown option --color.");
        await Assert.That(usage).Contains("Usage: dotnet exec NetworkInspector.Licensing.Build.dll collect");
    }

    [Test]
    [Arguments("--assets")]
    [Arguments("--out")]
    [Arguments("--texts")]
    public async Task AMissingRequiredOptionIsUsage(string option)
    {
        List<string> args = [.. _All];
        int index = args.IndexOf(option);
        args.RemoveRange(index, 2);

        bool parsed = CollectOptions.TryParse([.. args], out _, out string? usage);

        await Assert.That(parsed).IsFalse();
        await Assert.That(usage!).StartsWith("The option " + option + " is required.");
    }

    [Test]
    public async Task ARepeatedOptionIsUsage()
    {
        bool parsed = CollectOptions.TryParse([.. _All, "--tfm", "net9.0"], out _, out string? usage);
        bool noVerb = CollectOptions.TryParse(["build"], out _, out string? verbUsage);
        bool noValue = CollectOptions.TryParse(["collect", "--assets"], out _, out string? valueUsage);

        await Assert.That(parsed).IsFalse();
        await Assert.That(usage!).StartsWith("The option --tfm is given twice.");
        await Assert.That(noVerb).IsFalse();
        await Assert.That(verbUsage!).StartsWith("The first argument must be 'collect'.");
        await Assert.That(noValue).IsFalse();
        await Assert.That(valueUsage!).StartsWith("The option --assets has no value.");
    }

    [Test]
    [Arguments("Microsoft.NETCore.App")]
    [Arguments("=10.0")]
    [Arguments("Microsoft.NETCore.App=")]
    public async Task AFrameworkWithoutEqualsIsUsage(string framework)
    {
        bool parsed = CollectOptions.TryParse([.. _All, "--framework", framework], out _, out string? usage);

        await Assert.That(parsed).IsFalse();
        await Assert.That(usage!).StartsWith("The framework '" + framework + "' is not <name>=<version>.");
    }

    [Test]
    [Arguments("application")]
    [Arguments("Asset")]
    public async Task AnUnknownKindIsUsage(string kind)
    {
        string[] args = [.. _All];
        args[Array.IndexOf(args, "--kind") + 1] = kind;

        bool parsed = CollectOptions.TryParse(args, out _, out string? usage);

        await Assert.That(parsed).IsFalse();
        await Assert.That(usage!).StartsWith("Unknown kind '" + kind + "'");
    }
}
