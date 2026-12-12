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

    [Test, Property("Card", "TEST-LICENSING-BUILD-CONFINEMENT")]
    public async Task CollidingOutputPathsAreRefusedAsUsageBeforeCollection()
    {
        DirectoryInfo folder = TestRunTemp.CreateFolder("lic-opts-");
        try
        {
            string existingInput = Path.Join(folder.FullName, "self.tsv");
            File.WriteAllText(existingInput, "original-bytes");

            // Output collides with --notices-out (via relative normalization).
            string[] outNoticesArgs = [.. _All];
            outNoticesArgs[Array.IndexOf(outNoticesArgs, "--out") + 1] = Path.Join(folder.FullName, "sub", "..", "same.out");
            outNoticesArgs[Array.IndexOf(outNoticesArgs, "--notices-out") + 1] = Path.Join(folder.FullName, "same.out");
            (int outNoticesExit, string outNoticesUsage) = _Run(outNoticesArgs);
            await Assert.That(outNoticesExit).IsEqualTo(2);
            await Assert.That(outNoticesUsage).Contains("--notices-out");
            await Assert.That(outNoticesUsage).Contains("--out");

            // Output collides with an existing input; original input bytes must remain untouched.
            string[] outInputArgs = [.. _All];
            outInputArgs[Array.IndexOf(outInputArgs, "--self") + 1] = existingInput;
            outInputArgs[Array.IndexOf(outInputArgs, "--out") + 1] = existingInput;
            (int outInputExit, string outInputUsage) = _Run(outInputArgs);
            await Assert.That(outInputExit).IsEqualTo(2);
            await Assert.That(outInputUsage).Contains("--out");
            await Assert.That(outInputUsage).Contains("--self");
            await Assert.That(File.ReadAllText(existingInput)).IsEqualTo("original-bytes");
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
