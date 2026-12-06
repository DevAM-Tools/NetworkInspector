// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Helpers;

/// <summary>A fresh temporary folder that is deleted on dispose (a file still held by an ending process leaves it in
/// place).</summary>
/// <remarks>Not thread-safe; one per test.</remarks>
internal sealed class TempFolder : IDisposable
{
    /// <summary>The folder.</summary>
    public string Path { get; } = TestRunTemp.CreateFolder("ni-test-").FullName;

    /// <summary>A path below the folder.</summary>
    /// <param name="parts">The relative parts.</param>
    /// <returns>The combined path.</returns>
    public string Combine(params string[] parts) => System.IO.Path.Combine([Path, .. parts]);

    /// <summary>Every file below the folder with its bytes, for before-and-after comparisons.</summary>
    /// <param name="folder">The folder to read.</param>
    /// <returns>Relative path to content, ordinal order.</returns>
    public static SortedDictionary<string, string> Snapshot(string folder)
    {
        SortedDictionary<string, string> files = new(StringComparer.Ordinal);
        if (!Directory.Exists(folder))
        {
            return files;
        }

        foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            files[System.IO.Path.GetRelativePath(folder, file)] = Convert.ToBase64String(File.ReadAllBytes(file));
        }

        return files;
    }

    /// <summary>Deletes the folder.</summary>
    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
            // A file still held by an ending process: the temporary folder stays.
        }
    }
}
