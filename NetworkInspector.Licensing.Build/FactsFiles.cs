// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing.Build;

/// <summary>The license facts of one project as the targets wrote them; an empty string is an unknown fact.</summary>
/// <param name="Path">The full path of the project file.</param>
/// <param name="Name">PackageId.</param>
/// <param name="Version">PackageVersion.</param>
/// <param name="License">PackageLicenseExpression.</param>
/// <param name="LicenseFile">PackageLicenseFile as a full path.</param>
/// <param name="Holder">Copyright, else an explicitly stated Company or Authors.</param>
/// <param name="Link">PackageProjectUrl.</param>
internal sealed record ProjectFacts(string Path, string Name, string Version, string License, string LicenseFile,
    string Holder, string Link);

/// <summary>One declared asset (<c>NiLicenseAsset</c>); an empty string is an unknown fact.</summary>
/// <param name="TextFile">The full path of the license text file.</param>
/// <param name="Name">The asset name.</param>
/// <param name="Version">The asset version.</param>
/// <param name="License">The license expression.</param>
/// <param name="Holder">The holder line.</param>
/// <param name="Link">The link.</param>
internal sealed record AssetFacts(string TextFile, string Name, string Version, string License, string Holder,
    string Link);

/// <summary>The content of a facts file: the self or project lines, and the shared and ignored references.</summary>
/// <param name="Facts">The <c>self</c> or <c>project</c> lines in file order.</param>
/// <param name="Shared">Full paths of references with <c>Private="false"</c> (provided by the host).</param>
/// <param name="Ignored">Full paths of references that ship nothing.</param>
internal sealed record FactsFileContent(IReadOnlyList<ProjectFacts> Facts, IReadOnlyList<string> Shared,
    IReadOnlyList<string> Ignored);

/// <summary>Reads the TSV files that the build targets write. Stateless; thread-safe.</summary>
/// <remarks>
/// The files are this build's own output (not external input), so their size is not bounded here.
/// Sync: the column order of build/NetworkInspector.Licensing.Build.targets (_NiCollectLicenseInputs) and
/// build/NetworkInspector.Licensing.Build.Facts.targets.
/// </remarks>
internal static class FactsFiles
{
    /// <summary>The header of a facts file.</summary>
    private const string _FactsHeader = "#ni-license-facts 1";

    /// <summary>The header of an assets file.</summary>
    private const string _AssetsHeader = "#ni-license-assets 1";

    /// <summary>Reads a self or projects facts file.</summary>
    /// <param name="path">The file.</param>
    /// <param name="content">The lines when the method returns <see langword="true"/>.</param>
    /// <param name="problem"><c>{file} line {n}: {problem}</c> or <c>{file}: {problem}</c> when it returns
    /// <see langword="false"/>.</param>
    /// <returns><see langword="true"/> for a well-formed file.</returns>
    internal static bool TryReadFacts(string path, [NotNullWhen(true)] out FactsFileContent? content, [NotNullWhen(
        false)] out string? problem)
    {
        content = null;
        if (!_TryReadLines(path, _FactsHeader, out List<string>? lines, out problem))
        {
            return false;
        }

        List<ProjectFacts> facts = [];
        List<string> shared = [];
        List<string> ignored = [];
        for (int index = 1; index < lines.Count; index++)
        {
            string[] columns = lines[index].Split('\t');
            string kind = columns[0];
            int expected = kind is "self" or "project"
                ? 8
                : kind is "shared" or "ignore"
                    ? 2
                    : -1;
            if (expected < 0)
            {
                problem = string.Create(CultureInfo.InvariantCulture, $"{path} line {index + 1}: unknown line kind '{kind}'.");
                return false;
            }

            if (columns.Length != expected)
            {
                problem = string.Create(
                    CultureInfo.InvariantCulture, $"{path} line {index + 1}: {columns.Length} columns, '{kind}' has {expected}.");
                return false;
            }

            if (expected == 8)
            {
                facts.Add(new ProjectFacts(columns[1], columns[2], columns[3], columns[4], columns[5], columns[6],
                    columns[7]));
            }
            else if (kind == "shared")
            {
                shared.Add(columns[1]);
            }
            else
            {
                ignored.Add(columns[1]);
            }
        }

        content = new FactsFileContent(facts, shared, ignored);
        return true;
    }

    /// <summary>Reads an assets list file.</summary>
    /// <param name="path">The file.</param>
    /// <param name="assets">The assets when the method returns <see langword="true"/>.</param>
    /// <param name="problem">As <see cref="TryReadFacts"/>.</param>
    /// <returns><see langword="true"/> for a well-formed file.</returns>
    internal static bool TryReadAssets(string path, [NotNullWhen(true)] out IReadOnlyList<AssetFacts>? assets,
        [NotNullWhen(false)] out string? problem)
    {
        assets = null;
        if (!_TryReadLines(path, _AssetsHeader, out List<string>? lines, out problem))
        {
            return false;
        }

        List<AssetFacts> list = [];
        for (int index = 1; index < lines.Count; index++)
        {
            string[] columns = lines[index].Split('\t');
            if (columns[0] != "asset")
            {
                problem = string.Create(CultureInfo.InvariantCulture, $"{path} line {index + 1}: unknown line kind '{columns[0]}'.");
                return false;
            }

            if (columns.Length != 7)
            {
                problem = string.Create(CultureInfo.InvariantCulture, $"{path} line {index + 1}: {columns.Length} columns, 'asset' has 7.");
                return false;
            }

            list.Add(new AssetFacts(columns[1], columns[2], columns[3], columns[4], columns[5], columns[6]));
        }

        assets = list;
        return true;
    }

    /// <summary>Reads the non-empty lines of a file and checks its header.</summary>
    /// <param name="path">The file.</param>
    /// <param name="header">The expected first line.</param>
    /// <param name="lines">The lines, header first.</param>
    /// <param name="problem">The problem.</param>
    /// <returns><see langword="true"/> when the file exists and starts with the header.</returns>
    private static bool _TryReadLines(string path, string header, [NotNullWhen(true)] out List<string>? lines,
        [NotNullWhen(false)] out string? problem)
    {
        lines = null;
        if (!File.Exists(path))
        {
            problem = string.Concat(path, ": the file was not found.");
            return false;
        }

        List<string> read = [];
        using (StreamReader reader = new(path, Encoding.UTF8))
        {
            while (reader.ReadLine() is string line)
            {
                if (line.Length > 0)
                {
                    read.Add(line);
                }
            }
        }

        if (read.Count == 0 || read[0] != header)
        {
            problem = string.Concat(path, " line 1: the header is not '", header, "'.");
            return false;
        }

        lines = read;
        problem = null;
        return true;
    }
}
