// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing.Tests;

/// <summary>The tool's public command line.</summary>
internal sealed class CollectOptionsTests
{
    /// <summary>A complete command line with every option.</summary>
    private static readonly string[] _All =
    [
        "collect", "--assets", "a.json", "--tfm", "net10.0", "--rid", "win-x64", "--packages", "p", "--kind", "Plugin",
        "--self", "s.tsv", "--projects", "r.tsv", "--assets-list", "l.tsv", "--overrides", "o.json", "--texts", "t",
        "--framework", "Microsoft.NETCore.App=10.0", "--framework", "Microsoft.AspNetCore.App=10.0",
        "--notices-out", "THIRD-PARTY-NOTICES.txt", "--out", "x.json",
    ];

    /// <summary>Runs the public CLI with the given arguments and returns the exit code and stderr output.</summary>
    private static (int ExitCode, string Errors) _Run(string[] args)
    {
        using StringWriter errors = new();
        int exit = LicenseBuildCli.Run(args, errors);
        return (exit, errors.ToString());
    }

    [Test]
    public async Task AllOptionsParseAndReachCollection()
    {
        (int exit, string errors) = _Run(_All);

        // Option parsing succeeds (not exit code 2); execution fails cleanly on missing synthetic files (exit 1).
        await Assert.That(exit).IsEqualTo(1);
        await Assert.That(errors).Contains("NILIC003");
    }

    [Test]
    public async Task AnUnknownOptionIsUsage()
    {
        (int exit, string usage) = _Run([.. _All, "--color", "red"]);

        await Assert.That(exit).IsEqualTo(2);
        await Assert.That(usage).StartsWith("Unknown option --color.");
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

        (int exit, string usage) = _Run([.. args]);

        await Assert.That(exit).IsEqualTo(2);
        await Assert.That(usage).StartsWith("The option " + option + " is required.");
    }

    [Test]
    public async Task ARepeatedOptionIsUsage()
    {
        (int dupExit, string dupUsage) = _Run([.. _All, "--tfm", "net9.0"]);
        (int verbExit, string verbUsage) = _Run(["build"]);
        (int valueExit, string valueUsage) = _Run(["collect", "--assets"]);

        await Assert.That(dupExit).IsEqualTo(2);
        await Assert.That(dupUsage).StartsWith("The option --tfm is given twice.");
        await Assert.That(verbExit).IsEqualTo(2);
        await Assert.That(verbUsage).StartsWith("The first argument must be 'collect'.");
        await Assert.That(valueExit).IsEqualTo(2);
        await Assert.That(valueUsage).StartsWith("The option --assets has no value.");
    }

    [Test]
    [Arguments("Microsoft.NETCore.App")]
    [Arguments("=10.0")]
    [Arguments("Microsoft.NETCore.App=")]
    public async Task AFrameworkWithoutEqualsIsUsage(string framework)
    {
        (int exit, string usage) = _Run([.. _All, "--framework", framework]);

        await Assert.That(exit).IsEqualTo(2);
        await Assert.That(usage).StartsWith("The framework '" + framework + "' is not <name>=<version>.");
    }

    [Test]
    [Arguments("application")]
    [Arguments("Asset")]
    public async Task AnUnknownKindIsUsage(string kind)
    {
        string[] args = [.. _All];
        args[Array.IndexOf(args, "--kind") + 1] = kind;

        (int exit, string usage) = _Run(args);

        await Assert.That(exit).IsEqualTo(2);
        await Assert.That(usage).StartsWith("Unknown kind '" + kind + "'");
    }
}
