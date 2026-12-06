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
    private const long _MaxBytes = 16L * 1024 * 1024;

    /// <summary>The name of the override file in messages when no file was given.</summary>
    private const string _DefaultOverridesName = "licenses.overrides.json";

    /// <summary>The holder of the runtime entries.</summary>
    private const string _RuntimeHolder = ".NET Foundation and Contributors";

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

            try
            {
                File.Delete(options.OutputFile);
            }
            catch (DirectoryNotFoundException)
            {
                // Collection can fail before the output directory is created.
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                errors.WriteLine(string.Concat(options.OutputFile, " : error NILIC003: ", exception.Message));
            }

            return 1;
        }

        return 0;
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
            if (options.PackageInputsFile is not null)
            {
                File.WriteAllLines(options.PackageInputsFile, _PackageInputs);
            }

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
            if (facts.LicenseFile is not null && stated?.TextFile is null)
            {
                if (!_TryResolveInside(folder, facts.LicenseFile, out licenseFile))
                {
                    _Error("NILIC002", string.Concat(node.Name, " ", node.Version, ": license file '", facts.LicenseFile, "' leaves the package folder."));
                    return;
                }
            }

            string? license = stated?.License ?? facts.LicenseExpression ?? (facts.LicenseFile is not null
                ? "custom"
                : null);
            string? holder = stated?.Holder ?? facts.Copyright ?? facts.Authors;
            string? link = _WebLink(stated?.Link ?? facts.ProjectUrl ?? facts.LicenseUrl);
            _AddDetermined(_DependencyKind, node.Name, node.Version, license, holder, stated, licenseFile, link, node
                .RequiredBy, self: false, folder);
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
        private void _AddDetermined(LicenseEntryKind kind, string name, string version, string? license, string? holder,
            LicenseOverride? stated,
            string? licenseFile, string? link, string? requiredBy, bool self, string? packageFolder = null)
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
            else if (!_Texts.TryGet(license!, holder!, out text)) // Non-null: checked above.
            {
                _Unknown(name, version, "text", self);
                return;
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

        /// <summary>The first package root that holds the package's nuspec.</summary>
        /// <param name="node">The package.</param>
        /// <param name="folder">The package folder.</param>
        /// <returns><see langword="true"/> when found.</returns>
        private bool _TryFindPackageFolder(ClosureNode node, [NotNullWhen(true)] out string? folder)
        {
            string relative = node.PackagePath ?? string.Concat(node.Name.ToLowerInvariant(), "/", node.Version
                .ToLowerInvariant());
            foreach (string root in _Graph!.PackageRoots) // Non-null: inputs were read.
            {
                string candidate = Path.GetFullPath(Path.Join(root, relative));
                if (File.Exists(Path.Join(candidate, string.Concat(node.Name.ToLowerInvariant(), ".nuspec"))))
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
        /// a shipped
        /// binary. Mitigation — resolve, then compare with the folder plus a separator, and refuse before any open.
        /// Rejected —
        /// reading and checking the content. Residual risk — a symbolic link inside the package folder (NuGet
        /// extraction creates
        /// none).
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
            if (root is not null)
            {
                _PackageInputs.Add(path);
            }
            if (root is not null && !ConfinedFile.IsInside(file, root))
            {
                _Error(code, string.Concat(path, ": the license text leaves its permitted folder."));
                return false;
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

            using MemoryStream input = new(bytes);
            using StreamReader reader = new(input, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            text = reader.ReadToEnd();
            if (text.Length == 0)
            {
                _Error("NILIC003", string.Concat(path, ": the text is empty."));
                return false;
            }

            return true;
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

        /// <summary>A link that is an absolute http or https address; anything else is no link.</summary>
        /// <param name="value">The value.</param>
        /// <returns>The link or <see langword="null"/>.</returns>
        private static string? _WebLink(string? value) =>
            value is not null
            && value.Length <= 2048
            && Uri.TryCreate(value, UriKind.Absolute, out Uri? uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
                ? value
                : null;

        #endregion
    }
}
