// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing.Tests;

/// <summary>The inventory of the real sample application: built by the build package from what the build resolved,
/// offline.</summary>
/// <remarks>Release gate: it runs an MSBuild of the sample with its referenced projects; never in the default run. Only
/// the restore
/// may use the network; the build runs with <c>--no-restore</c>, so the inventory is determined without any
/// feed.</remarks>
[Explicit]
[Property("Gate", "release")]
[NotInParallel("license-fixture-builds")]
internal sealed class SampleInventoryTests
{
    /// <summary>Runs <c>dotnet</c> with arguments in the repository root and returns its exit code and
    /// output.</summary>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <param name="arguments">The arguments, one per entry (no shell).</param>
    /// <returns>The exit code and the output.</returns>
    private static async Task<FixtureBuildResult> _DotnetAsync(CancellationToken cancellationToken,
        params string[] arguments)
    {
        System.Diagnostics.ProcessStartInfo start = new("dotnet")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = FixtureBuild.RepositoryRoot,
        };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        // The child loses the MSBuild variables of the test host, so it runs a clean SDK build.
        _ = start.Environment.Remove("MSBuildSDKsPath");
        _ = start.Environment.Remove("MSBUILD_EXE_PATH");
        _ = start.Environment.Remove("MSBuildExtensionsPath");
        using System.Diagnostics.Process process = System.Diagnostics.Process.Start(start)
            ?? throw new InvalidOperationException("dotnet did not start.");
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));

        // Both streams are read at once, so a full pipe never blocks the child.
        Task<string> output = process.StandardOutput.ReadToEndAsync(timeout.Token);
        Task<string> error = process.StandardError.ReadToEndAsync(timeout.Token);
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }

        return new FixtureBuildResult(process.ExitCode, string.Concat(await output, await error));
    }

    [Test, Property("Card", "TEST-LICENSE-BUILD-INVENTORY")]
    [Category("Slow")]
    public async Task SampleInventoryListsShippedPackagesOnly(CancellationToken cancellationToken)
    {
        string project = Path.Join(FixtureBuild.RepositoryRoot, "samples", "Sample.Application", "Sample.Application.csproj");
        FixtureBuildResult restore = await _DotnetAsync(cancellationToken, "restore", project, "-nologo", "--disable-build-servers");
        FixtureBuildResult build = await _DotnetAsync(cancellationToken, "build", project, "-c", "Release", "--no-restore", "-nologo",
            "--disable-build-servers");
        string path = Path.Join(FixtureBuild.RepositoryRoot, "samples", "Sample.Application", "obj", "Release", "net10.0", LicenseInventory.ResourceName);
        LicenseInventory? inventory = null;
        string? problem = null;
        await using (FileStream stream = File.OpenRead(path))
        {
            _ = LicenseInventory.TryRead(stream, 16L << 20, out inventory, out problem);
        }

        await Assert.That(restore.ExitCode).IsEqualTo(0).Because(restore.Output);
        await Assert.That(build.ExitCode).IsEqualTo(0).Because(build.Output);
        await Assert.That(inventory).IsNotNull().Because(problem ?? "");
        Dictionary<string, LicenseEntry> byName = inventory!.Entries.ToDictionary(static entry => entry.Name,
            StringComparer.Ordinal);

        // Shipped packages, one transitive, the runtime, the bundled font and icons: each with license, holder, and
        // text.
        foreach (string name in (string[])["Avalonia", "SkiaSharp", "Microsoft.NETCore.App", "JetBrains Mono", "Lucide"])
        {
            await Assert.That(byName.ContainsKey(name)).IsTrue().Because(name);
            LicenseEntry entry = byName[name];
            await Assert.That(entry.License).IsNotEmpty().Because(name);
            await Assert.That(entry.Holder).IsNotEmpty().Because(name);
            await Assert.That(entry.Text).IsNotEmpty().Because(name);
        }

        await Assert.That(byName["Microsoft.NETCore.App"].Holder).Contains(".NET Foundation and Contributors");

        // Build-only and test-only packages do not ship, so they are not listed.
        await Assert.That(byName.Keys.Any(static name => name.StartsWith("TUnit", StringComparison.Ordinal))).IsFalse();
        await Assert.That(byName.Keys.Any(static name => name.Contains("CSharpStyleChecker", StringComparison.Ordinal))).IsFalse();
    }
}
