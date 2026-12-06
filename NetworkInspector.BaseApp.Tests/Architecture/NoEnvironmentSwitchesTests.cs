// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Architecture;

/// <summary>The base packages and the sample read no environment variable: their behavior never depends on the
/// environment of the
/// process (owner rule: a switch in the environment is a security and predictability risk).</summary>
public sealed class NoEnvironmentSwitchesTests
{
    /// <summary>The production folders below the repository root.</summary>
    private static readonly string[] _Folders =
        ["NetworkInspector.BaseApp", "NetworkInspector.BaseApp.Core", "NetworkInspector.BaseApp.Desktop", Path.Combine("samples", "Sample.Application")];

    /// <summary>Calls that read a variable's value.</summary>
    private static readonly string[] _Reads = ["GetEnvironmentVariable(", "ExpandEnvironmentVariables("];

    /// <summary>The one file that may list the variables: it removes the engine overrides and reads no value.</summary>
    private const string _Remover = "AvaloniaDesktopPlatform.cs";

    [Test, Property("Card", "TEST-BASE-NO-ENV-SWITCHES")]
    public async Task ProductionSourcesReadNoEnvironmentVariable()
    {
        List<string> found = [];
        string root = _RepositoryRoot();
        foreach (string folder in _Folders)
        {
            foreach (string file in Directory.EnumerateFiles(Path.Combine(root, folder), "*.*", SearchOption
                .AllDirectories))
            {
                if (!_IsSource(file) || _IsBuildOutput(root, file))
                {
                    continue;
                }

                int number = 0;
                foreach (string line in File.ReadLines(file))
                {
                    number++;
                    bool read = _Reads.Any(call => line.Contains(call, StringComparison.Ordinal));
                    bool listing = line.Contains("GetEnvironmentVariables(", StringComparison.Ordinal) && Path.GetFileName(file) != _Remover;
                    if (read || listing)
                    {
                        found.Add(Invariant($"{Path.GetRelativePath(root, file)}:{number}"));
                    }
                }
            }
        }

        await Assert.That(found).IsEmpty().Because(string.Join(", ", found));
    }

    /// <summary>Whether the file is C# or Razor source.</summary>
    /// <param name="file">The path.</param>
    /// <returns>Whether to scan it.</returns>
    private static bool _IsSource(string file) =>
        file.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".razor", StringComparison.OrdinalIgnoreCase);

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
