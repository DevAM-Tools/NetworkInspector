// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.CLI.Tests;

/// <summary>Tests for <c>ni licenses</c> (notices text, summary, JSON, usage refusals, and missing embedded
/// inventory).</summary>
internal sealed class CliLicensesTests
{
    /// <summary>Assembly in the test closure that embeds a real <see cref="LicenseInventory.ResourceName"/>
    /// inventory.</summary>
    private static readonly System.Reflection.Assembly _LicensedAssembly = typeof(NetworkInspectorBuiltIns).Assembly;

    [Test]
    public async Task DefaultOutputPrintsFormattedThirdPartyNotices()
    {
        using StringWriter output = new();
        using StringWriter error = new();
        CliIo io = new(output, error);

        int exit = await CliEntry.RunAsync(["licenses"], io, CancellationToken.None, _LicensedAssembly);

        await Assert.That(exit).IsEqualTo((int)ExitCode.Success);
        await Assert.That(error.ToString()).IsEmpty();
        string text = output.ToString();
        await Assert.That(text).StartsWith("THIRD-PARTY SOFTWARE NOTICES AND LICENSES\n");
        await Assert.That(text).Contains("Inventory hash: sha256 ");
        await Assert.That(text).Contains("NetworkInspector.BuiltInPlugins");
        await Assert.That(text).Contains("Apache.Arrow");
    }

    [Test]
    public async Task SummaryOutputPrintsHashCountsAndComponents()
    {
        using StringWriter output = new();
        using StringWriter error = new();
        CliIo io = new(output, error);

        int exit = await CliEntry.RunAsync(["licenses", "--summary"], io, CancellationToken.None, _LicensedAssembly);

        await Assert.That(exit).IsEqualTo((int)ExitCode.Success);
        await Assert.That(error.ToString()).IsEmpty();
        string text = output.ToString();
        await Assert.That(text).Contains("Inventory hash: sha256 ");
        await Assert.That(text).Contains("Licenses:");
        await Assert.That(text).Contains("Components:");
        await Assert.That(text).Contains("Apache-2.0:");
    }

    [Test]
    public async Task JsonOutputRoundTripsThroughLicenseInventoryTryRead()
    {
        using StringWriter output = new();
        using StringWriter error = new();
        CliIo io = new(output, error);

        int exit = await CliEntry.RunAsync(["licenses", "--json"], io, CancellationToken.None, _LicensedAssembly);

        await Assert.That(exit).IsEqualTo((int)ExitCode.Success);
        await Assert.That(error.ToString()).IsEmpty();
        using MemoryStream stream = new(Encoding.UTF8.GetBytes(output.ToString()));
        bool ok = LicenseInventory.TryRead(stream, LicenseInventory.DefaultMaxInventoryBytes,
            out LicenseInventory? parsed, out string? problem);
        await Assert.That(ok).IsTrue().Because(problem ?? string.Empty);
        await Assert.That(parsed!.Entries.Count).IsGreaterThan(0);
    }

    [Test]
    [Arguments("--help")]
    [Arguments("-h")]
    public async Task HelpFlagPrintsUsageToErrorAndReturnsSuccess(string flag)
    {
        using StringWriter output = new();
        using StringWriter error = new();
        CliIo io = new(output, error);

        int exit = await CliEntry.RunAsync(["licenses", flag], io, CancellationToken.None, _LicensedAssembly);

        await Assert.That(exit).IsEqualTo((int)ExitCode.Success);
        await Assert.That(output.ToString()).IsEmpty();
        await Assert.That(error.ToString()).Contains("Usage: ni licenses [--summary | --json]");
    }

    [Test]
    public async Task RootHelpListsLicensesCommand()
    {
        using StringWriter output = new();
        using StringWriter error = new();
        CliIo io = new(output, error);

        int exit = await CliEntry.RunAsync(["--help"], io, CancellationToken.None);

        await Assert.That(exit).IsEqualTo((int)ExitCode.Success);
        await Assert.That(error.ToString()).Contains("licenses");
    }

    [Test]
    public async Task ConflictingFlagsUnknownOptionAndPositionalArgsReturnArgumentError()
    {
        using StringWriter conflictOut = new();
        using StringWriter conflictErr = new();
        int conflict = await CliEntry.RunAsync(["licenses", "--summary", "--json"], new CliIo(conflictOut, conflictErr),
            CancellationToken.None, _LicensedAssembly);

        using StringWriter unknownOut = new();
        using StringWriter unknownErr = new();
        int unknown = await CliEntry.RunAsync(["licenses", "--bogus"], new CliIo(unknownOut, unknownErr),
            CancellationToken.None, _LicensedAssembly);

        using StringWriter posOut = new();
        using StringWriter posErr = new();
        int positional = await CliEntry.RunAsync(["licenses", "extra"], new CliIo(posOut, posErr),
            CancellationToken.None, _LicensedAssembly);

        await Assert.That(conflict).IsEqualTo((int)ExitCode.ArgumentError);
        await Assert.That(conflictErr.ToString()).Contains("at most one of --summary or --json");
        await Assert.That(unknown).IsEqualTo((int)ExitCode.ArgumentError);
        await Assert.That(unknownErr.ToString()).Contains("Unknown option for licenses: --bogus");
        await Assert.That(positional).IsEqualTo((int)ExitCode.ArgumentError);
        await Assert.That(posErr.ToString()).Contains("takes no positional arguments");
    }

    [Test]
    public async Task MissingEmbeddedInventoryReturnsRuntimeError()
    {
        using StringWriter output = new();
        using StringWriter error = new();
        CliIo io = new(output, error);

        int exit = await CliEntry.RunAsync(["licenses"], io, CancellationToken.None, typeof(CliEntry).Assembly);

        await Assert.That(exit).IsEqualTo((int)ExitCode.RuntimeError);
        await Assert.That(output.ToString()).IsEmpty();
        await Assert.That(error.ToString()).Contains("has no embedded license inventory");
    }
}
