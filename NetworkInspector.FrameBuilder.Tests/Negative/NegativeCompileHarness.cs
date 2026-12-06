// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Negative;

/// <summary>
/// In-process Roslyn compile harness used by the negative-compile tests.
/// Each snippet is an embedded resource that is wrapped into a tiny C# program
/// referencing the FrameBuilder assembly; the harness returns the resulting
/// diagnostics so a negative test can assert that compilation produced only
/// composition errors, and the positive control that it produced none.
/// </summary>
/// <remarks>
/// Thread-safety: stateless. The cached <see cref="MetadataReference"/>
/// list is built once and read concurrently — safe because the underlying
/// Roslyn references are immutable.
/// </remarks>
internal static class NegativeCompileHarness
{
    #region Snippet wrapper

    /// <summary>Common preamble injected before every snippet.</summary>
    private const string _SnippetPreamble =
        "using System;\n" +
        "using NetworkInspector.FrameBuilder;\n" +
        "using NetworkInspector.FrameBuilder.Constants;\n" +
        "using NetworkInspector.Values;\n" +
        "internal static class _NegativeProgram\n" +
        "{\n" +
        "    private static readonly MacAddress _Dst = MacAddress.FromBytes(new byte[]{1,2,3,4,5,6});\n" +
        "    private static readonly MacAddress _Src = MacAddress.FromBytes(new byte[]{7,8,9,10,11,12});\n" +
        "    private static readonly IPv4Address _SrcIp = new IPv4Address(0x0A000001);\n" +
        "    private static readonly IPv4Address _DstIp = new IPv4Address(0x0A000002);\n" +
        "    internal static void Run()\n" +
        "    {\n";

    /// <summary>Common epilogue closing the wrapper class and method.</summary>
    private const string _SnippetEpilogue = "    }\n}\n";

    #endregion

    #region Snippet compilation

    /// <summary>References used for every snippet compilation; built once per test process and never changed.</summary>
    private static readonly MetadataReference[] _References = _BuildReferences();

    /// <summary>Loads the snippet resource, wraps it in the preamble and epilogue, compiles it and returns Roslyn
    /// diagnostics.</summary>
    /// <param name="snippetResourceName">File name the embedded snippet resource name ends with.</param>
    /// <returns>Every diagnostic of the emit, errors and warnings; empty when the snippet compiles cleanly.</returns>
    /// <exception cref="InvalidOperationException">No embedded resource ends with
    /// <paramref name="snippetResourceName"/>.</exception>
    internal static IReadOnlyList<Diagnostic> Compile(string snippetResourceName)
    {
        string body = _LoadSnippet(snippetResourceName);
        string source = _SnippetPreamble + body + _SnippetEpilogue;

        SyntaxTree tree = CSharpSyntaxTree.ParseText(source);
        CSharpCompilationOptions options = new(
            outputKind: OutputKind.DynamicallyLinkedLibrary,
            optimizationLevel: OptimizationLevel.Debug,
            allowUnsafe: true);

        CSharpCompilation compilation = CSharpCompilation.Create(
            assemblyName: "NetworkInspector.FrameBuilder.NegativeSnippets",
            syntaxTrees: [tree],
            references: _References,
            options: options);

        // Emit to a discardable stream so we observe the *full* diagnostic
        // surface (compilation.GetDiagnostics() alone misses some emit-time
        // checks; for our generic-constraint cases either path suffices).
        using MemoryStream stream = new();
        EmitResult result = compilation.Emit(stream);
        return result.Diagnostics;
    }

    /// <summary>Reads an embedded snippet resource by simple file name.</summary>
    /// <param name="snippetResourceName">File name the manifest resource name ends with (ordinal comparison).</param>
    /// <returns>The snippet text.</returns>
    /// <exception cref="InvalidOperationException">No embedded resource ends with
    /// <paramref name="snippetResourceName"/>.</exception>
    private static string _LoadSnippet(string snippetResourceName)
    {
        Assembly asm = typeof(NegativeCompileHarness).Assembly;
        string fullName = asm.GetManifestResourceNames()
            .FirstOrDefault(n => n.EndsWith(snippetResourceName, StringComparison.Ordinal))
            ?? throw new InvalidOperationException(
                Invariant($"Embedded snippet '{snippetResourceName}' not found in {asm.FullName}."));
        using Stream s = asm.GetManifestResourceStream(fullName)!;
        using StreamReader reader = new(s);
        return reader.ReadToEnd();
    }

    /// <summary>Builds the metadata reference set: BCL + FrameBuilder + Values.</summary>
    /// <returns>One reference per non-dynamic assembly loaded in the test process that has a file on disk.</returns>
    private static MetadataReference[] _BuildReferences()
    {
        // Pull in everything currently loaded in the test process; this gives
        // us all transitive BCL assemblies the snippet needs without having
        // to enumerate them by hand.
        List<MetadataReference> refs = [];
        foreach (Assembly loaded in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (loaded.IsDynamic)
            {
                continue;
            }
            // IL3000: tests do not run as a single-file app; suppressing the warning is safe.
#pragma warning disable IL3000
            string? location = loaded.Location;
#pragma warning restore IL3000
            if (string.IsNullOrEmpty(location) || !File.Exists(location))
            {
                continue;
            }
            refs.Add(MetadataReference.CreateFromFile(location));
        }
        return [.. refs];
    }

    #endregion
}
