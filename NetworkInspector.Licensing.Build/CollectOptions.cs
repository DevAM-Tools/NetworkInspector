// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing.Build;

/// <summary>A shared framework that the application runs on, for its <see cref="LicenseEntryKind.Runtime"/>
/// entry.</summary>
/// <param name="Name">The framework name, for example <c>Microsoft.NETCore.App</c>.</param>
/// <param name="Version">The framework band, for example <c>10.0</c>.</param>
internal readonly record struct RuntimeFramework(string Name, string Version);

/// <summary>The command line of the tool, as the build targets pass it. Immutable.</summary>
/// <param name="AssetsFile">The project's <c>project.assets.json</c>.</param>
/// <param name="TargetFramework">The target framework key, for example <c>net10.0</c>.</param>
/// <param name="RuntimeIdentifier">The runtime identifier, or <see langword="null"/>.</param>
/// <param name="PackagesRoot">The first package folder.</param>
/// <param name="Kind">The kind of the self entry: Application, Plugin, or Component.</param>
/// <param name="SelfFactsFile">The TSV file with the project's own facts.</param>
/// <param name="ProjectFactsFile">The TSV file with the facts of the referenced projects.</param>
/// <param name="AssetsListFile">The TSV file of declared assets, or <see langword="null"/>.</param>
/// <param name="OverridesFile">The override file (it may not exist), or <see langword="null"/>.</param>
/// <param name="TextsFolder">The folder of the standard license texts.</param>
/// <param name="Frameworks">The shared frameworks of the runtime entries.</param>
/// <param name="OutputFile">The inventory to write.</param>
/// <param name="PackageInputsFile">Optional MSBuild dependency list of the package files read.</param>
/// <param name="NoticesOutputFile">Optional path to write the rendered <c>THIRD-PARTY-NOTICES.txt</c> document.</param>
/// <remarks>
/// Sync: the Exec command line of build/NetworkInspector.Licensing.Build.targets (NiCollectLicenses).
/// </remarks>
internal sealed record CollectOptions(string AssetsFile, string TargetFramework, string? RuntimeIdentifier,
    string PackagesRoot,
    LicenseEntryKind Kind, string SelfFactsFile, string ProjectFactsFile, string? AssetsListFile, string? OverridesFile,
    string TextsFolder, IReadOnlyList<RuntimeFramework> Frameworks, string OutputFile, string? PackageInputsFile = null,
    string? NoticesOutputFile = null)
{
    /// <summary>The usage text that follows every problem.</summary>
    private const string _Usage =
        "Usage: dotnet exec NetworkInspector.Licensing.Build.dll collect --assets <project.assets.json> --tfm <tfm> [--rid <rid>]\n"
        + "  --packages <folder> --kind Application|Plugin|Component --self <file> --projects <file> [--assets-list <file>]\n"
        + "  [--overrides <file>] [--package-inputs <file>] [--notices-out <file>] --texts <folder> [--framework <name>=<version>]... --out <json>";

    /// <summary>The options that take one value and may appear once.</summary>
    private static readonly string[] _Single =
        ["--assets", "--tfm", "--rid", "--packages", "--kind", "--self", "--projects", "--assets-list", "--overrides", "--texts", "--out", "--package-inputs", "--notices-out"];

    /// <summary>The options that must appear.</summary>
    private static readonly string[] _Required = ["--assets", "--tfm", "--packages", "--kind", "--self", "--projects", "--texts", "--out"];

    /// <summary>Parses the command line: <c>collect</c>, then <c>--name value</c> pairs.</summary>
    /// <param name="args">The arguments.</param>
    /// <param name="options">The options when the method returns <see langword="true"/>.</param>
    /// <param name="usage"><c>{problem}</c>, a line end, and the usage text when it returns
    /// <see langword="false"/>.</param>
    /// <returns><see langword="true"/> for a complete, valid command line.</returns>
    internal static bool TryParse(string[] args, [NotNullWhen(true)] out CollectOptions? options, [NotNullWhen(
        false)] out string? usage)
    {
        options = null;
        string? problem = _TryCollect(args, out Dictionary<string, string> values,
            out List<RuntimeFramework> frameworks);
        if (problem is null)
        {
            problem = _CheckRequired(values);
        }

        LicenseEntryKind kind = LicenseEntryKind.Component;
        if (problem is null && !_TryKind(values["--kind"], out kind))
        {
            problem = string.Concat("Unknown kind '", values["--kind"], "'; use Application, Plugin, or Component.");
        }

        if (problem is null)
        {
            problem = _CheckPathCollisions(values);
        }

        if (problem is not null)
        {
            usage = string.Concat(problem, Environment.NewLine, _Usage);
            return false;
        }

        options = new CollectOptions(values["--assets"], values["--tfm"], values.GetValueOrDefault("--rid"), values["--packages"], kind,
            values["--self"], values["--projects"], values.GetValueOrDefault("--assets-list"), values.GetValueOrDefault("--overrides"),
            values["--texts"], frameworks, values["--out"], values.GetValueOrDefault("--package-inputs"),
            values.GetValueOrDefault("--notices-out"));
        usage = null;
        return true;
    }

    /// <summary>Reads the verb and the option pairs.</summary>
    /// <param name="args">The arguments.</param>
    /// <param name="values">The single options by name.</param>
    /// <param name="frameworks">The repeated <c>--framework</c> values.</param>
    /// <returns>The problem, or <see langword="null"/>.</returns>
    private static string? _TryCollect(string[] args, out Dictionary<string, string> values,
        out List<RuntimeFramework> frameworks)
    {
        values = new Dictionary<string, string>(StringComparer.Ordinal);
        frameworks = [];
        if (args.Length == 0 || args[0] != "collect")
        {
            return "The first argument must be 'collect'.";
        }

        for (int index = 1; index < args.Length; index += 2)
        {
            string name = args[index];
            if (index + 1 >= args.Length)
            {
                return string.Concat("The option ", name, " has no value.");
            }

            string value = args[index + 1];
            if (name == "--framework")
            {
                int equals = value.IndexOf('=', StringComparison.Ordinal);
                if (equals <= 0 || equals == value.Length - 1)
                {
                    return string.Concat("The framework '", value, "' is not <name>=<version>.");
                }

                frameworks.Add(new RuntimeFramework(value[..equals], value[(equals + 1)..]));
                continue;
            }

            if (Array.IndexOf(_Single, name) < 0)
            {
                return string.Concat("Unknown option ", name, ".");
            }

            if (!values.TryAdd(name, value))
            {
                return string.Concat("The option ", name, " is given twice.");
            }
        }

        return null;
    }

    /// <summary>The first required option that is missing.</summary>
    /// <param name="values">The options read.</param>
    /// <returns>The problem, or <see langword="null"/>.</returns>
    private static string? _CheckRequired(Dictionary<string, string> values)
    {
        foreach (string name in _Required)
        {
            if (!values.ContainsKey(name))
            {
                return string.Concat("The option ", name, " is required.");
            }
        }

        return null;
    }

    /// <summary>Verifies that no output path collides with an input file or with another output path.</summary>
    /// <param name="values">The parsed option values.</param>
    /// <returns>The collision or invalid-path problem, or <see langword="null"/> when distinct.</returns>
    private static string? _CheckPathCollisions(Dictionary<string, string> values)
    {
        StringComparer comparer = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? StringComparer.OrdinalIgnoreCase
            : StringComparer.Ordinal;
        Dictionary<string, string> seen = new(comparer);

        foreach (string inputOption in new[] { "--assets", "--self", "--projects", "--assets-list", "--overrides" })
        {
            if (!values.TryGetValue(inputOption, out string? raw))
            {
                continue;
            }

            if (!_TryCanonicalPath(raw, out string canonical, out string? error))
            {
                return string.Concat("The option ", inputOption, " has an invalid path: ", error);
            }

            // Read-only inputs may legitimately alias each other; keep the first name for conflict diagnostics.
            seen.TryAdd(canonical, inputOption);
        }

        foreach (string outputOption in new[] { "--out", "--notices-out", "--package-inputs" })
        {
            if (!values.TryGetValue(outputOption, out string? raw))
            {
                continue;
            }

            if (!_TryCanonicalPath(raw, out string canonical, out string? error))
            {
                return string.Concat("The option ", outputOption, " has an invalid path: ", error);
            }

            if (seen.TryGetValue(canonical, out string? existing))
            {
                return string.Concat(outputOption, " collides with ", existing, ".");
            }

            seen.Add(canonical, outputOption);
        }

        return null;
    }

    /// <summary>Normalizes a path and resolves an existing leaf symbolic link so aliased files are detected.</summary>
    /// <param name="raw">The raw option path.</param>
    /// <param name="canonical">The normalized full path when valid.</param>
    /// <param name="error">Reason when invalid.</param>
    /// <returns><see langword="true"/> when <paramref name="raw"/> is a valid path.</returns>
    private static bool _TryCanonicalPath(string raw, out string canonical, [NotNullWhen(false)] out string? error)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            canonical = string.Empty;
            error = "path is empty.";
            return false;
        }

        try
        {
            string full = Path.GetFullPath(raw);
            if (File.Exists(full))
            {
                FileSystemInfo? target = File.ResolveLinkTarget(full, returnFinalTarget: true);
                if (target is not null)
                {
                    full = Path.GetFullPath(target.FullName);
                }
            }

            canonical = full;
            error = null;
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException
            or NotSupportedException
            or PathTooLongException
            or IOException
            or UnauthorizedAccessException)
        {
            canonical = string.Empty;
            error = ex.Message;
            return false;
        }
    }

    /// <summary>The kind of the self entry (ordinal).</summary>
    /// <param name="text">The value of <c>--kind</c>.</param>
    /// <param name="kind">The kind.</param>
    /// <returns><see langword="true"/> for Application, Plugin, or Component.</returns>
    private static bool _TryKind(string text, out LicenseEntryKind kind)
    {
        kind = text switch
        {
            "Application" => LicenseEntryKind.Application,
            "Plugin" => LicenseEntryKind.Plugin,
            "Component" => LicenseEntryKind.Component,
            _ => LicenseEntryKind.Asset,
        };
        return kind != LicenseEntryKind.Asset;
    }
}
