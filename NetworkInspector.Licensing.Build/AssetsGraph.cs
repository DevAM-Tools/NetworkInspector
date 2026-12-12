// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing.Build;

/// <summary>One shipped library of the closure, in walk order.</summary>
/// <param name="Name">The package id or project name.</param>
/// <param name="Version">The resolved version.</param>
/// <param name="IsProject">Whether it is a project of the build.</param>
/// <param name="ProjectPath">The full path of the project file, for a project.</param>
/// <param name="PackagePath">The package folder relative to a package root, for a package.</param>
/// <param name="RequiredBy">The direct reference through which it was first reached; <see langword="null"/> for a
/// direct reference.</param>
internal sealed record ClosureNode(string Name, string Version, bool IsProject, string? ProjectPath,
    string? PackagePath, string? RequiredBy);

/// <summary>
/// The restore graph of one project and target: libraries with their type, dependencies, shipped files, and location,
/// the direct
/// packages and project references, and the package roots. Immutable after <see cref="TryLoad"/>; not shared between
/// threads.
/// </summary>
/// <remarks>
/// The assets file is restore's own output for this project, not external input; its size follows the dependency graph,
/// so it
/// is parsed whole (MaxDepth 64 guards against a damaged file). Format: NuGet assets file version 4 (targets,
/// libraries,
/// project, packageFolders).
/// </remarks>
internal sealed class AssetsGraph
{
    #region Model

    /// <summary>One library of the target.</summary>
    /// <param name="Name">The id.</param>
    /// <param name="Version">The version.</param>
    /// <param name="IsProject">Whether its type is <c>project</c>.</param>
    /// <param name="Dependencies">The ids it depends on.</param>
    /// <param name="Ships">Whether it ships a file (a project always does).</param>
    /// <param name="PackagePath">The package folder relative to a root.</param>
    /// <param name="ProjectPath">The full project path.</param>
    private sealed record Library(string Name, string Version, bool IsProject, IReadOnlyList<string> Dependencies,
        bool Ships,
        string? PackagePath, string? ProjectPath);

    /// <summary>The asset groups whose files ship with the application.</summary>
    private static readonly string[] _ShippedGroups = ["runtime", "native", "runtimeTargets", "resource", "contentFiles"];

    /// <summary>The comparison of file paths on this system.</summary>
    internal static StringComparison PathComparison { get; } = OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase
        : StringComparison.Ordinal;

    /// <summary>The libraries by id (NuGet resolves one version per id in a target).</summary>
    private readonly Dictionary<string, Library> _Libraries;

    /// <summary>The direct package ids.</summary>
    private readonly IReadOnlyList<string> _DirectPackages;

    /// <summary>The full paths of the direct project references.</summary>
    private readonly IReadOnlyList<string> _DirectProjects;

    /// <summary>Creates the graph from its parts.</summary>
    /// <param name="libraries">The libraries by id.</param>
    /// <param name="directPackages">The direct packages.</param>
    /// <param name="directProjects">The direct project references.</param>
    /// <param name="packageRoots">The package roots, the given one first.</param>
    private AssetsGraph(Dictionary<string, Library> libraries, IReadOnlyList<string> directPackages,
        IReadOnlyList<string> directProjects, IReadOnlyList<string> packageRoots)
    {
        _Libraries = libraries;
        _DirectPackages = directPackages;
        _DirectProjects = directProjects;
        PackageRoots = packageRoots;
    }

    /// <summary>The package roots to look in: the one given on the command line, then <c>packageFolders</c> of the
    /// file.</summary>
    internal IReadOnlyList<string> PackageRoots { get; }

    #endregion

    #region Loading

    /// <summary>Loads the graph of one target.</summary>
    /// <param name="assetsFile">The <c>project.assets.json</c>.</param>
    /// <param name="targetFramework">The target framework key.</param>
    /// <param name="runtimeIdentifier">The runtime identifier, or <see langword="null"/>.</param>
    /// <param name="packagesRoot">The first package root.</param>
    /// <param name="graph">The graph when the method returns <see langword="true"/>.</param>
    /// <param name="problem"><c>{file}: {problem}</c> when it returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> for a readable file with the target.</returns>
    internal static bool TryLoad(string assetsFile, string targetFramework, string? runtimeIdentifier,
        string packagesRoot,
        [NotNullWhen(true)] out AssetsGraph? graph, [NotNullWhen(false)] out string? problem)
    {
        graph = null;
        if (!File.Exists(assetsFile))
        {
            problem = string.Concat(assetsFile, ": the file was not found.");
            return false;
        }

        try
        {
            using FileStream stream = File.OpenRead(assetsFile);
            using JsonDocument document = JsonDocument.Parse(stream, new JsonDocumentOptions { MaxDepth = 64 });
            return _TryRead(document.RootElement, assetsFile, targetFramework, runtimeIdentifier, packagesRoot,
                out graph, out problem);
        }
        catch (JsonException exception)
        {
            problem = string.Concat(assetsFile, ": not valid JSON: ", exception.Message);
            return false;
        }
        catch (Exception exception) when (exception is InvalidOperationException or KeyNotFoundException)
        {
            // A member of an unexpected JSON kind (GetString on an object): a damaged assets file.
            problem = string.Concat(assetsFile, ": unexpected content: ", exception.Message);
            return false;
        }
    }

    /// <summary>Reads the parts of the document.</summary>
    /// <param name="root">The root object.</param>
    /// <param name="assetsFile">The file, for messages.</param>
    /// <param name="targetFramework">The target framework key.</param>
    /// <param name="runtimeIdentifier">The runtime identifier, or <see langword="null"/>.</param>
    /// <param name="packagesRoot">The first package root.</param>
    /// <param name="graph">The graph.</param>
    /// <param name="problem">The problem.</param>
    /// <returns><see langword="true"/> when the target exists.</returns>
    private static bool _TryRead(JsonElement root, string assetsFile, string targetFramework, string? runtimeIdentifier,
        string packagesRoot,
        [NotNullWhen(true)] out AssetsGraph? graph, [NotNullWhen(false)] out string? problem)
    {
        graph = null;
        string targetKey = runtimeIdentifier is null
            ? targetFramework
            : string.Concat(targetFramework, "/", runtimeIdentifier);
        if (!root.TryGetProperty("targets", out JsonElement targets) || !targets.TryGetProperty(targetKey,
            out JsonElement target))
        {
            problem = string.Concat(assetsFile, ": no target ", targetKey);
            return false;
        }

        // The project folder anchors the relative msbuildProject paths of the libraries.
        JsonElement project = root.GetProperty("project");
        JsonElement restore = project.GetProperty("restore");
        string projectFolder = Path.GetDirectoryName(restore.GetProperty("projectPath").GetString() ?? string.Empty) ?? string
            .Empty;
        JsonElement libraries = root.TryGetProperty("libraries", out JsonElement found)
            ? found
            : default;

        Dictionary<string, Library> byName = new(StringComparer.OrdinalIgnoreCase);
        foreach (JsonProperty entry in target.EnumerateObject())
        {
            Library library = _ReadLibrary(entry, libraries, projectFolder);
            byName[library.Name] = library;
        }

        graph = new AssetsGraph(byName, _ReadDirectPackages(project, targetFramework), _ReadDirectProjects(restore,
            targetFramework),
            _PackageRoots(root, packagesRoot));
        problem = null;
        return true;
    }

    /// <summary>One library of the target with its location from <c>libraries</c>.</summary>
    /// <param name="entry">The target member <c>"{name}/{version}"</c>.</param>
    /// <param name="libraries">The <c>libraries</c> object, or <see langword="default"/>.</param>
    /// <param name="projectFolder">The folder of the restored project.</param>
    /// <returns>The library.</returns>
    private static Library _ReadLibrary(JsonProperty entry, JsonElement libraries, string projectFolder)
    {
        int slash = entry.Name.IndexOf('/', StringComparison.Ordinal);
        string name = slash < 0
            ? entry.Name
            : entry.Name[..slash];
        string version = slash < 0
            ? string.Empty
            : entry.Name[(slash + 1)..];
        bool isProject = entry.Value.TryGetProperty("type", out JsonElement type) && type.GetString() == "project";

        List<string> dependencies = [];
        if (entry.Value.TryGetProperty("dependencies", out JsonElement dependencyObject))
        {
            foreach (JsonProperty dependency in dependencyObject.EnumerateObject())
            {
                dependencies.Add(dependency.Name);
            }

            dependencies.Sort(StringComparer.Ordinal);
        }

        // Location: a package folder relative to a root, or a project path relative to the restored project's folder.
        string? packagePath = null;
        string? projectPath = null;
        if (libraries.ValueKind == JsonValueKind.Object && libraries.TryGetProperty(entry.Name,
            out JsonElement library))
        {
            if (isProject && library.TryGetProperty("msbuildProject", out JsonElement msbuildProject))
            {
                projectPath = Path.GetFullPath(Path.Join(projectFolder, msbuildProject.GetString()));
            }
            else if (library.TryGetProperty("path", out JsonElement path))
            {
                packagePath = path.GetString();
            }
        }

        return new Library(name, version, isProject, dependencies, isProject || _Ships(entry.Value), packagePath,
            projectPath);
    }

    /// <summary>Whether a package ships a file: one entry in a shipped group whose path does not end in
    /// <c>/_._</c> and that is not a design-only <c>contentFiles</c> entry (<c>buildAction=None</c> with
    /// <c>copyToOutput=false</c>).</summary>
    /// <param name="library">The target entry of the package.</param>
    /// <returns><see langword="true"/> when the package ships.</returns>
    private static bool _Ships(JsonElement library)
    {
        foreach (string group in _ShippedGroups)
        {
            if (!library.TryGetProperty(group, out JsonElement files) || files.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            foreach (JsonProperty file in files.EnumerateObject())
            {
                if (_IsShippedFile(group, file))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Classifies one asset-group file entry as shipped or non-shipped.</summary>
    /// <param name="group">The target asset group name (for example <c>runtime</c> or <c>contentFiles</c>).</param>
    /// <param name="file">The file entry property from <c>project.assets.json</c>.</param>
    /// <returns><see langword="true"/> when the file contributes to the shipped output.</returns>
    private static bool _IsShippedFile(string group, JsonProperty file)
    {
        if (file.Name.EndsWith("/_._", StringComparison.Ordinal))
        {
            return false;
        }

        if (string.Equals(group, "contentFiles", StringComparison.Ordinal)
            && file.Value.ValueKind == JsonValueKind.Object
            && file.Value.TryGetProperty("buildAction", out JsonElement action)
            && action.ValueKind == JsonValueKind.String
            && string.Equals(action.GetString(), "None", StringComparison.OrdinalIgnoreCase)
            && (!file.Value.TryGetProperty("copyToOutput", out JsonElement copy)
                || copy.ValueKind != JsonValueKind.True))
        {
            return false;
        }

        return true;
    }

    /// <summary>The direct packages of the target framework.</summary>
    /// <param name="project">The <c>project</c> object.</param>
    /// <param name="targetFramework">The target framework.</param>
    /// <returns>The packages in file order.</returns>
    private static List<string> _ReadDirectPackages(JsonElement project, string targetFramework)
    {
        List<string> packages = [];
        if (project.TryGetProperty("frameworks", out JsonElement frameworks)
            && frameworks.TryGetProperty(targetFramework, out JsonElement framework)
            && framework.TryGetProperty("dependencies", out JsonElement dependencies))
        {
            foreach (JsonProperty dependency in dependencies.EnumerateObject())
            {
                packages.Add(dependency.Name);
            }
        }

        return packages;
    }

    /// <summary>The full paths of the direct project references of the target framework.</summary>
    /// <param name="restore">The <c>project.restore</c> object.</param>
    /// <param name="targetFramework">The target framework.</param>
    /// <returns>The paths in file order.</returns>
    private static List<string> _ReadDirectProjects(JsonElement restore, string targetFramework)
    {
        List<string> projects = [];
        if (restore.TryGetProperty("frameworks", out JsonElement frameworks)
            && frameworks.TryGetProperty(targetFramework, out JsonElement framework)
            && framework.TryGetProperty("projectReferences", out JsonElement references))
        {
            foreach (JsonProperty reference in references.EnumerateObject())
            {
                projects.Add(Path.GetFullPath(reference.Name));
            }
        }

        return projects;
    }

    /// <summary>The package roots: the given one, then the <c>packageFolders</c> of the file.</summary>
    /// <param name="root">The root object.</param>
    /// <param name="packagesRoot">The given root.</param>
    /// <returns>The roots without duplicates.</returns>
    private static List<string> _PackageRoots(JsonElement root, string packagesRoot)
    {
        List<string> roots = [packagesRoot];
        if (root.TryGetProperty("packageFolders", out JsonElement folders))
        {
            foreach (JsonProperty folder in folders.EnumerateObject())
            {
                string trimmed = folder.Name.TrimEnd('\\', '/');
                if (!roots.Exists(existing => string.Equals(existing.TrimEnd('\\', '/'), trimmed, PathComparison)))
                {
                    roots.Add(trimmed);
                }
            }
        }

        return roots;
    }

    #endregion

    #region Walk

    /// <summary>The name of the tool project, which a repository project references only to order the build; it never
    /// ships.</summary>
    private const string _ToolProjectName = "NetworkInspector.Licensing.Build";

    /// <summary>Lists the shipped closure breadth-first from the direct references.</summary>
    /// <param name="sharedProjects">Full paths of references provided by the host: they and their closure are left
    /// out.</param>
    /// <param name="ignoredProjects">Full paths of references that ship nothing: not seeds.</param>
    /// <returns>The shipped libraries in walk order, each once.</returns>
    internal IReadOnlyList<ClosureNode> Walk(IReadOnlyList<string> sharedProjects,
        IReadOnlyList<string> ignoredProjects)
    {
        HashSet<string> excluded = _Excluded(sharedProjects);

        // PrivateAssets controls propagation to consumers. A private metapackage can bring shipped dependencies into
        // this target.
        List<Library> seeds = [];
        List<string> packages = [.. _DirectPackages];
        packages.Sort(StringComparer.Ordinal);
        foreach (string name in packages)
        {
            if (_Libraries.TryGetValue(name, out Library? library))
            {
                seeds.Add(library);
            }
        }

        List<string> projects = [.. _DirectProjects];
        projects.Sort(StringComparer.Ordinal);
        foreach (string path in projects)
        {
            if (_Contains(sharedProjects, path) || _Contains(ignoredProjects, path))
            {
                continue;
            }

            Library? project = _ProjectAt(path);
            if (project is not null)
            {
                seeds.Add(project);
            }
        }

        return _BreadthFirst(seeds, excluded);
    }

    /// <summary>Breadth-first from the seeds in order; each library once; excluded ones neither listed nor
    /// walked.</summary>
    /// <param name="seeds">The seeds in order.</param>
    /// <param name="excluded">The excluded library ids.</param>
    /// <returns>The shipped libraries in walk order.</returns>
    private List<ClosureNode> _BreadthFirst(List<Library> seeds, HashSet<string> excluded)
    {
        List<ClosureNode> nodes = [];
        HashSet<string> visited = new(StringComparer.OrdinalIgnoreCase);
        Queue<(Library Library, string? RequiredBy)> queue = new();
        foreach (Library seed in seeds)
        {
            if (!excluded.Contains(seed.Name) && visited.Add(seed.Name))
            {
                queue.Enqueue((seed, null));
            }
        }

        while (queue.Count > 0)
        {
            (Library library, string? requiredBy) = queue.Dequeue();
            if (library.Ships)
            {
                nodes.Add(new ClosureNode(library.Name, library.Version, library.IsProject, library.ProjectPath, library
                    .PackagePath, requiredBy));
            }

            // Everything first reached through a seed names that seed as the reference that brought it.
            string via = requiredBy ?? library.Name;
            foreach (string dependency in library.Dependencies)
            {
                if (_Libraries.TryGetValue(dependency, out Library? next) && !excluded.Contains(next.Name) && visited
                    .Add(next.Name))
                {
                    queue.Enqueue((next, via));
                }
            }
        }

        return nodes;
    }

    /// <summary>Every library reachable from a shared project (itself included), plus every tool project
    /// library.</summary>
    /// <param name="sharedProjects">The shared project paths.</param>
    /// <returns>The excluded ids.</returns>
    private HashSet<string> _Excluded(IReadOnlyList<string> sharedProjects)
    {
        HashSet<string> excluded = new(StringComparer.OrdinalIgnoreCase);
        Queue<Library> queue = new();
        foreach (string path in sharedProjects)
        {
            Library? shared = _ProjectAt(path);
            if (shared is not null && excluded.Add(shared.Name))
            {
                queue.Enqueue(shared);
            }
        }

        while (queue.Count > 0)
        {
            foreach (string dependency in queue.Dequeue().Dependencies)
            {
                if (_Libraries.TryGetValue(dependency, out Library? next) && excluded.Add(next.Name))
                {
                    queue.Enqueue(next);
                }
            }
        }

        foreach (Library library in _Libraries.Values)
        {
            if (library.IsProject && string.Equals(library.Name, _ToolProjectName, StringComparison.OrdinalIgnoreCase))
            {
                _ = excluded.Add(library.Name);
            }
        }

        return excluded;
    }

    /// <summary>The project library whose project file is <paramref name="path"/>.</summary>
    /// <param name="path">A full project path.</param>
    /// <returns>The library, or <see langword="null"/>.</returns>
    private Library? _ProjectAt(string path)
    {
        string full = Path.GetFullPath(path);
        foreach (Library library in _Libraries.Values)
        {
            if (library.IsProject && library.ProjectPath is not null && string.Equals(library.ProjectPath, full,
                PathComparison))
            {
                return library;
            }
        }

        return null;
    }

    /// <summary>Whether a list of paths holds a path (system comparison, full paths).</summary>
    /// <param name="paths">The list.</param>
    /// <param name="path">The path.</param>
    /// <returns><see langword="true"/> when it holds it.</returns>
    private static bool _Contains(IReadOnlyList<string> paths, string path)
    {
        string full = Path.GetFullPath(path);
        foreach (string candidate in paths)
        {
            if (string.Equals(Path.GetFullPath(candidate), full, PathComparison))
            {
                return true;
            }
        }

        return false;
    }

    #endregion
}
