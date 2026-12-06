// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Generators;

/// <summary>
/// Roslyn incremental source generator for the typed custom-text overloads of <c>MutField</c>: for the partial struct
/// marked with
/// <c>[CustomTextLadders]</c> it emits <c>AppendWithCustomText</c>, <c>PrependWithCustomText</c>,
/// <c>InsertAfterWithCustomText</c>,
/// and the <c>Lazy</c> forms of the three, each for 1 to 9 text parts (81 overloads including the explicit-input lazy
/// forms).
/// <para>
/// <b>Why generated:</b> every overload follows one template (ask the packet whether anyone reads the text; if not,
/// call the plain
/// method; otherwise capture the parts as a value tuple and defer the formatting with <c>LazyString.FormatLazy</c> and
/// a static
/// lambda). Written by hand it was 54 bodies of about 1 700 lines that a maintainer had to keep in step; here a new
/// arity or a fix
/// lands in one template. The overloads exist as an arity ladder instead of a <c>params</c> array because a params
/// array allocates
/// on every call and boxes value-type arguments before the packet could say that nobody reads the text.
/// </para>
/// <para>
/// Thread safety: stateless; the pipeline value is an immutable record, so several instances may run in one compiler
/// invocation.
/// </para>
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class MutFieldLadderGenerator : IIncrementalGenerator
{
    #region Constants

    /// <summary>Fully-qualified metadata name of the marker attribute, used with
    /// <c>ForAttributeWithMetadataName</c>.</summary>
    private const string _FqnAttribute = "NetworkInspector.Core.Fields.CustomTextLaddersAttribute";

    /// <summary>The number of text parts of the largest overload; the smallest has one.</summary>
    private const int _MaxArity = 9;

    /// <summary>The cref that every overload but the first inherits its remarks from.</summary>
    private const string _RemarksCref = "AppendWithCustomText{T0}(FieldId, FieldValue, T0)";

    #endregion

    #region Tracking names

    /// <summary>Stable tracking names of the pipeline stages; tests assert the caching through them.</summary>
    public static class TrackingNames
    {
        /// <summary>Tracking name for the extraction of the <see cref="LadderTarget"/> of the marked struct.</summary>
        public const string LadderTarget = nameof(LadderTarget);
    }

    #endregion

    #region Overload kinds

    /// <summary>One of the six overload families: where the field goes, and whether it is a lazy container.</summary>
    /// <param name="Method">The base name, for example <c>AppendLazy</c>.</param>
    /// <param name="Summary">The summary sentence before the part count.</param>
    /// <param name="Lazy">Whether the family appends a lazy container and takes a populator.</param>
    /// <param name="Exception">The text of the <c>FieldAppendException</c> doc entry.</param>
    private sealed record Kind(string Method, string Summary, bool Lazy, string Exception);

    /// <summary>Exception text of the families that cannot fail on the anchor.</summary>
    private const string _ExceptionMax = "The packet holds the maximum number of fields.";

    /// <summary>Exception text of the insert-after families, which fail when this field is the root.</summary>
    private const string _ExceptionRoot = "This field is the root, or the packet holds the maximum number of fields.";

    /// <summary>The six families, in the order of the generated file.</summary>
    private static readonly Kind[] _Kinds =
    [
        new("Append", "Appends a field as the last child of this field", false, _ExceptionMax),
        new("Prepend", "Prepends a field as the first child of this field", false, _ExceptionMax),
        new("InsertAfter", "Inserts a field right after this field, as its next sibling", false, _ExceptionRoot),
        new("AppendLazy", "Appends a lazy container as the last child of this field "
            + "(see <see cref=\"AppendLazy(FieldId, FieldValue, LazyPopulator)\"/>)",
            true, _ExceptionMax),
        new("PrependLazy", "Prepends a lazy container as the first child "
            + "(see <see cref=\"PrependLazy(FieldId, FieldValue, LazyPopulator)\"/>)",
            true, _ExceptionMax),
        new("InsertAfterLazy", "Inserts a lazy container right after this field "
            + "(see <see cref=\"InsertAfterLazy(FieldId, FieldValue, LazyPopulator)\"/>)",
            true, _ExceptionRoot),
    ];

    #endregion

    #region Pipeline

    /// <summary>
    /// Initializes the incremental pipeline: <c>ForAttributeWithMetadataName</c> finds the marked struct, so the
    /// extraction runs
    /// only when that struct changes, and the output depends on nothing else.
    /// </summary>
    /// <param name="context">The initialization context of the generator.</param>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValuesProvider<LadderTarget> provider = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                _FqnAttribute,
                predicate: static (node, _) => node is StructDeclarationSyntax,
                transform: static (ctx, _) => _Extract((INamedTypeSymbol)ctx.TargetSymbol))
            .WithTrackingName(TrackingNames.LadderTarget);

        context.RegisterSourceOutput(provider, static (spc, target) =>
        {
            string hintName = Invariant($"{target.Namespace.Replace('.', '_')}_{target.TypeName}.CustomTextLadders.g.cs");
            spc.AddSource(hintName, SourceText.From(_Generate(target), Encoding.UTF8));
        });
    }

    /// <summary>Reads what the generated partial declaration must repeat from the marked struct.</summary>
    /// <param name="symbol">The marked struct.</param>
    /// <returns>The immutable description of the struct; no symbol or syntax node is kept, so the cache does not root
    /// the compilation.</returns>
    private static LadderTarget _Extract(INamedTypeSymbol symbol) => new(
        symbol.ContainingNamespace.ToDisplayString(),
        symbol.Name,
        symbol.DeclaredAccessibility == Accessibility.Public
            ? "public"
            : "internal",
        symbol.IsReadOnly,
        symbol.IsRefLikeType);

    #endregion

    #region Emission

    /// <summary>Generates the partial declaration with all overloads.</summary>
    /// <param name="target">The struct to fill.</param>
    /// <returns>The source text of the generated file.</returns>
    private static string _Generate(LadderTarget target)
    {
        StringBuilder sb = new();
        sb.AppendLine("// <auto-generated/>");
        sb.AppendLine("// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information.");
        sb.AppendLine();
        sb.AppendLine("#nullable enable");
        sb.AppendLine();
        sb.AppendLine(Invariant($"namespace {target.Namespace};"));
        sb.AppendLine();
        sb.Append(target.Accessibility);
        sb.Append(target.IsReadOnly ? " readonly" : string.Empty);
        sb.Append(target.IsRefLike ? " ref" : string.Empty);
        sb.AppendLine(Invariant($" partial struct {target.TypeName}"));
        sb.AppendLine("{");

        bool first = true;
        foreach (Kind kind in _Kinds)
        {
            for (int arity = 1; arity <= _MaxArity; arity++)
            {
                if (!first)
                {
                    sb.AppendLine();
                }

                first = false;
                _EmitOverload(sb, kind, arity, explicitInput: false);
                if (kind.Lazy)
                {
                    sb.AppendLine();
                    _EmitOverload(sb, kind, arity, explicitInput: true);
                }
            }
        }

        sb.AppendLine("}");
        return sb.ToString();
    }

    /// <summary>Emits one overload with its documentation.</summary>
    /// <param name="sb">The writer.</param>
    /// <param name="kind">The overload family.</param>
    /// <param name="arity">The number of text parts, 1 to <see cref="_MaxArity"/>.</param>
    /// <param name="explicitInput">Whether to forward a separate input value and shared state to the lazy
    /// callback.</param>
    private static void _EmitOverload(StringBuilder sb, Kind kind, int arity, bool explicitInput)
    {
        string name = kind.Method + "WithCustomText";
        bool carriesRemarks = !kind.Lazy && kind.Method == "Append" && arity == 1;
        _EmitDocumentation(sb, kind, arity, carriesRemarks, explicitInput);

        // Signature: the type parameters T0..Tn-1, the field id and value, the parts, and the populator of a lazy
        // family.
        sb.Append("    public readonly global::NetworkInspector.Core.Fields.MutField ");
        sb.Append(name);
        sb.Append('<');
        for (int i = 0; i < arity; i++)
        {
            sb.Append(i == 0 ? string.Empty : ", ").Append('T').Append(i.ToString(CultureInfo.InvariantCulture));
        }

        sb.AppendLine(">(");
        sb.Append("        global::NetworkInspector.Core.Ids.FieldId fieldId, global::NetworkInspector.Core.Fields.FieldValue value");
        for (int i = 0; i < arity; i++)
        {
            string index = i.ToString(CultureInfo.InvariantCulture);
            sb.Append(", T").Append(index).Append(" arg").Append(index);
        }

        if (kind.Lazy)
        {
            sb.Append(", global::NetworkInspector.Core.Protocols.LazyPopulator populator");
            if (explicitInput)
            {
                sb.Append(", in global::NetworkInspector.Core.Fields.FieldValue input, object? shared");
            }
        }

        sb.AppendLine(")");
        sb.AppendLine("    {");

        // Step 1: nobody reads the text, so append without it and capture nothing.
        string plainArguments = kind.Lazy
            ? "fieldId, value, populator"
            : "fieldId, value";
        string inputs = explicitInput ? ", in input, shared" : string.Empty;
        sb.AppendLine("        if (!Packet.WantsCustomText(fieldId))");
        sb.AppendLine("        {");
        sb.AppendLine(Invariant($"            return {kind.Method}({plainArguments}{inputs});"));
        sb.AppendLine("        }");
        sb.AppendLine();

        // Step 2: capture the parts as one value tuple (one part: the part itself) and defer the formatting. The
        // formatter is a
        // static lambda: no closure, no per-call delegate; the parts are joined without separators in the invariant
        // culture.
        sb.AppendLine("        global::NetworkInspector.Core.Fields.LazyString text = global::NetworkInspector.Core.Fields.LazyString.FormatLazy(");
        sb.AppendLine(Invariant($"            {_State(arity)},"));
        sb.AppendLine(
            Invariant($"            static s => string.Create(global::System.Globalization.CultureInfo.InvariantCulture, $\"{_Template(arity)}\"));"));
        string textArguments = kind.Lazy
            ? "fieldId, value, text, populator"
            : "fieldId, value, text";
        sb.AppendLine(Invariant($"        return {name}({textArguments}{inputs});"));
        sb.AppendLine("    }");
    }

    /// <summary>The value tuple of the parts, or the part itself for one part.</summary>
    /// <param name="arity">The number of parts.</param>
    /// <returns>For example <c>arg0</c> or <c>(arg0, arg1)</c>.</returns>
    private static string _State(int arity)
    {
        if (arity == 1)
        {
            return "arg0";
        }

        return "(" + string.Join(", ", Enumerable.Range(0, arity).Select(static i => "arg" + i.ToString(CultureInfo
            .InvariantCulture))) + ")";
    }

    /// <summary>The interpolated-string body that joins the parts without separators.</summary>
    /// <param name="arity">The number of parts.</param>
    /// <returns>For example <c>{s}</c> or <c>{s.Item1}{s.Item2}</c>.</returns>
    private static string _Template(int arity)
    {
        if (arity == 1)
        {
            return "{s}";
        }

        return string.Concat(Enumerable.Range(1, arity).Select(static i => "{s.Item" + i.ToString(CultureInfo.InvariantCulture)
            + "}"));
    }

    /// <summary>Emits the XML documentation of one overload.</summary>
    /// <param name="sb">The writer.</param>
    /// <param name="kind">The overload family.</param>
    /// <param name="arity">The number of text parts.</param>
    /// <param name="carriesRemarks">
    /// Whether this overload holds the remarks that every other overload inherits (the first of the append family).
    /// </param>
    /// <param name="explicitInput">Whether the overload carries explicit callback input and shared state.</param>
    private static void _EmitDocumentation(StringBuilder sb, Kind kind, int arity, bool carriesRemarks,
        bool explicitInput)
    {
        string parts = arity == 1
            ? "1 part"
            : arity.ToString(CultureInfo.InvariantCulture) + " parts";
        if (carriesRemarks)
        {
            sb.AppendLine("    /// <summary>");
            sb.AppendLine("    /// Appends a field as the last child of this field, with a custom display text made of one part. The part is converted with");
            sb.AppendLine("    /// <c>ToString</c> in the invariant culture, and the text is built lazily on first read.");
            sb.AppendLine("    /// </summary>");
        }
        else
        {
            sb.AppendLine(Invariant($"    /// <summary>{kind.Summary}, with a custom display text made of {parts}.</summary>"));
        }

        for (int i = 0; i < arity; i++)
        {
            string index = i.ToString(CultureInfo.InvariantCulture);
            string suffix = carriesRemarks
                ? "; any type."
                : ".";
            sb.AppendLine(Invariant($"    /// <typeparam name=\"T{index}\">Type of <paramref name=\"arg{index}\"/>{suffix}</typeparam>"));
        }

        sb.AppendLine(kind.Lazy
            ? "    /// <param name=\"fieldId\">The registered field of the container.</param>"
            : "    /// <param name=\"fieldId\">The registered field; an id of another stack is not detected.</param>");
        sb.AppendLine(kind.Lazy
            ? "    /// <param name=\"value\">The container's value (typically <see cref=\"FieldValue.None\"/>); copied into the packet.</param>"
            : "    /// <param name=\"value\">The value to store; copied into the packet.</param>");
        for (int i = 0; i < arity; i++)
        {
            string index = i.ToString(CultureInfo.InvariantCulture);
            string number = (i + 1).ToString(CultureInfo.InvariantCulture);
            sb.AppendLine(Invariant($"    /// <param name=\"arg{index}\">Text part {number}.</param>"));
        }

        if (kind.Lazy)
        {
            sb.AppendLine("    /// <param name=\"populator\">The callback that creates the child fields on demand; called at most once.</param>");
            if (explicitInput)
            {
                sb.AppendLine("    /// <param name=\"input\">The value passed to the callback in Build and Skip.</param>");
                sb.AppendLine("    /// <param name=\"shared\">Optional shared immutable state for the callback.</param>");
            }
            sb.AppendLine("    /// <returns>The cursor of the new lazy container.</returns>");
        }
        else
        {
            sb.AppendLine(
                "    /// <returns>The cursor of the new field; see <see cref=\"Append(FieldId, FieldValue)\"/> for the cursor in Skip mode.</returns>");
        }

        sb.AppendLine(Invariant($"    /// <exception cref=\"FieldAppendException\">{kind.Exception}</exception>"));
        if (!carriesRemarks)
        {
            sb.AppendLine(Invariant($"    /// <inheritdoc cref=\"{_RemarksCref}\" path=\"/remarks\"/>"));
            return;
        }

        foreach (string line in _RemarksLines)
        {
            sb.AppendLine(line);
        }
    }

    /// <summary>The shared remarks of all overloads, carried by the first overload of the append family.</summary>
    private static readonly string[] _RemarksLines =
    [
        "    /// <remarks>",
        "    /// <b>Shared by every typed overload</b> of <c>AppendWithCustomText</c>, <c>PrependWithCustomText</c>,",
        "    /// <c>InsertAfterWithCustomText</c>, and the <c>Lazy</c> forms of the three, each for 1 to 9 text parts <c>arg0</c> … <c>arg8</c>.",
        "    /// <para>",
        "    /// The overload asks <see cref=\"WantsCustomText\"/> first. When nobody reads the text, the field is appended without text and",
        "    /// the arguments are neither captured nor formatted: the call allocates nothing for them. Otherwise the parts are captured",
        "    /// by value in one tuple and joined without separators when the text is first read (each part through <c>ToString</c> or",
        "    /// the type's invariant-culture formatting); a part that is a mutable reference object is read at that moment, not at the",
        "    /// append. The formatter is a static lambda, so no closure and no per-call delegate exist.",
        "    /// </para>",
        "    /// <para>",
        "    /// Cost when the text is wanted: one small object that holds the tuple (see <see cref=\"LazyString.FormatLazy{TState}\"/>); the string",
        "    /// is allocated on first read. Parse thread only before the packet is sealed. A <c>Lazy</c> form also takes a",
        "    /// <see cref=\"LazyPopulator\"/> and optionally separate input and shared state "
        + "(see <see cref=\"AppendLazy(FieldId, FieldValue, LazyPopulator)\"/>) and returns the cursor of the lazy container.",
        "    /// </para>",
        "    /// <para>",
        "    /// Rejected: a <c>params object[]</c> overload, which allocates the array and boxes every value-type part on every call,",
        "    /// even when nobody reads the text.",
        "    /// </para>",
        "    /// </remarks>",
    ];

    #endregion
}
