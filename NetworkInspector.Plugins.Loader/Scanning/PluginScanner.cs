// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Loader;

/// <summary>
/// The metadata scan: one row per built-in, missing path, and entry type, in load order; no plugin code runs. Not
/// re-entrant per
/// instance (one call at a time); the parallel inspection shares nothing but the result array (an own slot per worker).
/// </summary>
/// <remarks>Architecture: the flow is built-ins, candidates, cache, inspection, kinds, rules, rows (numbers in the
/// body).</remarks>
internal sealed class PluginScanner
{
    #region Configuration

    /// <summary>The scan cache.</summary>
    private readonly ScanCache _Cache;

    /// <summary>The kinds of the application.</summary>
    private readonly KindMatcher _Matcher;

    /// <summary>The live holder of <c>plugins.metadataSize</c>.</summary>
    private readonly Limit _MetadataSize;

    /// <summary>The hit sentences.</summary>
    private readonly PluginLimitTexts _Texts;

    /// <summary>The application's version, against which host requirements are checked.</summary>
    private readonly SemanticVersion _HostVersion;

    /// <summary>The application's UI name, for the selection's reasons.</summary>
    private readonly string _ApplicationName;

    /// <summary>Optional host rule checked with every full path before any file-system call.</summary>
    private readonly Func<string, string?>? _PathRefusal;

    /// <summary>The file-system seam used for existence checks, enumeration, and file metadata.</summary>
    private readonly IScanFiles _Files;

    /// <summary>Creates the scanner; validates the kinds.</summary>
    /// <param name="cacheFile">The scan cache file.</param>
    /// <param name="applicationName">The application's UI name, used in skip reasons.</param>
    /// <param name="hostVersion">The application's version; plugins state host requirements against it.</param>
    /// <param name="kinds">The kinds the application defines.</param>
    /// <param name="metadataSize">The live holder of <c>plugins.metadataSize</c>.</param>
    /// <param name="texts">The hit sentences of the plugin limits.</param>
    /// <param name="pathRefusal">Optional path refusal rule checked before touching disk.</param>
    /// <param name="files">Optional file-system seam for tests.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Two kinds share a name, or the cache file is empty.</exception>
    internal PluginScanner(string cacheFile, string applicationName, SemanticVersion hostVersion,
        IReadOnlyList<PluginKind> kinds,
        Limit metadataSize, PluginLimitTexts texts,
        Func<string, string?>? pathRefusal = null,
        IScanFiles? files = null)
    {
        ArgumentNullException.ThrowIfNull(metadataSize);
        ArgumentNullException.ThrowIfNull(texts);
        _Cache = new ScanCache(cacheFile);
        _Matcher = new KindMatcher(kinds, applicationName);
        _MetadataSize = metadataSize;
        _Texts = texts;
        _HostVersion = hostVersion;
        _ApplicationName = applicationName;
        _PathRefusal = pathRefusal;
        _Files = files ?? SystemScanFiles.Instance;
    }

    #endregion

    #region Scan

    /// <summary>
    /// Scans the built-ins and the paths, then applies the host fit and one plugin per name
    /// (<see cref="PluginSelection"/>):
    /// only the winners are <see cref="PluginState.Waiting"/>.
    /// </summary>
    /// <param name="builtIns">The application's built-in entry types, in load order.</param>
    /// <param name="pluginPaths">The configured folders and files.</param>
    /// <param name="cancellationToken">Cancels the scan.</param>
    /// <returns>The rows and the summary.</returns>
    /// <exception cref="ArgumentNullException">A list is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A built-in breaks a rule (an application bug, not a plugin
    /// failure).</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    internal PluginScan Scan(IReadOnlyList<Type> builtIns, IReadOnlyList<string> pluginPaths,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<ScanRow> rows = Collect(builtIns, pluginPaths, cancellationToken, out PrescanSummary summary);
        return new PluginScan(PluginSelection.Apply(rows, _HostVersion, _ApplicationName), summary);
    }

    /// <summary>The rules 1–7 of the scan; rows with their candidate facts, so a selection can work on parsed
    /// values.</summary>
    /// <param name="builtIns">The built-in entry types.</param>
    /// <param name="pluginPaths">The configured paths.</param>
    /// <param name="cancellationToken">Cancels the scan.</param>
    /// <param name="summary">The scan summary.</param>
    /// <returns>The rows in load order.</returns>
    internal IReadOnlyList<ScanRow> Collect(IReadOnlyList<Type> builtIns, IReadOnlyList<string> pluginPaths,
        CancellationToken cancellationToken,
        out PrescanSummary summary)
    {
        ArgumentNullException.ThrowIfNull(builtIns);
        ArgumentNullException.ThrowIfNull(pluginPaths);
        long start = Stopwatch.GetTimestamp();

        // 1. One decision per scan: the ceiling is read once.
        long ceiling = _MetadataSize.Ceiling;
        List<ScanRow> rows = [];

        // 2. Built-ins in the given order, by reflection.
        foreach (Type type in builtIns)
        {
            rows.Add(_BuiltIn(type, ceiling));
        }

        // 3. Candidates: configured folders (non-recursive) and files, each full path once.
        List<string> missing = [];
        List<(string Path, string Reason)> refused = [];
        HashSet<string> named = new(ScanCache.PathComparer);
        List<string> candidates = _EnumerateCandidates(pluginPaths, missing, refused, named, cancellationToken);

        // 4. Cache lookup; misses inspected in parallel into own slots.
        ScannedFile[] files = _Inspect(candidates, ceiling, cancellationToken, out int inspected);

        // 5. Missing and refused paths.
        foreach (string path in missing)
        {
            rows.Add(new ScanRow(new ScannedPlugin(null, path, PluginState.Failed, "Configured plugin path not found.", null), null));
        }

        foreach ((string path, string reason) in refused)
        {
            rows.Add(new ScanRow(new ScannedPlugin(null, path, PluginState.Failed, reason, null), null));
        }

        // 6. Files in ordinal path order; a directly named file without entries is a row, a folder candidate without
        // entries is none.
        Array.Sort(files, static (left, right) => string.CompareOrdinal(left.Path, right.Path));
        int pluginAssemblies = 0;
        foreach (ScannedFile file in files)
        {
            if (file.Entries.Count == 0)
            {
                if (named.Contains(file.Path))
                {
                    rows.Add(new ScanRow(new ScannedPlugin(null, file.Path, PluginState.Skipped, "not a plugin assembly", null), null));
                }

                continue;
            }

            // 7. One row per entry: the first rule that applies decides it.
            pluginAssemblies++;
            foreach (ScannedEntry entry in file.Entries)
            {
                rows.Add(_EntryRow(file, entry, ceiling));
            }
        }

        // 8. Summary.
        summary = new PrescanSummary(candidates.Count, inspected, candidates.Count - inspected, pluginAssemblies,
            Stopwatch.GetElapsedTime(start));
        return rows;
    }

    #endregion

    #region Built-ins

    /// <summary>The row of a built-in plugin, read by reflection.</summary>
    /// <param name="type">The entry type.</param>
    /// <param name="ceiling">The metadata ceiling.</param>
    /// <returns>The row.</returns>
    /// <exception cref="ArgumentException">The type has no valid <c>[PluginEntry]</c>, its version is no semantic
    /// version, or its
    /// host requirement is invalid: an application bug.</exception>
    private ScanRow _BuiltIn(Type type, long ceiling)
    {
        ArgumentNullException.ThrowIfNull(type);
        PluginEntryAttribute entry = type.GetCustomAttribute<PluginEntryAttribute>()
            ?? throw new ArgumentException(Invariant($"The built-in plugin {type.FullName} has no [PluginEntry]."), nameof(type));
        if (!PluginIdentityRules.TryValidate(entry.Name, entry.UiName, entry.Description, out string? problem))
        {
            throw new ArgumentException(Invariant($"The built-in plugin {type.FullName} has an invalid [PluginEntry]: {problem}."), nameof(type));
        }

        string version = _CutBuild(type.Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion
            ?? type.Assembly.GetName().Version?.ToString(3) ?? "0.0.0");
        if (!SemanticVersion.TryParse(version, out SemanticVersion parsed))
        {
            throw new ArgumentException(Invariant($"The built-in plugin {type.FullName} has the version '{version}', which is not a semantic version."),
                nameof(type));
        }

        PluginRequiresHostAttribute? host = type.GetCustomAttribute<PluginRequiresHostAttribute>();
        HostRequirement? requirement = null;
        if (host is not null)
        {
            if (!_TryRequirement(host.Minimum, host.MaximumExclusive, out HostRequirement found,
                out string? hostProblem))
            {
                throw new ArgumentException(Invariant($"The built-in plugin {type.FullName} has an invalid [PluginRequiresHost]: {hostProblem}."),
                    nameof(type));
            }

            requirement = found;
        }

        (IReadOnlyList<string> defined, IReadOnlyList<string> unknown) = _Matcher.Match(type);
        PluginIdentity identity = new(entry.Name, entry.UiName, entry.Description, version, requirement?.ToString()
            ?? string.Empty,
            [.. defined, .. unknown], type.Assembly.Location, type.FullName ?? type.Name, BuiltIn: true);
        if (defined.Count == 0)
        {
            return new ScanRow(new ScannedPlugin(identity, identity.Path, PluginState.Skipped, _Matcher.SkipReason(
                unknown), null), null);
        }

        // The application's own inventory, when it carries one: read like a plugin's, bounded by the same ceiling.
        LicenseInventory? licenses = null;
        if (type.Assembly.GetManifestResourceInfo(LicenseInventory.ResourceName) is not null)
        {
            if (!LicenseInventory.TryReadEmbedded(type.Assembly, Math.Max(1, ceiling), out licenses,
                out string? licenseProblem))
            {
                return new ScanRow(new ScannedPlugin(identity, identity.Path, PluginState.Failed, "license inventory unreadable: " + licenseProblem,
                    null), null);
            }
        }

        ScannedPlugin row = new(identity, identity.Path, PluginState.Waiting, null, licenses);
        return new ScanRow(row, new PluginCandidate(row, parsed, requirement));
    }

    #endregion

    #region Files

    /// <summary>Looks every candidate up in the cache and inspects the misses in parallel; writes the cache when
    /// something changed.</summary>
    /// <param name="candidates">The candidate files.</param>
    /// <param name="ceiling">The metadata ceiling.</param>
    /// <param name="cancellationToken">Cancels the inspection.</param>
    /// <param name="inspected">The number of files read.</param>
    /// <returns>The facts, one per candidate.</returns>
    private ScannedFile[] _Inspect(List<string> candidates, long ceiling, CancellationToken cancellationToken,
        out int inspected)
    {
        IReadOnlyDictionary<string, ScannedFile> cached = _Cache.Read();
        ScannedFile?[] results = new ScannedFile?[candidates.Count];
        List<int> misses = [];
        for (int index = 0; index < candidates.Count; index++)
        {
            string candidate = candidates[index];
            // A vanished file is a miss; metadata is read through the scan file seam.
            if (_Files.TryGetFileInfo(candidate, out long length, out long lastWriteTicks)
                && cached.TryGetValue(candidate, out ScannedFile? hit)
                && hit.Length == length
                && hit.LastWriteUtcTicks == lastWriteTicks)
            {
                results[index] = hit;
            }
            else
            {
                misses.Add(index);
            }
        }

        // Perf: each worker writes its own slot (distinct indexes), so no lock is needed; the join of Parallel.For
        // publishes the
        // slots. The degree is the core count. Inspect turns a bad file into a result, so one hostile file cannot end
        // the loop.
        ParallelOptions parallel = new() { CancellationToken = cancellationToken, MaxDegreeOfParallelism = Environment
            .ProcessorCount };
        _ = Parallel.For(0, misses.Count, parallel, miss => results[misses[miss]] = PluginMetadataReader.Inspect(
            candidates[misses[miss]], ceiling));

        ScannedFile[] files = new ScannedFile[results.Length];
        for (int index = 0; index < results.Length; index++)
        {
            files[index] = results[index] ?? throw new InvalidOperationException("A candidate was neither cached nor inspected.");
        }

        // The cache holds exactly the current candidates; written only when something changed.
        if (misses.Count > 0 || cached.Count != candidates.Count)
        {
            _Cache.Write(files);
        }

        inspected = misses.Count;
        return files;
    }

    /// <summary>The row of one entry candidate: the first rule that applies decides it (rule 7 of the scan).</summary>
    /// <param name="file">The file.</param>
    /// <param name="entry">The entry.</param>
    /// <param name="ceiling">The metadata ceiling of this scan.</param>
    /// <returns>The row.</returns>
    private ScanRow _EntryRow(ScannedFile file, ScannedEntry entry, long ceiling)
    {
        string simpleName = _SimpleName(entry.TypeName);
        (IReadOnlyList<string> defined, IReadOnlyList<string> unknown) = _Matcher.Match(entry);
        string version = file.Version ?? string.Empty;

        // The identity of a row without a valid [PluginEntry] uses the type's names: shown, never used as a key.
        PluginIdentity Identity(bool valid, string requiresHost) => new(
            valid ? entry.Name! : entry.TypeName,
            valid ? entry.UiName! : simpleName,
            valid ? entry.Description ?? string.Empty : string.Empty,
            version,
            requiresHost,
            [.. defined, .. unknown],
            file.Path,
            entry.TypeName,
            BuiltIn: false);

        ScanRow Row(PluginState state, string reason, bool valid = false) =>
            new(new ScannedPlugin(Identity(valid, string.Empty), file.Path, state, reason, null), null);

        if (entry.DeclarationProblem is not null)
        {
            return Row(PluginState.Failed, entry.DeclarationProblem);
        }

        if (!entry.HasEntry)
        {
            return Row(PluginState.Skipped, Invariant($"Entry type '{entry.TypeName}' implements a plugin interface but has no [PluginEntry]."));
        }

        // A size marker, or a blob of a cached row above the current ceiling: the limit decides, never the cache.
        // The sentence names the ceiling this scan decided with, not a second read of the live limit (it may change
        // meanwhile);
        // a hit means the ceiling is finite, so it is a value and never off.
        long largest = _LargestOverCeiling(file, entry, ceiling);
        if (largest >= 0)
        {
            return Row(PluginState.Failed, _Texts.MetadataSize(Path.GetFileName(file.Path), largest, LimitValue.Of(
                ceiling)));
        }

        if (entry.EntryProblem is not null || entry.HostProblem is not null)
        {
            return Row(PluginState.Failed, entry.EntryProblem ?? entry.HostProblem!);
        }

        if (!PluginIdentityRules.TryValidate(entry.Name, entry.UiName, entry.Description, out string? identityProblem))
        {
            return Row(PluginState.Skipped, "invalid [PluginEntry]: " + identityProblem);
        }

        if (!SemanticVersion.TryParse(version, out SemanticVersion parsed))
        {
            return Row(PluginState.Skipped, Invariant($"version '{PluginIdentityRules.Echo(version)}' is not a semantic version"), valid: true);
        }

        HostRequirement? requirement = null;
        if (entry.HostMinimum is not null)
        {
            if (!_TryRequirement(entry.HostMinimum, entry.HostMaximumExclusive, out HostRequirement found,
                out string? hostProblem))
            {
                return Row(PluginState.Skipped, hostProblem, valid: true);
            }

            requirement = found;
        }

        string requiresHost = requirement?.ToString() ?? string.Empty;
        if (defined.Count == 0)
        {
            return new ScanRow(new ScannedPlugin(Identity(true, requiresHost), file.Path, PluginState.Skipped, _Matcher
                .SkipReason(unknown), null), null);
        }

        if (file.LicenseProblem is not null)
        {
            return new ScanRow(
                new ScannedPlugin(Identity(true, requiresHost), file.Path, PluginState.Failed, "license inventory unreadable: " + file.LicenseProblem,
                    null),
                null);
        }

        ScannedPlugin admitted = new(Identity(true, requiresHost), file.Path, PluginState.Waiting, null, file.Licenses);
        return new ScanRow(admitted, new PluginCandidate(admitted, parsed, requirement));
    }

    /// <summary>
    /// The largest metadata size of an entry and its file that is above the ceiling (a size marker of the reader counts
    /// too);
    /// -1 when none is.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="entry">The entry.</param>
    /// <param name="ceiling">The ceiling.</param>
    /// <returns>The size, or -1.</returns>
    private static long _LargestOverCeiling(ScannedFile file, ScannedEntry entry, long ceiling)
    {
        long largest = Math.Max(Math.Max(entry.EntryBlobSize, entry.HostBlobSize), Math.Max(file.VersionSize, file
            .LicenseSize));
        largest = Math.Max(largest, Math.Max(_Marker(entry.EntryProblem), _Marker(entry.HostProblem)));
        return largest > ceiling
            ? largest
            : -1;
    }

    /// <summary>The size of a <c>size:{n}</c> marker; -1 for any other text or none.</summary>
    /// <param name="problem">The problem text.</param>
    /// <returns>The size, or -1.</returns>
    private static long _Marker(string? problem) =>
        problem is not null && problem.StartsWith("size:", StringComparison.Ordinal)
            && long.TryParse(problem.AsSpan(5), NumberStyles.None, CultureInfo.InvariantCulture, out long size)
            ? size
            : -1;

    #endregion

    #region Requirements and candidates

    /// <summary>Parses a host requirement: both values semantic versions and the maximum above the minimum.</summary>
    /// <param name="minimum">The minimum text.</param>
    /// <param name="maximum">The maximum text, or <see langword="null"/>.</param>
    /// <param name="requirement">The requirement when the method returns <see langword="true"/>.</param>
    /// <param name="problem">The skip reason when it returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> for a valid requirement.</returns>
    private static bool _TryRequirement(string minimum, string? maximum, out HostRequirement requirement, [NotNullWhen(
        false)] out string? problem)
    {
        requirement = default;
        if (!SemanticVersion.TryParse(minimum, out SemanticVersion lower))
        {
            problem = Invariant($"[PluginRequiresHost] value '{PluginIdentityRules.Echo(minimum)}' is not a semantic version");
            return false;
        }

        SemanticVersion? upper = null;
        if (maximum is not null)
        {
            if (!SemanticVersion.TryParse(maximum, out SemanticVersion parsedMaximum))
            {
                problem = Invariant($"[PluginRequiresHost] value '{PluginIdentityRules.Echo(maximum)}' is not a semantic version");
                return false;
            }

            if (parsedMaximum <= lower)
            {
                problem = "[PluginRequiresHost] maximum must be above its minimum";
                return false;
            }

            upper = parsedMaximum;
        }

        requirement = new HostRequirement(lower, upper);
        problem = null;
        return true;
    }

    /// <summary>A version text without its build metadata.</summary>
    /// <param name="version">The informational version.</param>
    /// <returns>The text before the first <c>+</c>.</returns>
    private static string _CutBuild(string version)
    {
        int plus = version.IndexOf('+', StringComparison.Ordinal);
        return plus < 0
            ? version
            : version[..plus];
    }

    /// <summary>The simple name of a full type name (after the last <c>.</c> or <c>+</c>).</summary>
    /// <param name="typeName">The full name.</param>
    /// <returns>The simple name.</returns>
    private static string _SimpleName(string typeName) => typeName[(typeName.LastIndexOfAny(['.', '+']) + 1)..];

    /// <summary>
    /// The candidates: a listed folder is searched for <c>*.dll</c> directly inside it, never in its subfolders; a
    /// listed file is taken as named, whatever its extension. Each full path once, in configuration order. When
    /// <see cref="_PathRefusal"/> is set, it runs before any file-system call for each configured entry and each
    /// discovered <c>.dll</c>.
    /// </summary>
    /// <param name="paths">The configured paths; relative ones resolve against the current directory.</param>
    /// <param name="missing">Receives the paths that are neither a folder nor a file.</param>
    /// <param name="refused">Receives the paths refused by <see cref="_PathRefusal"/> with their reason.</param>
    /// <param name="named">Receives the files that were named directly.</param>
    /// <param name="cancellationToken">Cancels between configured entries.</param>
    /// <returns>The candidates.</returns>
    private List<string> _EnumerateCandidates(IReadOnlyList<string> paths, List<string> missing,
        List<(string Path, string Reason)> refused,
        HashSet<string> named,
        CancellationToken cancellationToken)
    {
        List<string> candidates = [];
        HashSet<string> seen = new(ScanCache.PathComparer);
        HashSet<string> seenMissing = new(ScanCache.PathComparer);
        HashSet<string> seenRefused = new(ScanCache.PathComparer);

        foreach (string entry in paths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string full;
            try
            {
                full = Path.GetFullPath(entry);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                if (seenMissing.Add(entry))
                {
                    missing.Add(entry);
                }

                continue;
            }

            if (_PathRefusal?.Invoke(full) is { Length: > 0 } entryRefusal)
            {
                if (seenRefused.Add(full))
                {
                    refused.Add((full, entryRefusal));
                }

                continue;
            }

            if (_Files.FolderExists(full))
            {
                foreach (string file in _Files.DllFiles(full))
                {
                    if (_PathRefusal?.Invoke(file) is { Length: > 0 } fileRefusal)
                    {
                        if (seenRefused.Add(file))
                        {
                            refused.Add((file, fileRefusal));
                        }

                        continue;
                    }

                    if (seen.Add(file))
                    {
                        candidates.Add(file);
                    }
                }
            }
            else if (_Files.FileExists(full))
            {
                _ = named.Add(full);
                if (seen.Add(full))
                {
                    candidates.Add(full);
                }
            }
            else if (seenMissing.Add(full))
            {
                missing.Add(full);
            }
        }

        return candidates;
    }

    #endregion
}
