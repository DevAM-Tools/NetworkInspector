// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.TestRun;

/// <summary>The test code of the repository keeps the rules of a neutral run that no guard sees: temporary folders only
/// through
/// <see cref="TestRunTemp"/>, no environment variable read or set, and no live capture on real host network
/// interfaces.</summary>
/// <remarks>
/// Sync: custom_instructions.md § Test runs, § Host network privacy; README.md § Build From Source;
/// NetworkInspector.Testing.TestRun/TestRunTemp.cs.
/// </remarks>
public sealed class TestCodeHygieneTests
{
    /// <summary>Calls that create or name a folder in the system's temporary folder; <see cref="TestRunTemp"/> replaces
    /// them.</summary>
    private static readonly string[] _TempCalls = ["CreateTempSubdirectory(", "GetTempPath()", "GetTempFileName()"];

    /// <summary>Calls that read or set an environment variable of the test process.</summary>
    private static readonly string[] _EnvironmentCalls = ["GetEnvironmentVariable(", "SetEnvironmentVariable(", "ExpandEnvironmentVariables("];

    /// <summary>
    /// Calls that touch real host OS network capture drivers (<c>Npcap</c> / <c>libpcap</c>); tests must use in-memory
    /// <c>IPcapNative</c> fakes.
    /// </summary>
    private static readonly string[] _LiveHostCaptureCalls =
    [
        "LiveSource.TryOpen(",
        "LiveSource.TryListInterfaces(",
        "LiveSource.IsAvailable(",
        "LibPcapNative.Instance",
    ];

    /// <summary>The files that may name environment calls: this file and the production scan hold them as text, and the
    /// bridge
    /// tests set the engine overrides to prove that the desktop removes them.</summary>
    private static readonly string[] _EnvironmentExempt = ["TestCodeHygieneTests.cs", "NoEnvironmentSwitchesTests.cs", "BridgeTests.cs"];

    [Test, Property("Card", "TEST-BASE-TEST-RUN-REPEATABLE")]
    public async Task TestCodeCreatesTemporaryFoldersOnlyThroughTheRunFolder()
    {
        List<string> found = _Find(static folder => _IsTestProject(folder), _TempCalls, ["TestCodeHygieneTests.cs"]);

        await Assert.That(found).IsEmpty().Because(string.Join(", ", found));
    }

    [Test]
    public async Task TestCodeReadsAndSetsNoEnvironmentVariable()
    {
        List<string> found = _Find(static folder => _IsTestProject(folder) || folder.StartsWith("NetworkInspector.Testing.", StringComparison
            .Ordinal),
            _EnvironmentCalls, _EnvironmentExempt);

        await Assert.That(found).IsEmpty().Because(string.Join(", ", found));
    }

    [Test]
    public async Task TestCodeNeverCapturesRealHostNetworkTraffic()
    {
        List<string> found = _Find(
            static folder => _IsTestProject(folder) || folder.StartsWith("NetworkInspector.Testing.", StringComparison.Ordinal),
            _LiveHostCaptureCalls,
            ["TestCodeHygieneTests.cs"]);

        await Assert.That(found).IsEmpty().Because(string.Join(", ", found));
    }

    /// <summary>Whether a folder below the root is a test project.</summary>
    /// <param name="folder">The folder name.</param>
    /// <returns>True for <c>*.Tests</c>, <c>*.Tests.*</c>, and <c>*.UiTest</c>.</returns>
    private static bool _IsTestProject(string folder) =>
        folder.EndsWith(".Tests", StringComparison.Ordinal) || folder.Contains(".Tests.", StringComparison.Ordinal)
        || folder.EndsWith(".UiTest", StringComparison.Ordinal);

    /// <summary>Finds the source lines with one of <paramref name="calls"/> in the selected top-level
    /// folders.</summary>
    /// <param name="select">Selects a top-level folder by name.</param>
    /// <param name="calls">The texts to find.</param>
    /// <param name="exempt">File names that are not scanned.</param>
    /// <returns><c>path:line</c> per hit.</returns>
    private static List<string> _Find(Func<string, bool> select, string[] calls, string[] exempt)
    {
        List<string> found = [];
        string root = _RepositoryRoot();
        foreach (string folder in Directory.EnumerateDirectories(root).Where(folder => select(Path.GetFileName(
            folder))))
        {
            foreach (string file in Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))
            {
                if (_IsBuildOutput(root, file) || exempt.Contains(Path.GetFileName(file), StringComparer.Ordinal))
                {
                    continue;
                }

                int number = 0;
                foreach (string line in File.ReadLines(file))
                {
                    number++;
                    if (calls.Any(call => line.Contains(call, StringComparison.Ordinal)))
                    {
                        found.Add(Invariant($"{Path.GetRelativePath(root, file)}:{number}"));
                    }
                }
            }
        }

        return found;
    }

    /// <summary>Whether the file lies below a <c>bin</c> or <c>obj</c> folder (generated, not source).</summary>
    /// <param name="root">The repository root.</param>
    /// <param name="file">The path.</param>
    /// <returns>Whether it is build output.</returns>
    private static bool _IsBuildOutput(string root, string file)
    {
        string[] parts = Path.GetRelativePath(root, file).Split(Path.DirectorySeparatorChar, Path
            .AltDirectorySeparatorChar);
        return parts.Contains("bin", StringComparer.OrdinalIgnoreCase) || parts.Contains("obj", StringComparer
            .OrdinalIgnoreCase);
    }

    /// <summary>The first parent of the test binaries that holds <c>NetworkInspector.slnx</c>.</summary>
    /// <returns>The root folder.</returns>
    /// <exception cref="InvalidOperationException">No such folder.</exception>
    private static string _RepositoryRoot()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "NetworkInspector.slnx")))
        {
            folder = folder.Parent;
        }

        return folder?.FullName
            ?? throw new InvalidOperationException("The repository root was not found.");
    }
}
