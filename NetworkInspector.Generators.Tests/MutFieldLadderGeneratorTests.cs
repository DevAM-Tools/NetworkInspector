// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Generators.Tests;

/// <summary>
/// Tests for <see cref="MutFieldLadderGenerator"/>: the generated overload set, that it compiles against the members it
/// calls, the
/// merge with the hand-written partial declaration, and the incremental caching of the pipeline.
/// </summary>
internal sealed class MutFieldLadderGeneratorTests
{
    #region Stubs and helpers

    /// <summary>The arities every family must have: 1 to 9 text parts.</summary>
    private static readonly int[] _Arities = [1, 2, 3, 4, 5, 6, 7, 8, 9];

    /// <summary>The name of the text-part parameter at <paramref name="index"/>.</summary>
    /// <param name="index">Zero-based part index.</param>
    /// <returns>For example <c>arg0</c>.</returns>
    private static string _ArgName(int index) => string.Create(System.Globalization.CultureInfo.InvariantCulture,
        $"arg{index}");

    /// <summary>
    /// The smallest set of types the generated overloads compile against: the ids, the value, the lazy text, the
    /// populator, the
    /// packet question, and the plain members that every family calls. Namespaces match the ones the generator emits.
    /// </summary>
    private const string _Stubs = """
        using System;
        namespace NetworkInspector.Core.Ids { public readonly struct FieldId { } }
        namespace NetworkInspector.Core.Errors { public sealed class FieldAppendException : Exception { } }
        namespace NetworkInspector.Core.Protocols { public readonly ref struct LazyContext { } public delegate int LazyPopulator(in LazyContext context); }
        namespace NetworkInspector.Core.Fields
        {
            using NetworkInspector.Core.Ids;
            using NetworkInspector.Core.Protocols;

            [AttributeUsage(AttributeTargets.Struct)]
            internal sealed class CustomTextLaddersAttribute : Attribute { }

            public readonly struct FieldValue { }

            public readonly struct LazyString
            {
                public static LazyString FormatLazy<T>(T state, Func<T, string> formatter) => default;
            }

            public sealed class Packet
            {
                public bool WantsCustomText(FieldId fieldId) => true;
            }

            [CustomTextLadders]
            public readonly ref partial struct MutField
            {
                public Packet Packet => new();
                public MutField Append(FieldId f, FieldValue v) => this;
                public MutField Prepend(FieldId f, FieldValue v) => this;
                public MutField InsertAfter(FieldId f, FieldValue v) => this;
                public MutField AppendLazy(FieldId f, FieldValue v, LazyPopulator p) => this;
                public MutField AppendLazy(FieldId f, FieldValue v, LazyPopulator p, in FieldValue input, object? shared) => this;
                public MutField PrependLazy(FieldId f, FieldValue v, LazyPopulator p) => this;
                public MutField PrependLazy(FieldId f, FieldValue v, LazyPopulator p, in FieldValue input, object? shared) => this;
                public MutField InsertAfterLazy(FieldId f, FieldValue v, LazyPopulator p) => this;
                public MutField InsertAfterLazy(FieldId f, FieldValue v, LazyPopulator p, in FieldValue input, object? shared) => this;
                public MutField AppendWithCustomText(FieldId f, FieldValue v, LazyString t) => this;
                public MutField PrependWithCustomText(FieldId f, FieldValue v, LazyString t) => this;
                public MutField InsertAfterWithCustomText(FieldId f, FieldValue v, LazyString t) => this;
                public MutField AppendLazyWithCustomText(FieldId f, FieldValue v, LazyString t, LazyPopulator p) => this;
                public MutField AppendLazyWithCustomText(FieldId f, FieldValue v, LazyString t, LazyPopulator p, in FieldValue input, object? shared) => this;
                public MutField PrependLazyWithCustomText(FieldId f, FieldValue v, LazyString t, LazyPopulator p) => this;
                public MutField PrependLazyWithCustomText(FieldId f, FieldValue v, LazyString t, LazyPopulator p, in FieldValue input, object? shared) => this;
                public MutField InsertAfterLazyWithCustomText(FieldId f, FieldValue v, LazyString t, LazyPopulator p) => this;
                public MutField InsertAfterLazyWithCustomText(FieldId f, FieldValue v, LazyString t, LazyPopulator p,
                    in FieldValue input, object? shared) => this;
            }
        }
        """;

    /// <summary>Builds a compilation of <paramref name="sources"/> against the trusted platform references.</summary>
    /// <param name="sources">The source texts of the compilation.</param>
    /// <returns>The compilation.</returns>
    private static CSharpCompilation _Compile(params string[] sources)
    {
        string platform = (string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!;
        MetadataReference[] references = platform
            .Split(Path.PathSeparator)
            .Select(static p => (MetadataReference)MetadataReference.CreateFromFile(p))
            .ToArray();
        return CSharpCompilation.Create(
            "LadderTestAssembly",
            sources.Select(static s => CSharpSyntaxTree.ParseText(s)),
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    }

    /// <summary>Runs the generator once and returns the updated compilation, its generator diagnostics, and the run
    /// result.</summary>
    /// <param name="compilation">The input compilation.</param>
    /// <returns>The updated compilation, the diagnostics the generator reported, and the generator run
    /// result.</returns>
    private static (Compilation Updated, GeneratorRunResult Result) _Run(Compilation compilation)
    {
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new MutFieldLadderGenerator());
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out Compilation updated, out _);
        return (updated, driver.GetRunResult().Results[0]);
    }

    /// <summary>The generic <c>...WithCustomText</c> overloads of the stub struct in
    /// <paramref name="compilation"/>.</summary>
    /// <param name="compilation">A compilation that contains the stub <c>MutField</c>.</param>
    /// <returns>The generic overloads, in declaration order.</returns>
    private static IMethodSymbol[] _Ladders(Compilation compilation) =>
        compilation.GetTypeByMetadataName("NetworkInspector.Core.Fields.MutField")!
            .GetMembers()
            .OfType<IMethodSymbol>()
            .Where(static m => m.IsGenericMethod && m.Name.EndsWith("WithCustomText", StringComparison.Ordinal))
            .ToArray();

    #endregion

    #region Generated overload set

    [Test]
    public async Task GeneratesOneFileWithTheMarkedTypeInTheHintName()
    {
        (_, GeneratorRunResult result) = _Run(_Compile(_Stubs));

        await Assert.That(result.GeneratedSources.Length).IsEqualTo(1);
        await Assert.That(result.GeneratedSources[0].HintName).IsEqualTo("NetworkInspector_Core_Fields_MutField.CustomTextLadders.g.cs");
        await Assert.That(result.Diagnostics.Length).IsEqualTo(0);
    }

    [Test]
    public async Task GeneratesNineArities_ForEachOfTheSixFamilies()
    {
        (Compilation updated, _) = _Run(_Compile(_Stubs));

        IMethodSymbol[] ladders = _Ladders(updated);
        string[] families =
        [
            "AppendWithCustomText", "PrependWithCustomText", "InsertAfterWithCustomText",
            "AppendLazyWithCustomText", "PrependLazyWithCustomText", "InsertAfterLazyWithCustomText",
        ];

        await Assert.That(ladders.Length).IsEqualTo(81);
        foreach (string family in families)
        {
            int[] arities = ladders.Where(m => m.Name == family).Select(static m => m.TypeParameters.Length).Order()
                .ToArray();
            int[] expected = family.Contains("Lazy", StringComparison.Ordinal) ? [.. _Arities, .. _Arities] : _Arities;
            await Assert.That(arities).IsEquivalentTo(expected);
        }
    }

    [Test]
    public async Task EveryOverloadForwardsPartsAndItsDeclaredLazyInputsInOrder()
    {
        (Compilation updated, _) = _Run(_Compile(_Stubs));

        foreach (IMethodSymbol method in _Ladders(updated))
        {
            int arity = method.TypeParameters.Length;
            bool lazy = method.Name.Contains("Lazy", StringComparison.Ordinal);
            bool explicitInput = method.Parameters[^1].Name == "shared";
            int expectedParameters = 2 + arity + (lazy ? 1 : 0) + (explicitInput ? 2 : 0);
            string[] parameterNames = method.Parameters.Select(static p => p.Name).ToArray();

            await Assert.That(method.Parameters.Length).IsEqualTo(expectedParameters);
            await Assert.That(parameterNames[0]).IsEqualTo("fieldId");
            await Assert.That(parameterNames[1]).IsEqualTo("value");
            await Assert.That(parameterNames[2]).IsEqualTo("arg0");
            await Assert.That(parameterNames[1 + arity]).IsEqualTo(_ArgName(arity - 1));
            if (lazy)
            {
                await Assert.That(parameterNames[2 + arity]).IsEqualTo("populator");
            }
            if (explicitInput)
            {
                await Assert.That(parameterNames[^2]).IsEqualTo("input");
                await Assert.That(method.Parameters[^2].RefKind).IsEqualTo(RefKind.In);
            }
        }
    }

    [Test]
    public async Task GeneratedCode_CompilesWithoutErrorsAgainstTheMembersItCalls()
    {
        (Compilation updated, _) = _Run(_Compile(_Stubs));

        Diagnostic[] errors = updated.GetDiagnostics().Where(static d => d.Severity == DiagnosticSeverity.Error)
            .ToArray();

        await Assert.That(errors.Length).IsEqualTo(0)
            .Because(string.Join(Environment.NewLine, errors.Select(static e => e.GetMessage(System.Globalization
                .CultureInfo.InvariantCulture))));
    }

    [Test]
    public async Task GeneratedSource_StartsWithTheAutoGeneratedMarkerAndEnablesNullable()
    {
        (_, GeneratorRunResult result) = _Run(_Compile(_Stubs));

        string source = result.GeneratedSources[0].SourceText.ToString();

        await Assert.That(source).StartsWith("// <auto-generated/>");
        await Assert.That(source).Contains("#nullable enable");
    }

    [Test]
    public async Task OneAndTwoPartOverloads_CaptureThePartDirectlyAndAsOneTuple()
    {
        (_, GeneratorRunResult result) = _Run(_Compile(_Stubs));

        string source = result.GeneratedSources[0].SourceText.ToString();

        await Assert.That(source).Contains("            arg0,\r\n".Replace("\r\n", Environment.NewLine));
        await Assert.That(source).Contains("(arg0, arg1),");
        await Assert.That(source).Contains("$\"{s}\"");
        await Assert.That(source).Contains("$\"{s.Item1}{s.Item2}\"");
    }

    [Test]
    public async Task NineParts_JoinNineTupleItemsInOrder()
    {
        (_, GeneratorRunResult result) = _Run(_Compile(_Stubs));

        string source = result.GeneratedSources[0].SourceText.ToString();

        await Assert.That(source).Contains("{s.Item1}{s.Item2}{s.Item3}{s.Item4}{s.Item5}{s.Item6}{s.Item7}{s.Item8}{s.Item9}");
    }

    #endregion

    #region Marker handling

    [Test]
    public async Task WithoutTheMarker_NothingIsGenerated()
    {
        const string source = """
            namespace Plain { public readonly partial struct Unmarked { } }
            """;

        (_, GeneratorRunResult result) = _Run(_Compile(source));

        await Assert.That(result.GeneratedSources.Length).IsEqualTo(0);
    }

    [Test]
    public async Task ADifferentNamespaceAndAccessibilityAreRepeatedInTheDeclaration()
    {
        // The marker lives in its own namespace here, so the generator must match it by metadata name, not by short
        // name.
        const string source = """
            namespace NetworkInspector.Core.Fields { internal sealed class CustomTextLaddersAttribute : System.Attribute { } }
            namespace Other.Place
            {
                [NetworkInspector.Core.Fields.CustomTextLadders]
                internal partial struct Holder { }
            }
            """;

        (_, GeneratorRunResult result) = _Run(_Compile(source));

        string generated = result.GeneratedSources[0].SourceText.ToString();

        await Assert.That(result.GeneratedSources[0].HintName).IsEqualTo("Other_Place_Holder.CustomTextLadders.g.cs");
        await Assert.That(generated).Contains("namespace Other.Place;");
        await Assert.That(generated).Contains("internal partial struct Holder");
    }

    #endregion

    #region Incremental caching

    [Test]
    public async Task AnUnrelatedSyntaxTree_ReusesTheCachedExtractionStep()
    {
        CSharpCompilation compilation = _Compile(_Stubs);
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            [new MutFieldLadderGenerator().AsSourceGenerator()],
            driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None,
                trackIncrementalGeneratorSteps: true));
        driver = driver.RunGenerators(compilation);

        // An edit that does not touch the marked struct must not re-run the extraction.
        driver = driver.RunGenerators(compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText("namespace Unrelated { internal sealed class Bystander { } }")));

        GeneratorRunResult run = driver.GetRunResult().Results[0];
        bool cached = run.TrackedSteps[MutFieldLadderGenerator.TrackingNames.LadderTarget]
            .SelectMany(static step => step.Outputs)
            .All(static output => output.Reason is IncrementalStepRunReason.Cached or IncrementalStepRunReason
                .Unchanged);

        await Assert.That(cached).IsTrue().Because("the extraction output has structural equality, so an unrelated edit leaves it cached");
    }

    [Test]
    public async Task TwoRunsOverTheSameInput_ProduceTheSameSourceText()
    {
        (_, GeneratorRunResult first) = _Run(_Compile(_Stubs));
        (_, GeneratorRunResult second) = _Run(_Compile(_Stubs));

        Microsoft.CodeAnalysis.Text.SourceText one = first.GeneratedSources[0].SourceText;
        Microsoft.CodeAnalysis.Text.SourceText two = second.GeneratedSources[0].SourceText;

        await Assert.That(one.ToString()).IsEqualTo(two.ToString()).Because("the generator is deterministic");
    }

    #endregion
}
