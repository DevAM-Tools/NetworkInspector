// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>
/// Compiles small C# sources into assemblies with Roslyn, so that tests can build exactly the plugin shapes they need
/// (entry
/// types that list or do not list the interface, dummy higher-tier contracts, private dependencies) without a project
/// per
/// shape. The references are the runtime's trusted platform assemblies plus the contract and Core assemblies of the
/// test
/// process. Stateless; thread-safe.
/// </summary>
internal static class TestAssemblyCompiler
{
    #region Public API

    /// <summary>Compiles <paramref name="source"/> and writes the result to <paramref name="path"/>.</summary>
    /// <param name="path">Output file; its folder is created when missing.</param>
    /// <param name="assemblyName">Assembly name.</param>
    /// <param name="source">C# source text (language version 12).</param>
    /// <param name="extraReferences">Paths of additional assemblies the source references.</param>
    /// <param name="kind">Output kind; a net module has metadata but no assembly manifest.</param>
    /// <param name="resources">Embedded resources (name and content), or <see langword="null"/> for none.</param>
    /// <param name="informationalVersion">When set, the assembly gets this <c>[AssemblyInformationalVersion]</c> (the
    /// version of a
    /// plugin is an assembly attribute, so one test project cannot stand for plugins of several versions).</param>
    /// <returns>The output path.</returns>
    /// <exception cref="InvalidOperationException">The source does not compile; the message lists the
    /// diagnostics.</exception>
    internal static string Compile(string path, string assemblyName, string source,
        IReadOnlyList<string>? extraReferences = null,
        OutputKind kind = OutputKind.DynamicallyLinkedLibrary, IReadOnlyList<(string Name, byte[] Content)>? resources =
            null,
        string? informationalVersion = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
        CSharpParseOptions parse = new(LanguageVersion.CSharp12);
        List<SyntaxTree> trees = [CSharpSyntaxTree.ParseText(source, parse)];
        if (informationalVersion is not null)
        {
            trees.Add(CSharpSyntaxTree.ParseText(
                "[assembly: System.Reflection.AssemblyInformationalVersion(" + SymbolDisplay.FormatLiteral(informationalVersion, quote: true) + ")]", parse));
        }

        CSharpCompilation compilation = CSharpCompilation.Create(assemblyName, trees, _References(extraReferences),
            new CSharpCompilationOptions(kind, nullableContextOptions: NullableContextOptions.Enable));

        EmitResult result;
        using (FileStream stream = File.Create(path))
        {
            List<ResourceDescription> manifest = [];
            foreach ((string name, byte[] content) in resources ?? [])
            {
                manifest.Add(new ResourceDescription(name, () => new MemoryStream(content), isPublic: true));
            }

            result = compilation.Emit(stream, manifestResources: manifest);
        }

        if (!result.Success)
        {
            File.Delete(path);
            throw new InvalidOperationException(
                "Test assembly " + assemblyName + " does not compile:\n"
                + string.Join('\n', result.Diagnostics.Where(static d => d.Severity == DiagnosticSeverity.Error)));
        }

        return path;
    }

    #endregion

    #region Private helpers

    // Framework facades plus the assemblies a plugin source needs; computed per call (compilation is rare and cold).
    private static List<MetadataReference> _References(IReadOnlyList<string>? extraReferences)
    {
        List<MetadataReference> references = [];
        string trusted = AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string ?? string.Empty;
        foreach (string file in trusted.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            string name = Path.GetFileNameWithoutExtension(file);
            if (name.StartsWith("System.", StringComparison.Ordinal) || name is "System" or "netstandard" or "mscorlib")
            {
                references.Add(MetadataReference.CreateFromFile(file));
            }
        }

        references.Add(MetadataReference.CreateFromFile(typeof(IPlugin).Assembly.Location));
        references.Add(MetadataReference.CreateFromFile(typeof(IPluginModule).Assembly.Location));
        references.Add(MetadataReference.CreateFromFile(typeof(PluginKind).Assembly.Location));
        references.Add(MetadataReference.CreateFromFile(typeof(StackBuilder).Assembly.Location));
        references.Add(MetadataReference.CreateFromFile(typeof(SettingsRegistrar).Assembly.Location));
        references.Add(MetadataReference.CreateFromFile(typeof(LimitValue).Assembly.Location));
        references.Add(MetadataReference.CreateFromFile(typeof(Timestamp).Assembly.Location));
        foreach (string extra in extraReferences ?? [])
        {
            references.Add(MetadataReference.CreateFromFile(extra));
        }

        return references;
    }

    #endregion
}
