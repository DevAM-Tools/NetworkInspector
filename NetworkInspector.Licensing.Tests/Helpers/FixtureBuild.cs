// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing.Tests.Helpers;

/// <summary>The outcome of one fixture build.</summary>
/// <param name="ExitCode">The exit code of <c>dotnet build</c>.</param>
/// <param name="Output">Standard output and standard error.</param>
internal sealed record FixtureBuildResult(int ExitCode, string Output);

/// <summary>Builds a fixture project with <c>dotnet build</c> in a child process. Stateless; thread-safe.</summary>
internal static class FixtureBuild
{
    /// <summary>The repository root: the first parent of the test binaries that holds
    /// <c>NetworkInspector.slnx</c>.</summary>
    internal static string RepositoryRoot { get; } = _FindRoot();

    /// <summary>Builds a fixture in Release with its outputs under <paramref name="outputRoot"/>.</summary>
    /// <param name="fixture">The fixture folder and project name.</param>
    /// <param name="outputRoot">The folder of obj, bin, and packages.</param>
    /// <param name="feed">The private package feed (restore offline from it into a private package folder), or
    /// <see langword="null"/>.</param>
    /// <param name="properties">More <c>-p:</c> properties.</param>
    /// <param name="cancellationToken">Cancels the build.</param>
    /// <returns>The exit code and the output.</returns>
    /// <remarks>Security: one argument per <c>ArgumentList.Add</c>, no shell. The child loses the MSBuild variables of
    /// the test
    /// host, so it runs a clean SDK build. The build is ended after 5 minutes.</remarks>
    internal static async Task<FixtureBuildResult> RunAsync(string fixture, string outputRoot, string? feed,
        IReadOnlyDictionary<string, string> properties, CancellationToken cancellationToken)
    {
        string root = outputRoot.TrimEnd('\\', '/') + "/";
        System.Diagnostics.ProcessStartInfo start = new("dotnet")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.ArgumentList.Add("build");
        start.ArgumentList.Add(Path.Join(RepositoryRoot, "NetworkInspector.Licensing.Tests", "Fixtures", fixture, fixture + ".csproj"));
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add("Release");
        start.ArgumentList.Add("--disable-build-servers");
        start.ArgumentList.Add("-nologo");
        start.ArgumentList.Add("-p:NiFixtureOutputRoot=" + root);
        if (feed is not null)
        {
            start.ArgumentList.Add("-p:RestoreSources=" + feed);
            start.ArgumentList.Add("-p:RestorePackagesPath=" + root + "packages/");
        }

        foreach (KeyValuePair<string, string> property in properties)
        {
            start.ArgumentList.Add("-p:" + property.Key + "=" + property.Value);
        }

        _ = start.Environment.Remove("MSBuildSDKsPath");
        _ = start.Environment.Remove("MSBUILD_EXE_PATH");
        _ = start.Environment.Remove("MSBuildExtensionsPath");

        using System.Diagnostics.Process process = System.Diagnostics.Process.Start(start)
            ?? throw new InvalidOperationException("dotnet build did not start.");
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

    /// <summary>Finds the repository root above the test binaries.</summary>
    /// <returns>The root folder.</returns>
    private static string _FindRoot()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Join(folder.FullName, "NetworkInspector.slnx")))
        {
            folder = folder.Parent;
        }

        return folder?.FullName
            ?? throw new InvalidOperationException("The repository root was not found.");
    }
}
