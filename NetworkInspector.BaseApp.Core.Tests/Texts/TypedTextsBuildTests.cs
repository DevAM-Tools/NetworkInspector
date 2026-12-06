// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Texts;

/// <summary>Typed texts are checked by the compiler: a missing member or a wrong override fails the build.</summary>
/// <remarks>Release gate: builds the project; never in the default run (a build there took the person's processors and
/// memory).</remarks>
[Explicit]
[Property("Gate", "release")]
[Category("Slow")] // Slow by design: three builds of a fixture project with dotnet build.
[NotInParallel] // Three builds of the core project at once would compete for the processors.
internal sealed class TypedTextsBuildTests
{
    /// <summary>Builds the fixture with one symbol into its own artifacts folder.</summary>
    /// <param name="artifacts">The artifacts folder.</param>
    /// <param name="symbol">The symbol for DefineConstants, or null for none.</param>
    /// <returns>The exit code and the build output.</returns>
    private static async Task<(int Exit, string Output)> _BuildAsync(string artifacts, string? symbol)
    {
        string fixture = Path.Combine(RepositoryPaths.Root, "NetworkInspector.BaseApp.Core.Tests", "Fixtures", "TypedTexts", "TypedTexts.csproj");
        // The SDK on PATH; no build server stays behind after the gate.
        ProcessStartInfo start = new("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (string argument in new[] { "build", fixture, "-c", "Release", "--artifacts-path", artifacts, "-nologo", "--disable-build-servers" })
        {
            start.ArgumentList.Add(argument);
        }

        if (symbol is not null)
        {
            start.ArgumentList.Add("-p:DefineConstants=" + symbol);
        }

        using Process process = Process.Start(start) ?? throw new InvalidOperationException("dotnet did not start.");
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        using CancellationTokenSource timeout = new(TimeSpan.FromMinutes(10));
        await process.WaitForExitAsync(timeout.Token);
        return (process.ExitCode, await output + await error);
    }

    [Test, Property("Card", "TEST-I18N-TYPED-TEXTS")]
    public async Task MissingMemberAndWrongOverrideFailTheBuild()
    {
        using TempFolder folder = new();

        (int plainExit, string plainOutput) = await _BuildAsync(folder.Combine("plain"), null);
        (int missingExit, string missingOutput) = await _BuildAsync(folder.Combine("missing"), "MISSING_MEMBER");
        (int wrongExit, string wrongOutput) = await _BuildAsync(folder.Combine("wrong"), "WRONG_OVERRIDE");

        await Assert.That(plainExit).IsEqualTo(0).Because(plainOutput);
        await Assert.That(missingExit).IsNotEqualTo(0);
        await Assert.That(missingOutput.Split('\n').Any(static line => line.Contains("CS1061", StringComparison.Ordinal)
            && line.Contains("CounterTitle", StringComparison.Ordinal))).IsTrue();
        await Assert.That(wrongExit).IsNotEqualTo(0);
        await Assert.That(wrongOutput).Contains("CS0115");
    }
}
