// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing.Tests.Helpers;

/// <summary>One shared framework argument (<c>name=version</c>) for <see cref="CollectorWorld"/>.</summary>
/// <param name="Name">The framework name.</param>
/// <param name="Version">The framework band.</param>
internal readonly record struct RuntimeFrameworkArg(string Name, string Version);

/// <summary>The result of one in-process collection.</summary>
/// <param name="ExitCode">0 written, 1 errors, 2 usage.</param>
/// <param name="Errors">The error lines.</param>
/// <param name="Inventory">The written inventory, or <see langword="null"/>.</param>
internal sealed record CollectorRun(int ExitCode, string Errors, LicenseInventory? Inventory);

/// <summary>
/// A synthetic build world in a temporary folder for <see cref="LicenseBuildCli.Run"/>: an assets file, package
/// folders with nuspecs, the facts files, assets, and overrides. Not thread-safe; one per test.
/// </summary>
internal sealed class CollectorWorld : IDisposable
{
    #region State

    /// <summary>One library of the synthetic target.</summary>
    private sealed record Library(string Name, string Version, bool IsProject, string[] Dependencies, string[] Files,
        string? PackagePathOverride, (string Path, string BuildAction, bool CopyToOutput)[] ContentFiles);

    /// <summary>The libraries of the target.</summary>
    private readonly List<Library> _Libraries = [];

    /// <summary>The direct packages with their suppressParent.</summary>
    private readonly List<(string Name, string Suppress)> _DirectPackages = [];

    /// <summary>The direct project references by name.</summary>
    private readonly List<string> _DirectProjects = [];

    /// <summary>The project facts lines.</summary>
    private readonly List<string> _ProjectLines = [];

    /// <summary>The asset lines.</summary>
    private readonly List<string> _AssetLines = [];

    /// <summary>Creates an empty world.</summary>
    internal CollectorWorld()
    {
        Root = Path.Join(TestRunTemp.Root, "ni-collector-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));
        _ = Directory.CreateDirectory(Path.Join(Root, "packages"));
        _ = Directory.CreateDirectory(Path.Join(Root, "app"));
        SelfLine = "self\t" + ProjectPath("App") + "\tExample.App\t1.0.0\tMIT\t\tCopyright (c) Example\t";
        TextsFolder = Texts;
    }

    /// <summary>The world's folder.</summary>
    internal string Root { get; }

    /// <summary>The package root.</summary>
    internal string Packages => Path.Join(Root, "packages");

    /// <summary>Optional package root override passed to <c>--packages</c>.</summary>
    internal string? PackagesRootOverride { get; set; }

    /// <summary>Optional path passed to <c>--package-inputs</c>.</summary>
    internal string? PackageInputsFile { get; set; }

    /// <summary>Optional path passed to <c>--notices-out</c>.</summary>
    internal string? NoticesOutputFile { get; set; }

    /// <summary>Standard texts folder passed to <c>--texts</c>.</summary>
    internal string TextsFolder { get; set; }

    /// <summary>The self facts line (8 columns); tests may replace it.</summary>
    internal string SelfLine { get; set; }

    /// <summary>The override file text, or <see langword="null"/> for no file.</summary>
    internal string? OverridesJson { get; set; }

    /// <summary>The target key written into the assets file.</summary>
    internal string TargetKey { get; set; } = "net10.0";

    /// <summary>The shipped standard texts of the repository.</summary>
    internal static string Texts => Path.Join(FixtureBuild.RepositoryRoot, "NetworkInspector.Licensing.Build", "texts");

    /// <summary>The full path of a synthetic project.</summary>
    /// <param name="name">The project name.</param>
    /// <returns>The path.</returns>
    internal string ProjectPath(string name) => Path.GetFullPath(Path.Join(Root, name, name + ".csproj"));

    #endregion

    #region Building the world

    /// <summary>Adds a package with its nuspec metadata and its shipped files.</summary>
    /// <param name="name">The id.</param>
    /// <param name="version">The version.</param>
    /// <param name="metadataXml">The nuspec elements inside metadata.</param>
    /// <param name="dependencies">The ids it depends on.</param>
    /// <param name="files">Its runtime files; default one dll; empty ships nothing.</param>
    /// <param name="packagePathOverride">Optional custom <c>libraries[key].path</c> value in assets JSON.</param>
    /// <param name="rawNuspecXml">Optional full nuspec XML replacing the generated wrapper.</param>
    /// <returns>This world.</returns>
    internal CollectorWorld Package(string name, string version, string metadataXml, string[]? dependencies = null,
        string[]? files = null, string? packagePathOverride = null, string? rawNuspecXml = null,
        (string Path, string BuildAction, bool CopyToOutput)[]? contentFiles = null)
    {
        _Libraries.Add(new Library(name, version, false, dependencies ?? [],
            files ?? ["lib/net10.0/" + name + ".dll"], packagePathOverride, contentFiles ?? []));
        string folder = PackageFolder(name, version);
        _ = Directory.CreateDirectory(folder);
        string xml = rawNuspecXml ?? (
            "<?xml version=\"1.0\"?><package xmlns=\"http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd\"><metadata><id>"
            + name + "</id><version>" + version + "</version>" + metadataXml + "</metadata></package>");
        File.WriteAllText(Path.Join(folder, name.ToLowerInvariant() + ".nuspec"), xml);
        return this;
    }

    /// <summary>The folder of a package.</summary>
    /// <param name="name">The id.</param>
    /// <param name="version">The version.</param>
    /// <returns>The folder.</returns>
    internal string PackageFolder(string name, string version) => Path.Join(Packages, name.ToLowerInvariant(), version
        .ToLowerInvariant());

    /// <summary>Adds a project library and, optionally, its facts line.</summary>
    /// <param name="name">The name.</param>
    /// <param name="dependencies">The ids it depends on.</param>
    /// <param name="factsLine">The facts columns after the path (Name, Version, License, LicenseFile, Holder, Link);
    /// <see langword="null"/> for none.</param>
    /// <returns>This world.</returns>
    internal CollectorWorld Project(string name, string[]? dependencies = null, string? factsLine = "default")
    {
        _Libraries.Add(new Library(name, "1.0.0", true, dependencies ?? [], [], null, []));
        if (factsLine is not null)
        {
            string columns = factsLine == "default"
                ? name + "\t1.0.0\tMIT\t\tCopyright (c) " + name + "\t"
                : factsLine;
            _ProjectLines.Add("project\t" + ProjectPath(name) + "\t" + columns);
        }

        return this;
    }

    /// <summary>Adds a direct package reference.</summary>
    /// <param name="name">The id.</param>
    /// <param name="suppressParent">The suppressParent value, empty for none.</param>
    /// <returns>This world.</returns>
    internal CollectorWorld Direct(string name, string suppressParent = "")
    {
        _DirectPackages.Add((name, suppressParent));
        return this;
    }

    /// <summary>Adds a direct project reference with an optional shared or ignore line.</summary>
    /// <param name="name">The project name.</param>
    /// <param name="line"><c>shared</c>, <c>ignore</c>, or <see langword="null"/>.</param>
    /// <returns>This world.</returns>
    internal CollectorWorld DirectProject(string name, string? line = null)
    {
        _DirectProjects.Add(name);
        if (line is not null)
        {
            _ProjectLines.Add(line + "\t" + ProjectPath(name));
        }

        return this;
    }

    /// <summary>Adds an asset line (7 columns after the kind are path, Name, Version, License, Holder, Link).</summary>
    /// <param name="textFile">The text file path.</param>
    /// <param name="columns">Name, Version, License, Holder, Link joined by tabs.</param>
    /// <returns>This world.</returns>
    internal CollectorWorld Asset(string textFile, string columns)
    {
        _AssetLines.Add("asset\t" + textFile + "\t" + columns);
        return this;
    }

    /// <summary>Adds a raw project facts line (for malformed input tests).</summary>
    /// <param name="line">The line.</param>
    /// <returns>This world.</returns>
    internal CollectorWorld RawProjectLine(string line)
    {
        _ProjectLines.Add(line);
        return this;
    }

    #endregion

    #region Running

    /// <summary>The output file of a run.</summary>
    internal string Output => Path.Join(Root, "obj", "NetworkInspector.Licenses.json");

    /// <summary>Writes the inputs and runs the collector through the public CLI entry point.</summary>
    /// <param name="kind">The self kind.</param>
    /// <param name="frameworks">The runtime frameworks.</param>
    /// <returns>The exit code, the error text, and the inventory when written.</returns>
    internal CollectorRun Run(LicenseEntryKind kind = LicenseEntryKind.Application,
        params RuntimeFrameworkArg[] frameworks)
    {
        string assets = Path.Join(Root, "app", "project.assets.json");
        File.WriteAllText(assets, _AssetsJson());
        string self = Path.Join(Root, "self.tsv");
        File.WriteAllLines(self, ["#ni-license-facts 1", SelfLine]);
        string projects = Path.Join(Root, "projects.tsv");
        File.WriteAllLines(projects, ["#ni-license-facts 1", .. _ProjectLines]);
        string assetList = Path.Join(Root, "assets.tsv");
        File.WriteAllLines(assetList, ["#ni-license-assets 1", .. _AssetLines]);
        string overrides = Path.Join(Root, "app", "licenses.overrides.json");
        if (OverridesJson is not null)
        {
            File.WriteAllText(overrides, OverridesJson);
        }

        List<string> args =
        [
            "collect",
            "--assets", assets,
            "--tfm", "net10.0",
            "--packages", PackagesRootOverride ?? Packages,
            "--kind", kind.ToString(),
            "--self", self,
            "--projects", projects,
            "--assets-list", assetList,
            "--overrides", overrides,
            "--texts", TextsFolder,
            "--out", Output,
        ];
        if (PackageInputsFile is not null)
        {
            args.Add("--package-inputs");
            args.Add(PackageInputsFile);
        }

        if (NoticesOutputFile is not null)
        {
            args.Add("--notices-out");
            args.Add(NoticesOutputFile);
        }

        foreach (RuntimeFrameworkArg framework in frameworks)
        {
            args.Add("--framework");
            args.Add(framework.Name + "=" + framework.Version);
        }

        using StringWriter errors = new();
        int exit = LicenseBuildCli.Run([.. args], errors);
        LicenseInventory? inventory = null;
        if (exit == 0)
        {
            using FileStream stream = File.OpenRead(Output);
            _ = LicenseInventory.TryRead(stream, 16L << 20, out inventory, out _);
        }

        return new CollectorRun(exit, errors.ToString(), inventory);
    }

    /// <summary>The assets file of the world.</summary>
    /// <returns>The JSON text.</returns>
    private string _AssetsJson()
    {
        System.Text.Json.Nodes.JsonObject target = [];
        System.Text.Json.Nodes.JsonObject libraries = [];
        foreach (Library library in _Libraries)
        {
            string key = library.Name + "/" + library.Version;
            System.Text.Json.Nodes.JsonObject dependencies = [];
            foreach (string dependency in library.Dependencies)
            {
                dependencies[dependency] = "1.0.0";
            }

            System.Text.Json.Nodes.JsonObject runtime = [];
            foreach (string file in library.Files)
            {
                runtime[file] = new System.Text.Json.Nodes.JsonObject();
            }

            System.Text.Json.Nodes.JsonObject contentFiles = [];
            foreach ((string path, string buildAction, bool copyToOutput) in library.ContentFiles)
            {
                contentFiles[path] = new System.Text.Json.Nodes.JsonObject
                {
                    ["buildAction"] = buildAction,
                    ["copyToOutput"] = copyToOutput,
                };
            }

            System.Text.Json.Nodes.JsonObject entry = new()
            {
                ["type"] = library.IsProject ? "project" : "package",
                ["dependencies"] = dependencies,
                ["runtime"] = runtime,
            };
            if (contentFiles.Count > 0)
            {
                entry["contentFiles"] = contentFiles;
            }

            target[key] = entry;
            libraries[key] = library.IsProject
                ? new System.Text.Json.Nodes.JsonObject
                {
                    ["type"] = "project",
                    ["path"] = "../" + library.Name + "/" + library.Name + ".csproj",
                    ["msbuildProject"] = "../" + library.Name + "/" + library.Name + ".csproj",
                }
                : new System.Text.Json.Nodes.JsonObject
                {
                    ["type"] = "package",
                    ["path"] = library.PackagePathOverride
                        ?? (library.Name.ToLowerInvariant() + "/" + library.Version.ToLowerInvariant()),
                };
        }

        System.Text.Json.Nodes.JsonObject direct = [];
        foreach ((string name, string suppress) in _DirectPackages)
        {
            direct[name] = suppress.Length == 0
                ? new System.Text.Json.Nodes.JsonObject { ["target"] = "Package" }
                : new System.Text.Json.Nodes.JsonObject { ["target"] = "Package", ["suppressParent"] = suppress };
        }

        System.Text.Json.Nodes.JsonObject references = [];
        foreach (string name in _DirectProjects)
        {
            references[ProjectPath(name)] = new System.Text.Json.Nodes.JsonObject { ["projectPath"] = ProjectPath(name) };
        }

        System.Text.Json.Nodes.JsonObject document = new()
        {
            ["version"] = 4,
            ["targets"] = new System.Text.Json.Nodes.JsonObject { [TargetKey] = target },
            ["libraries"] = libraries,
            ["packageFolders"] = new System.Text.Json.Nodes.JsonObject(),
            ["project"] = new System.Text.Json.Nodes.JsonObject
            {
                ["restore"] = new System.Text.Json.Nodes.JsonObject
                {
                    ["projectPath"] = Path.Join(Root, "app", "App.csproj"),
                    ["frameworks"] = new System.Text.Json.Nodes.JsonObject
                    {
                        ["net10.0"] = new System.Text.Json.Nodes.JsonObject { ["projectReferences"] = references },
                    },
                },
                ["frameworks"] = new System.Text.Json.Nodes.JsonObject
                {
                    ["net10.0"] = new System.Text.Json.Nodes.JsonObject { ["dependencies"] = direct },
                },
            },
        };
        return document.ToJsonString();
    }

    /// <summary>Deletes the world's folder.</summary>
    public void Dispose()
    {
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }

    #endregion
}
