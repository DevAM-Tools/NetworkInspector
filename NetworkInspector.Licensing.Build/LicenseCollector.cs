// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing.Build;

/// <summary>
/// One collection run: reads the inputs, walks the shipped closure, determines the facts of every entry, and writes the
/// inventory or reports every unknown fact. Stateless between runs; one run is single-threaded.
/// </summary>
/// <remarks>
/// Architecture: docs/architecture.md § Licensing.Build. Errors use the MSBuild canonical format
/// (<c>{origin} : error {code}: {message}</c>), so the targets' Exec logs each as a build error.
/// </remarks>
internal static class LicenseCollector
{
    #region Run

    /// <summary>
    /// The largest inventory and the largest text the tool writes or reads: 16 MiB. A FACT coupled to the default of
    /// the runtime limit <c>licenses.inventorySize</c> (Sync: BaseAppLimits.LicensesInventorySize), so a build never
    /// writes an inventory that the application refuses by default.
    /// </summary>
    private const long _MaxBytes = LicenseInventory.DefaultMaxInventoryBytes;

    /// <summary>The name of the override file in messages when no file was given.</summary>
    private const string _DefaultOverridesName = "licenses.overrides.json";

    /// <summary>The holder of the runtime entries.</summary>
    private const string _RuntimeHolder = ".NET Foundation and Contributors";

    /// <summary>Strict UTF-8 decoder that rejects invalid byte sequences instead of substituting replacement
    /// characters.</summary>
    private static readonly UTF8Encoding _StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false,
        throwOnInvalidBytes: true);

    /// <summary>Separator joining multiple auto-discovered in-package license files in ordinal filename
    /// order.</summary>
    private const string _MultiFileSeparator = "\n\n---\n\n";

    /// <summary>Runs one collection.</summary>
    /// <param name="options">The command line.</param>
    /// <param name="errors">Where error lines go (standard error).</param>
    /// <returns>0 when the inventory was written, 1 when errors were reported.</returns>
    internal static int Run(CollectOptions options, TextWriter errors)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(errors);
        CollectionRun run = new(options);

        try
        {
            // Step 1: every input is read before anything stops, so all input problems are reported at once.
            if (run.TryReadInputs())
            {
                // Steps 2 to 6: the closure, the assets, the self entry, the runtime entries.
                run.Collect();
            }

            // Step 7: any error deletes an old output, so the next up-to-date build cannot embed a stale inventory.
            if (run.Errors.Count == 0)
            {
                run.Write();
            }
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or NotSupportedException)
        {
            run.Errors.Add(string.Concat(options.AssetsFile, " : error NILIC003: ", exception.Message));
        }

        if (run.Errors.Count > 0)
        {
            foreach (string line in run.Errors)
            {
                errors.WriteLine(line);
            }

            _DeleteStaleOutput(options.OutputFile, errors);
            if (options.NoticesOutputFile is not null)
            {
                _DeleteStaleOutput(options.NoticesOutputFile, errors);
            }

            return 1;
        }

        return 0;
    }

    /// <summary>Deletes a stale generated output file after a failed collection run.</summary>
    /// <param name="path">The output file path.</param>
    /// <param name="errors">Where delete errors go.</param>
    private static void _DeleteStaleOutput(string path, TextWriter errors)
    {
        try
        {
            File.Delete(path);
        }
        catch (DirectoryNotFoundException)
        {
            // Collection can fail before the output directory is created.
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            errors.WriteLine(string.Concat(path, " : error NILIC003: ", exception.Message));
        }
    }

    #endregion

    #region One run

    /// <summary>The state of one run: inputs, entries, and errors. Single-threaded.</summary>
    /// <param name="options">The command line.</param>
    private sealed class CollectionRun(CollectOptions options)
    {
        /// <summary>The error lines in report order.</summary>
        internal List<string> Errors { get; } = [];

        /// <summary>The entries found so far.</summary>
        private readonly List<LicenseEntry> _Entries = [];

        private readonly SortedSet<string> _PackageInputs = new(StringComparer.Ordinal);
        private readonly StandardTexts _Texts = new(options.TextsFolder);

        /// <summary>The overrides; none until read.</summary>
        private LicenseOverrides _Overrides = LicenseOverrides.None;

        /// <summary>The self facts file.</summary>
        private FactsFileContent? _Self;

        /// <summary>The project facts file.</summary>
        private FactsFileContent? _Projects;

        /// <summary>The declared assets.</summary>
        private IReadOnlyList<AssetFacts> _Assets = [];

        /// <summary>The restore graph.</summary>
        private AssetsGraph? _Graph;

        /// <summary>The origin of every error line: the override file when given, else the assets file.</summary>
        private string _Origin => options.OverridesFile
            ?? options.AssetsFile;

        /// <summary>The file name of the override file, as messages name it.</summary>
        private string _OverridesName => options.OverridesFile is null
            ? _DefaultOverridesName
            : Path.GetFileName(options.OverridesFile);

        /// <summary>The kind of a dependency entry: PluginDependency for a plugin, else Component.</summary>
        private LicenseEntryKind _DependencyKind => options.Kind == LicenseEntryKind.Plugin
            ? LicenseEntryKind.PluginDependency
            : LicenseEntryKind.Component;

        /// <summary>Reads every input; reports a problem of each.</summary>
        /// <returns><see langword="true"/> when every input was read.</returns>
        internal bool TryReadInputs()
        {
            if (LicenseOverrides.TryRead(options.OverridesFile, out LicenseOverrides? overrides, out string? problem))
            {
                _Overrides = overrides;
            }
            else
            {
                _Error("NILIC003", problem);
            }

            if (FactsFiles.TryReadFacts(options.SelfFactsFile, out FactsFileContent? self, out problem))
            {
                _Self = self;
            }
            else
            {
                _Error("NILIC003", problem);
            }

            if (FactsFiles.TryReadFacts(options.ProjectFactsFile, out FactsFileContent? projects, out problem))
            {
                _Projects = projects;
            }
            else
            {
                _Error("NILIC003", problem);
            }

            if (options.AssetsListFile is not null)
            {
                if (FactsFiles.TryReadAssets(options.AssetsListFile, out IReadOnlyList<AssetFacts>? assets,
                    out problem))
                {
                    _Assets = assets;
                }
                else
                {
                    _Error("NILIC003", problem);
                }
            }

            if (AssetsGraph.TryLoad(options.AssetsFile, options.TargetFramework, options.RuntimeIdentifier, options
                .PackagesRoot,
                out AssetsGraph? graph, out problem))
            {
                _Graph = graph;
            }
            else
            {
                _Error("NILIC003", problem);
            }

            return Errors.Count == 0;
        }

        /// <summary>Determines every entry: the closure, the assets, the self entry, and the runtime entries.</summary>
        internal void Collect()
        {
            // Non-null: TryReadInputs succeeded, so every input is set.
            foreach (ClosureNode node in _Graph!.Walk(_Projects!.Shared, _Projects.Ignored))
            {
                if (node.IsProject)
                {
                    _AddProject(node);
                }
                else
                {
                    _AddPackage(node);
                }
            }

            foreach (AssetFacts asset in _Assets)
            {
                _AddAsset(asset);
            }

            _AddSelf();
            if (options.Kind == LicenseEntryKind.Application)
            {
                foreach (RuntimeFramework framework in options.Frameworks)
                {
                    _AddRuntime(framework);
                }
            }
        }

        /// <summary>Writes the inventory through a temporary file; reports an inventory above 16 MiB.</summary>
        internal void Write()
        {
            LicenseInventory inventory;
            try
            {
                inventory = new LicenseInventory(_Entries);
            }
            catch (ArgumentException exception)
            {
                // A fact that breaks a format rule of the inventory (a holder line of 2,000 characters, a link with
                // another
                // scheme): the build input is damaged, reported like an unreadable input.
                _Error("NILIC003", string.Concat(options.OutputFile, ": ", exception.Message));
                return;
            }

            string folder = Path.GetDirectoryName(Path.GetFullPath(options.OutputFile)) ?? ".";
            _ = Directory.CreateDirectory(folder);

            string unique = Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture);
            string temporary = Path.Join(folder, string.Concat(Path.GetFileName(options.OutputFile), ".", unique, ".tmp"));
            try
            {
                using (FileStream stream = new(temporary, FileMode.CreateNew, FileAccess.Write))
                {
                    inventory.Write(stream);
                }

                long length = new FileInfo(temporary).Length;
                if (length > _MaxBytes)
                {
                    _Error("NILIC003", string.Create(
                        CultureInfo.InvariantCulture,
                        $"{options.OutputFile}: the inventory has {length} bytes; the runtime reads at most 16 MiB by default (licenses.inventorySize)."));
                    return;
                }

                // Write package-inputs only after validation and size check succeed, and before publishing the output
                // so MSBuild sees the inventory as at least as new as its tracked input list.
                if (options.PackageInputsFile is not null)
                {
                    File.WriteAllLines(options.PackageInputsFile, _PackageInputs);
                    File.SetLastWriteTimeUtc(temporary, DateTime.UtcNow);
                }

                // Atomic replace: a reader never sees a half-written inventory.
                File.Move(temporary, options.OutputFile, overwrite: true);
            }
            finally
            {
                try
                {
                    File.Delete(temporary);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    _Error("NILIC003", string.Concat(temporary, ": ", exception.Message));
                }
            }

            if (options.NoticesOutputFile is not null)
            {
                _WriteNoticesAtomically(inventory, options.NoticesOutputFile);
            }
        }

        /// <summary>Writes the rendered <c>THIRD-PARTY-NOTICES.txt</c> file atomically via a unique temporary
        /// file.</summary>
        /// <param name="inventory">The validated inventory.</param>
        /// <param name="targetPath">The destination path.</param>
        private void _WriteNoticesAtomically(LicenseInventory inventory, string targetPath)
        {
            string folder = Path.GetDirectoryName(Path.GetFullPath(targetPath)) ?? ".";
            _ = Directory.CreateDirectory(folder);
            string unique = Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture);
            string temporary = Path.Join(folder, string.Concat(Path.GetFileName(targetPath), ".", unique, ".tmp"));
            try
            {
                using (FileStream stream = new(temporary, FileMode.CreateNew, FileAccess.Write))
                {
                    inventory.WriteNoticesText(stream);
                }

                File.Move(temporary, targetPath, overwrite: true);
            }
            finally
            {
                try
                {
                    File.Delete(temporary);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    _Error("NILIC003", string.Concat(temporary, ": ", exception.Message));
                }
            }
        }

        #endregion

        #region Entries

        /// <summary>Adds a package of the closure.</summary>
        /// <param name="node">The package.</param>
        private void _AddPackage(ClosureNode node)
        {
            if (!_TryFindPackageFolder(node, out string? folder))
            {
                _Error("NILIC003", string.Concat("package folder of ", node.Name, " ", node.Version, " not found"));
                return;
            }

            string nuspec = Path.Join(folder, string.Concat(node.Name.ToLowerInvariant(), ".nuspec"));
            _PackageInputs.Add(nuspec);
            if (!NuspecFacts.TryRead(nuspec, out NuspecFacts? facts, out string? problem))
            {
                _Error("NILIC003", problem);
                return;
            }

            LicenseOverride? stated = _Overrides.Find(node.Name, node.Version);

            // The license file of a package must stay inside its folder; an escape fails before anything is opened.
            string? licenseFile = null;
            string? discoveredText = null;
            string? discoveredHolder = null;
            if (facts.LicenseFile is not null && stated?.TextFile is null)
            {
                if (!_TryResolveInside(folder, facts.LicenseFile, out licenseFile))
                {
                    _Error("NILIC002", string.Concat(node.Name, " ", node.Version, ": license file '", facts.LicenseFile, "' leaves the package folder."));
                    return;
                }
            }
            else if (facts.LicenseFile is null && stated?.TextFile is null)
            {
                if (!_TryDiscoverPackageLicenseFiles(folder, out discoveredText, out discoveredHolder))
                {
                    return;
                }
            }

            List<string>? companionNotices = null;
            if (stated?.TextFile is null)
            {
                if (!_TryDiscoverPackageCompanionNotices(folder, licenseFile, out companionNotices))
                {
                    return;
                }
            }

            string? license = stated?.License ?? facts.LicenseExpression ?? (facts.LicenseFile is not null
                || discoveredText is not null
                ? "custom"
                : null);
            string? holder = stated?.Holder ?? facts.Copyright ?? facts.Authors ?? discoveredHolder;
            string? link = _WebLink(stated?.Link ?? facts.ProjectUrl ?? facts.LicenseUrl);
            _AddDetermined(_DependencyKind, node.Name, node.Version, license, holder, stated, licenseFile, link, node
                .RequiredBy, self: false, folder, discoveredText, companionNotices);
        }

        /// <summary>Adds a project of the closure from its facts line; a project without a line has every fact
        /// unknown.</summary>
        /// <param name="node">The project.</param>
        private void _AddProject(ClosureNode node)
        {
            ProjectFacts? facts = _FindFacts(_Projects!.Facts, node.ProjectPath); // Non-null: inputs were read.
            string name = _Known(facts?.Name) ?? node.Name;
            string version = _Known(facts?.Version) ?? node.Version;
            _AddFromProjectFacts(_DependencyKind, name, version, facts, node.RequiredBy, self: false);
        }

        /// <summary>Adds the self entry (the application, plugin, or component that collects).</summary>
        private void _AddSelf()
        {
            ProjectFacts? facts = _Self!.Facts.Count > 0 // Non-null: inputs were read.
                ? _Self.Facts[0]
                : null;
            string name = _Known(facts?.Name) ?? Path.GetFileNameWithoutExtension(facts?.Path ?? "project");
            string version = _Known(facts?.Version) ?? "1.0.0";
            _AddFromProjectFacts(options.Kind, name, version, facts, requiredBy: null, self: true);
        }

        /// <summary>Adds an entry from project facts and a matching override.</summary>
        /// <param name="kind">The entry kind.</param>
        /// <param name="name">The name.</param>
        /// <param name="version">The version.</param>
        /// <param name="facts">The facts line, or <see langword="null"/> when the project has none.</param>
        /// <param name="requiredBy">The direct reference, or <see langword="null"/>.</param>
        /// <param name="self">Whether this is the self entry (its messages name the project property).</param>
        private void _AddFromProjectFacts(LicenseEntryKind kind, string name, string version, ProjectFacts? facts,
            string? requiredBy, bool self)
        {
            LicenseOverride? stated = _Overrides.Find(name, version);

            // A project's license file is the one the project itself declares (a full path); no package folder check
            // applies.
            string? licenseFile = _Known(facts?.LicenseFile);
            string? license = stated?.License ?? _Known(facts?.License) ?? (licenseFile is not null
                ? "custom"
                : null);
            string? holder = stated?.Holder ?? _Known(facts?.Holder);
            string? link = _WebLink(stated?.Link ?? _Known(facts?.Link));
            _AddDetermined(kind, name, version, license, holder, stated, licenseFile, link, requiredBy, self);
        }

        /// <summary>Determines the text and adds the entry, or reports the unknown facts in the order license, holder,
        /// text.</summary>
        /// <param name="kind">The kind.</param>
        /// <param name="name">The name.</param>
        /// <param name="version">The version.</param>
        /// <param name="license">The license, or <see langword="null"/> when unknown.</param>
        /// <param name="holder">The holder, or <see langword="null"/> when unknown.</param>
        /// <param name="stated">The override, or <see langword="null"/>.</param>
        /// <param name="licenseFile">The license file to read when no override text applies, or
        /// <see langword="null"/>.</param>
        /// <param name="link">The link, or <see langword="null"/>.</param>
        /// <param name="requiredBy">The direct reference, or <see langword="null"/>.</param>
        /// <param name="self">Whether this is the self entry.</param>
        /// <param name="packageFolder">The required root for package-provided text.</param>
        /// <param name="discoveredText">Combined text auto-discovered from confined root <c>LICENSE*</c>,
        /// <c>COPYING*</c>, or <c>COPYRIGHT*</c> files in the package folder, or <see langword="null"/>.</param>
        /// <param name="companionNotices">Additional confined companion notice texts (<c>NOTICE*</c>,
        /// <c>THIRD-PARTY*</c>, <c>PATENTS*</c>) discovered in the package folder, or <see langword="null"/>.</param>
        private void _AddDetermined(LicenseEntryKind kind, string name, string version, string? license, string? holder,
            LicenseOverride? stated,
            string? licenseFile, string? link, string? requiredBy, bool self, string? packageFolder = null,
            string? discoveredText = null, IReadOnlyList<string>? companionNotices = null)
        {
            bool reported = false;
            if (license is null)
            {
                _Unknown(name, version, "license", self);
                reported = true;
            }

            if (holder is null)
            {
                _Unknown(name, version, "holder", self);
                reported = true;
            }

            // A standard text needs the holder, so the text is judged only when license and holder are known.
            if (reported)
            {
                return;
            }

            string? text;
            if (stated?.TextFile is not null)
            {
                // Sync: _NiLicenseInput of build/NetworkInspector.Licensing.Build.targets tracks licenses/** next to
                // the override file only; a text elsewhere would not rebuild the inventory when it changes, so it is
                // refused.
                string overrideFolder = Path.GetDirectoryName(Path.GetFullPath(options.OverridesFile!)) ?? ".";
                string licensesRoot = string.Concat(Path.Join(overrideFolder, "licenses"), Path.DirectorySeparatorChar
                    .ToString());
                string textPath = Path.GetFullPath(Path.Join(overrideFolder, stated.TextFile));
                if (!textPath.StartsWith(licensesRoot, AssetsGraph.PathComparison))
                {
                    _Error("NILIC003", string.Concat(_OverridesName, ": the text file of ", name, " ", version, " must lie in licenses/ next to it."));
                    return;
                }

                if (!_TryReadText(textPath, out text, licensesRoot))
                {
                    return;
                }
            }
            else if (licenseFile is not null)
            {
                if (!_TryReadText(licenseFile, out text, packageFolder, "NILIC002"))
                {
                    return;
                }
            }
            else if (discoveredText is not null)
            {
                text = discoveredText;
            }
            else if (!_Texts.TryGet(license!, holder!, out text)) // Non-null: checked above.
            {
                _Unknown(name, version, "text", self);
                return;
            }

            if (companionNotices is { Count: > 0 })
            {
                text = string.Concat(text, _MultiFileSeparator, string.Join(_MultiFileSeparator, companionNotices));
            }

            _Entries.Add(new LicenseEntry(kind, name, version, license!, holder!, text, link,
                requiredBy)); // Non-null: checked above.
        }

        /// <summary>Adds a declared asset or reports its first missing fact.</summary>
        /// <param name="asset">The asset line.</param>
        private void _AddAsset(AssetFacts asset)
        {
            string? missing = asset.Name.Length == 0
                ? "Name"
                : asset.Version.Length == 0
                    ? "Version"
                    : asset.License.Length == 0
                        ? "License"
                        : asset.Holder.Length == 0
                            ? "Holder"
                            : !File.Exists(asset.TextFile)
                                ? "text file"
                                : null;
            if (missing is not null)
            {
                _Error("NILIC004", string.Concat("asset ", asset.TextFile, ": ", missing, " missing."));
                return;
            }

            if (_TryReadText(asset.TextFile, out string? text))
            {
                _Entries.Add(new LicenseEntry(LicenseEntryKind.Asset, asset.Name, asset.Version, asset.License, asset
                    .Holder, text,
                    _WebLink(_Known(asset.Link)), null));
            }
        }

        /// <summary>Adds the runtime entry of one shared framework (applications only).</summary>
        /// <param name="framework">The framework and its band.</param>
        private void _AddRuntime(RuntimeFramework framework)
        {
            string? link = framework.Name switch
            {
                "Microsoft.NETCore.App" => "https://github.com/dotnet/runtime",
                "Microsoft.AspNetCore.App" => "https://github.com/dotnet/aspnetcore",
                _ => null,
            };
            if (link is null)
            {
                LicenseOverride? stated = _Overrides.Find(framework.Name, framework.Version);
                _AddDetermined(LicenseEntryKind.Runtime, framework.Name, framework.Version, stated?.License, stated
                    ?.Holder,
                    stated, null, _WebLink(stated?.Link), null, self: false);
                return;
            }

            if (!_Texts.TryGet("MIT", _RuntimeHolder, out string? text))
            {
                _Error("NILIC003", string.Concat(Path.Join(options.TextsFolder, "MIT.txt"), ": the standard text was not found."));
                return;
            }

            _Entries.Add(new LicenseEntry(LicenseEntryKind.Runtime, framework.Name, framework.Version, "MIT",
                _RuntimeHolder, text, link, null));
        }

        #endregion

        #region Errors, paths, and texts

        /// <summary>Reports an unknown fact with the hint where to state it.</summary>
        /// <param name="name">The entry name.</param>
        /// <param name="version">The entry version.</param>
        /// <param name="fact">license, holder, or text.</param>
        /// <param name="self">Whether the entry is the project itself (then the message names the project
        /// property).</param>
        private void _Unknown(string name, string version, string fact, bool self)
        {
            if (!self)
            {
                _Error("NILIC001", string.Concat(name, " ", version, ": ", fact, " unknown. State it in ", _OverridesName, "."));
                return;
            }

            string property = fact switch
            {
                "license" => "PackageLicenseExpression",
                "holder" => "Copyright",
                _ => "PackageLicenseExpression or PackageLicenseFile",
            };
            _Error("NILIC001", string.Concat(name, " ", version, ": ", fact, " unknown. Set ", property,
                " in the project or state it in ", _OverridesName, "."));
        }

        /// <summary>Adds one error line in the MSBuild canonical format.</summary>
        /// <param name="code">The code, for example NILIC001.</param>
        /// <param name="message">The message.</param>
        private void _Error(string code, string message) => Errors.Add(string.Concat(_Origin, " : error ", code, ": ", message));

        /// <summary>The first package root that holds the package's nuspec inside the root.</summary>
        /// <param name="node">The package.</param>
        /// <param name="folder">The package folder.</param>
        /// <returns><see langword="true"/> when found inside a package root.</returns>
        private bool _TryFindPackageFolder(ClosureNode node, [NotNullWhen(true)] out string? folder)
        {
            string relative = node.PackagePath ?? string.Concat(node.Name.ToLowerInvariant(), "/", node.Version
                .ToLowerInvariant());
            if (Path.IsPathRooted(relative) || node.Name.IndexOfAny(['/', '\\']) >= 0)
            {
                folder = null;
                return false;
            }

            string nuspecName = string.Concat(node.Name.ToLowerInvariant(), ".nuspec");
            foreach (string root in _Graph!.PackageRoots) // Non-null: inputs were read.
            {
                string rootPrefix = string.Concat(
                    Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)),
                    Path.DirectorySeparatorChar.ToString());
                string candidate = Path.GetFullPath(Path.Join(rootPrefix, relative));
                if (!candidate.StartsWith(rootPrefix, AssetsGraph.PathComparison))
                {
                    continue;
                }

                if (File.Exists(Path.Join(candidate, nuspecName)))
                {
                    folder = candidate;
                    return true;
                }
            }

            folder = null;
            return false;
        }

        /// <summary>
        /// Resolves a license file declared by a package and checks that it stays inside the package folder.
        /// </summary>
        /// <param name="folder">The package folder (full path).</param>
        /// <param name="declared">The path as the nuspec declares it.</param>
        /// <param name="path">The full path when the method returns <see langword="true"/>.</param>
        /// <returns><see langword="false"/> when the path leaves the folder.</returns>
        /// <remarks>
        /// Security: threat — a package names <c>../../secret</c> and the build embeds a file of the build machine into
        /// a shipped binary. Mitigation — resolve, then compare with the folder plus a separator, and refuse before any
        /// open. Rejected — reading and checking the content. Residual risk — a symbolic link inside the package folder
        /// is caught after open by <see cref="ConfinedFile.IsInside"/> before any bytes are read; an unsupported OS
        /// fails closed.
        /// </remarks>
        private static bool _TryResolveInside(string folder, string declared, [NotNullWhen(true)] out string? path)
        {
            // A rooted path (C:\x, \\server\x, /x, C:x) names no file of the package: refused before any join, so it is
            // reported
            // as the escape it is instead of a file that does not exist.
            if (Path.IsPathRooted(declared))
            {
                path = null;
                return false;
            }

            string root = string.Concat(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)), Path
                .DirectorySeparatorChar.ToString());
            string candidate = Path.GetFullPath(Path.Join(root, declared));
            path = candidate.StartsWith(root, AssetsGraph.PathComparison)
                ? candidate
                : null;
            return path is not null;
        }

        /// <summary>Reads a text file whose size on disk is at most 16 MiB; larger, missing, or empty →
        /// NILIC003.</summary>
        /// <param name="path">The file.</param>
        /// <param name="text">The text when the method returns <see langword="true"/>.</param>
        /// <returns><see langword="true"/> when read.</returns>
        /// <param name="root">When set, the directory that must contain the open file.</param>
        /// <param name="code">Diagnostic for a file outside that directory.</param>
        private bool _TryReadText(string path, [NotNullWhen(true)] out string? text, string? root = null, string code =
            "NILIC003")
        {
            text = null;
            if (!File.Exists(path))
            {
                _Error("NILIC003", string.Concat(path, ": the file was not found."));
                return false;
            }

            using FileStream file = File.OpenRead(path);
            if (root is not null && !ConfinedFile.IsInside(file, root))
            {
                _Error(code, string.Concat(path, ": the license text leaves its permitted folder."));
                return false;
            }

            if (root is not null)
            {
                _PackageInputs.Add(path);
            }

            long length = file.Length;
            if (length > _MaxBytes)
            {
                _Error("NILIC003", string.Concat(path, ": the text is larger than 16 MiB."));
                return false;
            }

            byte[] bytes = new byte[(int)length];
            file.ReadExactly(bytes);
            if (file.ReadByte() != -1)
            {
                _Error("NILIC003", string.Concat(path, ": the text changed while reading."));
                return false;
            }

            ReadOnlySpan<byte> payload = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF
                ? bytes.AsSpan(3)
                : bytes.AsSpan();
            try
            {
                // Plain-text license/notice archives (such as GNU/RFC-formatted THIRD-PARTY-NOTICES.txt files)
                // occasionally use ASCII form feed (U+000C) as a page break; normalize it to a newline while still
                // letting LicenseEntryRules reject every other control or bidirectional character.
                text = _StrictUtf8.GetString(payload).Replace('\f', '\n');
            }
            catch (DecoderFallbackException)
            {
                _Error("NILIC003", string.Concat(path, ": the text is not valid UTF-8."));
                return false;
            }

            if (string.IsNullOrWhiteSpace(text))
            {
                _Error("NILIC003", string.Concat(path, ": the text is empty."));
                return false;
            }

            return true;
        }

        /// <summary>Discovers root <c>LICENSE*</c>, <c>COPYING*</c>, and <c>COPYRIGHT*</c> files inside a package
        /// folder, verifying confinement and strict UTF-8 on every file and combining them in deterministic ordinal
        /// filename order.</summary>
        /// <param name="folder">The package folder.</param>
        /// <param name="combinedText">The combined license text, or <see langword="null"/> when no matching files
        /// exist.</param>
        /// <param name="extractedHolder">The first copyright line extracted from the discovered files, or
        /// <see langword="null"/>.</param>
        /// <returns><see langword="true"/> when discovery succeeded (even with zero files); <see langword="false"/>
        /// when a matching file failed confinement, size, empty, or UTF-8 validation.</returns>
        private bool _TryDiscoverPackageLicenseFiles(string folder, out string? combinedText,
            out string? extractedHolder)
        {
            combinedText = null;
            extractedHolder = null;
            List<string> candidates = [];
            foreach (string filePath in Directory.EnumerateFiles(folder, "*", SearchOption.TopDirectoryOnly))
            {
                string fileName = Path.GetFileName(filePath);
                if (_IsPrimaryLicenseFile(fileName))
                {
                    candidates.Add(filePath);
                }
            }

            if (candidates.Count == 0)
            {
                return true;
            }

            candidates.Sort(static (left, right) =>
                string.CompareOrdinal(Path.GetFileName(left), Path.GetFileName(right)));

            List<string> texts = new(candidates.Count);
            foreach (string filePath in candidates)
            {
                if (!_TryReadText(filePath, out string? content, folder, "NILIC002"))
                {
                    return false;
                }

                texts.Add(content);
                extractedHolder ??= _ExtractHolderLine(content);
            }

            combinedText = texts.Count == 1
                ? texts[0]
                : string.Join(_MultiFileSeparator, texts);
            return true;
        }

        /// <summary>Discovers root companion notice files (<c>NOTICE*</c>, <c>THIRD-PARTY*</c>, <c>THIRD_PARTY*</c>,
        /// <c>THIRDPARTY*</c>, <c>PATENTS</c>, <c>PATENTS.*</c>) inside a package folder so Apache 2.0 § 4(d)
        /// attribution notices and bundled native third-party notices are always preserved alongside the primary
        /// license text.</summary>
        /// <param name="folder">The package folder.</param>
        /// <param name="excludeFullPath">Optional already-selected explicit license file path to skip.</param>
        /// <param name="noticeTexts">The validated notice texts in deterministic ordinal filename order.</param>
        /// <returns><see langword="true"/> when discovery succeeded (even with zero files); <see langword="false"/>
        /// when a matching file failed confinement, size, empty, or UTF-8 validation.</returns>
        private bool _TryDiscoverPackageCompanionNotices(string folder, string? excludeFullPath,
            out List<string> noticeTexts)
        {
            noticeTexts = [];
            string? normalizedExclude = excludeFullPath is null
                ? null
                : Path.GetFullPath(excludeFullPath);
            List<string> candidates = [];
            foreach (string filePath in Directory.EnumerateFiles(folder, "*", SearchOption.TopDirectoryOnly))
            {
                if (normalizedExclude is not null
                    && string.Equals(Path.GetFullPath(filePath), normalizedExclude, AssetsGraph.PathComparison))
                {
                    continue;
                }

                string fileName = Path.GetFileName(filePath);
                if (_IsCompanionNoticeFile(fileName))
                {
                    candidates.Add(filePath);
                }
            }

            if (candidates.Count == 0)
            {
                return true;
            }

            candidates.Sort(static (left, right) =>
                string.CompareOrdinal(Path.GetFileName(left), Path.GetFileName(right)));

            foreach (string filePath in candidates)
            {
                if (!_TryReadText(filePath, out string? content, folder, "NILIC002"))
                {
                    return false;
                }

                noticeTexts.Add(content);
            }

            return true;
        }

        /// <summary>Whether a package root filename denotes a primary license file (<c>LICENSE</c>, <c>COPYING</c>, or
        /// <c>COPYRIGHT</c>, alone or followed by <c>.</c>/<c>-</c>/<c>_</c>, never a package metadata/archive
        /// file).</summary>
        /// <param name="fileName">The file name without directory.</param>
        /// <returns><see langword="true"/> for a matching root license file.</returns>
        private static bool _IsPrimaryLicenseFile(string fileName) =>
            !fileName.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase)
            && !fileName.EndsWith(".nupkg", StringComparison.OrdinalIgnoreCase)
            && !fileName.EndsWith(".sha512", StringComparison.OrdinalIgnoreCase)
            && !fileName.EndsWith(".p7s", StringComparison.OrdinalIgnoreCase)
            && (_HasDelimitedPrefix(fileName, "LICENSE")
                || _HasDelimitedPrefix(fileName, "COPYING")
                || _HasDelimitedPrefix(fileName, "COPYRIGHT"));

        /// <summary>Whether <paramref name="fileName"/> equals <paramref name="prefix"/> or starts with
        /// <paramref name="prefix"/> followed immediately by <c>.</c>, <c>-</c>, or <c>_</c>
        /// (case-insensitive).</summary>
        private static bool _HasDelimitedPrefix(string fileName, string prefix)
        {
            if (!fileName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return fileName.Length == prefix.Length || fileName[prefix.Length] is '.' or '-' or '_';
        }

        /// <summary>Whether a package root filename denotes a companion attribution or third-party notice
        /// file.</summary>
        /// <param name="fileName">The file name without directory.</param>
        /// <returns><see langword="true"/> for plain-text (<c>""</c>, <c>.txt</c>, <c>.md</c>) <c>NOTICE</c> /
        /// <c>NOTICE-*</c> / <c>NOTICE_*</c>, <c>THIRD-PARTY*</c> / <c>THIRD_PARTY*</c> / <c>THIRDPARTY*</c>, or
        /// <c>PATENTS</c> files.</returns>
        private static bool _IsCompanionNoticeFile(string fileName)
        {
            string ext = Path.GetExtension(fileName);
            if (ext.Length > 0
                && !ext.Equals(".txt", StringComparison.OrdinalIgnoreCase)
                && !ext.Equals(".md", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            string stem = Path.GetFileNameWithoutExtension(fileName);
            return stem.Equals("NOTICE", StringComparison.OrdinalIgnoreCase)
                || stem.StartsWith("NOTICE-", StringComparison.OrdinalIgnoreCase)
                || stem.StartsWith("NOTICE_", StringComparison.OrdinalIgnoreCase)
                || stem.StartsWith("THIRD-PARTY", StringComparison.OrdinalIgnoreCase)
                || stem.StartsWith("THIRD_PARTY", StringComparison.OrdinalIgnoreCase)
                || stem.StartsWith("THIRDPARTY", StringComparison.OrdinalIgnoreCase)
                || stem.Equals("PATENTS", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Extracts the first concrete copyright holder line from a discovered license file, ignoring
        /// template placeholders.</summary>
        /// <param name="text">The license text.</param>
        /// <returns>The trimmed holder line, or <see langword="null"/> when none is present.</returns>
        private static string? _ExtractHolderLine(string text)
        {
            foreach (ReadOnlySpan<char> rawLine in text.AsSpan().EnumerateLines())
            {
                ReadOnlySpan<char> line = rawLine.Trim();
                if (line.IsEmpty || line.Length > 2048)
                {
                    continue;
                }

                if (!_IsCopyrightNoticeStart(line))
                {
                    continue;
                }

                string candidate = line.ToString();
                if (candidate.Equals("Copyright", StringComparison.OrdinalIgnoreCase)
                    || candidate.Equals("©", StringComparison.Ordinal)
                    || candidate.Equals("(c)", StringComparison.OrdinalIgnoreCase)
                    || candidate.Contains("<year>", StringComparison.OrdinalIgnoreCase)
                    || candidate.Contains("<owner>", StringComparison.OrdinalIgnoreCase)
                    || candidate.Contains("[yyyy]", StringComparison.OrdinalIgnoreCase)
                    || candidate.Contains("[name of copyright owner]", StringComparison.OrdinalIgnoreCase)
                    || !_IsValidSingleLineHolder(candidate))
                {
                    continue;
                }

                return candidate;
            }

            return null;
        }

        /// <summary>Whether a trimmed line begins with a genuine copyright notice rather than an enumerated license
        /// clause such as Apache-2.0 clause <c>(c) You must retain…</c>.</summary>
        /// <param name="line">The trimmed line.</param>
        /// <returns><see langword="true"/> for <c>Copyright …</c>, <c>© …</c>, or <c>(c) &lt;year&gt; …</c>.</returns>
        private static bool _IsCopyrightNoticeStart(ReadOnlySpan<char> line)
        {
            if (line.StartsWith("Copyright", StringComparison.OrdinalIgnoreCase))
            {
                return line.Length > "Copyright".Length && (char.IsWhiteSpace(line[9]) || line[9] is ':' or '©' or '(');
            }

            if (line.StartsWith("©", StringComparison.Ordinal))
            {
                return line.Length > 1;
            }

            if (line.StartsWith("(c)", StringComparison.OrdinalIgnoreCase))
            {
                ReadOnlySpan<char> after = line[3..].TrimStart();
                return !after.IsEmpty && char.IsAsciiDigit(after[0]);
            }

            return false;
        }

        /// <summary>Whether an extracted copyright line is free of control, line-separator, bidirectional, and unpaired
        /// surrogate characters and fits within 1,024 Unicode scalar values.</summary>
        /// <param name="candidate">The trimmed candidate line.</param>
        /// <returns><see langword="true"/> when safe as a <see cref="LicenseEntry.Holder"/>.</returns>
        private static bool _IsValidSingleLineHolder(string candidate)
        {
            int scalars = 0;
            ReadOnlySpan<char> remaining = candidate;
            while (!remaining.IsEmpty)
            {
                System.Buffers.OperationStatus status = Rune.DecodeFromUtf16(remaining, out Rune rune,
                    out int consumed);
                if (status != System.Buffers.OperationStatus.Done)
                {
                    return false;
                }

                scalars++;
                if (scalars > 1024
                    || Rune.GetUnicodeCategory(rune) == UnicodeCategory.Control
                    || rune.Value is 0x2028 or 0x2029
                    || rune.Value is (>= 0x202A and <= 0x202E) or (>= 0x2066 and <= 0x2069))
                {
                    return false;
                }

                remaining = remaining[consumed..];
            }

            return scalars > 0;
        }

        /// <summary>The facts line of a project path.</summary>
        /// <param name="facts">The lines.</param>
        /// <param name="projectPath">The full project path, or <see langword="null"/>.</param>
        /// <returns>The line, or <see langword="null"/>.</returns>
        private static ProjectFacts? _FindFacts(IReadOnlyList<ProjectFacts> facts, string? projectPath)
        {
            if (projectPath is null)
            {
                return null;
            }

            string full = Path.GetFullPath(projectPath);
            foreach (ProjectFacts item in facts)
            {
                if (string.Equals(Path.GetFullPath(item.Path), full, AssetsGraph.PathComparison))
                {
                    return item;
                }
            }

            return null;
        }

        /// <summary>A stated value (trimmed), or <see langword="null"/> for empty or white space.</summary>
        /// <param name="value">The value.</param>
        /// <returns>The value or <see langword="null"/>.</returns>
        private static string? _Known(string? value) => string.IsNullOrWhiteSpace(value)
            ? null
            : value.Trim();

        /// <summary>A link that is an absolute http or https address with a host, no userinfo, and no whitespace,
        /// control, or bidirectional characters; anything else is omitted.</summary>
        /// <param name="value">The value.</param>
        /// <returns>The link or <see langword="null"/>.</returns>
        private static string? _WebLink(string? value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return null;
            }

            int scalars = 0;
            ReadOnlySpan<char> remaining = value;
            while (!remaining.IsEmpty)
            {
                System.Buffers.OperationStatus status = Rune.DecodeFromUtf16(remaining, out Rune rune,
                    out int consumed);
                if (status != System.Buffers.OperationStatus.Done)
                {
                    return null;
                }

                scalars++;
                if (scalars > 2048
                    || Rune.IsWhiteSpace(rune)
                    || Rune.GetUnicodeCategory(rune) == UnicodeCategory.Control
                    || rune.Value is 0x2028 or 0x2029
                    || rune.Value is (>= 0x202A and <= 0x202E) or (>= 0x2066 and <= 0x2069))
                {
                    return null;
                }

                remaining = remaining[consumed..];
            }

            if (!Uri.TryCreate(value, UriKind.Absolute, out Uri? uri)
                || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
                || string.IsNullOrEmpty(uri.Host)
                || !string.IsNullOrEmpty(uri.UserInfo))
            {
                return null;
            }

            int schemeEnd = value.IndexOf("://", StringComparison.Ordinal);
            if (schemeEnd < 0)
            {
                return null;
            }

            ReadOnlySpan<char> afterScheme = value.AsSpan(schemeEnd + 3);
            int authorityEnd = afterScheme.IndexOfAny('/', '?', '#');
            ReadOnlySpan<char> authority = authorityEnd < 0
                ? afterScheme
                : afterScheme[..authorityEnd];
            return !authority.IsEmpty && !authority.Contains('@')
                ? value
                : null;
        }

        #endregion
    }
}
