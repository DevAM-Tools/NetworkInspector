// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Generators;

/// <summary>
/// Warns when a prebuilt <c>LazyString</c> (<c>LazyString.FormatLazy</c> / <c>LazyString.Lazy</c>) is passed as the
/// custom-text argument of a <c>MutField</c> custom-text insert (NIGEN015), or when a <c>LazyPopulator</c> callback
/// captures an outer local or parameter (NIGEN016). Emits no source.
/// </summary>
/// <remarks>
/// Thread safety: this type is stateless. Multiple instances may run concurrently in one
/// compiler invocation.
/// </remarks>
[Generator(LanguageNames.CSharp)]
public sealed class LazyAppendDiagnostics : IIncrementalGenerator
{
    #region Diagnostics

    /// <summary>Diagnostic category shared by generator rules.</summary>
    private const string _DiagCategory = "NetworkInspector.Generators";

    /// <summary>Diagnostic emitted when a prebuilt <c>LazyString</c> is passed to a custom-text insert.</summary>
    private static readonly DiagnosticDescriptor _DiagLazyAppend = new(
        id: "NIGEN015",
        title: "Prebuilt LazyString passed to MutField custom-text append",
        messageFormat: "Pass format arguments to AppendWithCustomText so skip-tree can omit display-text allocation. "
            + "Do not wrap them in LazyString.FormatLazy first.",
        category: _DiagCategory,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    /// <summary>Diagnostic emitted when a <c>LazyPopulator</c> captures a caller local or parameter.</summary>
    private static readonly DiagnosticDescriptor _DiagCapture = new(
        id: "NIGEN016",
        title: "Lazy populator captures a local or parameter",
        messageFormat: "A lazy populator must not capture locals or parameters; pass per-packet data as the input value or the shared object",
        category: _DiagCategory,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    #endregion

    #region Public API

    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValuesProvider<Diagnostic?> diagnostics = context.SyntaxProvider
            .CreateSyntaxProvider(
                predicate: static (node, _) => IsCustomTextAppend(node),
                transform: static (ctx, _) => TryDiag(ctx.Node))
            .Where(static d => d is not null);

        context.RegisterSourceOutput(
            diagnostics,
            static (spc, d) => spc.ReportDiagnostic(d!)); // Invariant: Where filters out null diagnostics.

        IncrementalValuesProvider<Diagnostic?> captures = context.SyntaxProvider
            .CreateSyntaxProvider(
                predicate: static (node, _) => _IsLazyInsertInvocation(node),
                transform: static (ctx, token) => _CheckCapture((InvocationExpressionSyntax)ctx.Node, ctx.SemanticModel,
                    token))
            .Where(static diagnostic => diagnostic is not null);
        context.RegisterSourceOutput(
            captures,
            static (spc, diagnostic) => spc.ReportDiagnostic(
                diagnostic!)); // Invariant: Where filters out null diagnostics.
    }

    #endregion

    #region Predicate and transform

    /// <summary>
    /// True for the six <c>MutField</c> custom-text insert names with at least three arguments.
    /// Excludes <c>SetPacketInfo</c> by name.
    /// </summary>
    /// <param name="node">Candidate syntax node.</param>
    /// <returns><see langword="true"/> when <paramref name="node"/> is a matching custom-text invocation.</returns>
    internal static bool IsCustomTextAppend(SyntaxNode node)
    {
        if (node is not InvocationExpressionSyntax inv || inv.ArgumentList.Arguments.Count < 3)
        {
            return false;
        }

        string name = _SimpleName(inv.Expression);
        return name is "AppendWithCustomText"
            or "PrependWithCustomText"
            or "InsertAfterWithCustomText"
            or "AppendLazyWithCustomText"
            or "PrependLazyWithCustomText"
            or "InsertAfterLazyWithCustomText";
    }

    /// <summary>
    /// Returns NIGEN015 when the <c>customText</c> argument (index 2 on non-ladder overloads) is an invocation of
    /// <c>LazyString.FormatLazy</c> or <c>LazyString.Lazy</c> (receiver <c>LazyString</c>, optionally qualified by a
    /// <c>Fields</c> namespace). <c>SetPacketInfo</c> and ladder fragment overloads are not reported.
    /// </summary>
    /// <param name="node">Invocation matched by <see cref="IsCustomTextAppend"/>.</param>
    /// <returns>An NIGEN015 diagnostic, or <see langword="null"/> when allowed.</returns>
    internal static Diagnostic? TryDiag(SyntaxNode node)
    {
        if (node is not InvocationExpressionSyntax inv)
        {
            return null;
        }

        string name = _SimpleName(inv.Expression);
        bool isLazy = name is "AppendLazyWithCustomText"
            or "PrependLazyWithCustomText"
            or "InsertAfterLazyWithCustomText";
        int count = inv.ArgumentList.Arguments.Count;
        // Non-ladder customText sits at index 2: 3 arguments for eager overloads, 4 or 6 arguments for lazy overloads.
        if ((!isLazy && count != 3) || (isLazy && count is not (4 or 6)))
        {
            return null;
        }

        ArgumentSyntax textArg = inv.ArgumentList.Arguments[2];
        if (textArg.Expression is not InvocationExpressionSyntax inner)
        {
            return null;
        }

        string methodName = _SimpleName(inner.Expression);
        if (methodName is not ("FormatLazy" or "Lazy"))
        {
            return null;
        }

        if (!_IsLazyStringReceiver(inner.Expression))
        {
            return null;
        }

        return Diagnostic.Create(_DiagLazyAppend, textArg.GetLocation());
    }

    #endregion

    #region Populator captures

    /// <summary>Matches syntax invocations of any <c>MutField</c> lazy insert overload.</summary>
    /// <param name="node">Candidate syntax node.</param>
    /// <returns><see langword="true"/> when <paramref name="node"/> invokes a lazy insert name.</returns>
    private static bool _IsLazyInsertInvocation(SyntaxNode node) =>
        node is InvocationExpressionSyntax call
        && _SimpleName(call.Expression) is "AppendLazy"
            or "AppendLazyWithCustomText"
            or "PrependLazy"
            or "PrependLazyWithCustomText"
            or "InsertAfterLazy"
            or "InsertAfterLazyWithCustomText";

    /// <summary>
    /// Reports NIGEN016 when a <c>LazyPopulator</c> argument (inline lambda, anonymous method, non-static local
    /// function,
    /// or local delegate variable initialized with one) captures an outer local or parameter.
    /// </summary>
    /// <param name="call">Lazy insert invocation.</param>
    /// <param name="model">Semantic model for symbol and data-flow queries.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>An NIGEN016 diagnostic, or <see langword="null"/> when no disallowed capture exists.</returns>
    private static Diagnostic? _CheckCapture(
        InvocationExpressionSyntax call,
        SemanticModel model,
        System.Threading.CancellationToken token)
    {
        if (model.GetSymbolInfo(call, token).Symbol is not IMethodSymbol method
            || method.ContainingType.ToDisplayString() != "NetworkInspector.Core.Fields.MutField")
        {
            return null;
        }

        foreach (ArgumentSyntax argument in call.ArgumentList.Arguments)
        {
            ExpressionSyntax expr = _Unwrap(argument.Expression);
            if (model.GetTypeInfo(expr, token).ConvertedType?.ToDisplayString() != "NetworkInspector.Core.Protocols.LazyPopulator")
            {
                continue;
            }

            SyntaxNode? body = _ResolveCallbackBody(expr, model, token);
            if (body is not null && _CapturesOuterState(body, model))
            {
                return Diagnostic.Create(_DiagCapture, argument.Expression.GetLocation());
            }
        }

        return null;
    }

    /// <summary>Resolves an inline anonymous function, non-static local function, or local delegate variable to its
    /// syntax body.</summary>
    /// <param name="expr">Unwrapped expression converted to <c>LazyPopulator</c>.</param>
    /// <param name="model">Semantic model for symbol lookup.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>The anonymous function or local-function syntax node, or <see langword="null"/> when none
    /// applies.</returns>
    private static SyntaxNode? _ResolveCallbackBody(
        ExpressionSyntax expr,
        SemanticModel model,
        System.Threading.CancellationToken token)
    {
        if (expr is AnonymousFunctionExpressionSyntax anon)
        {
            return anon;
        }

        ISymbol? symbol = model.GetSymbolInfo(expr, token).Symbol;
        if (symbol is IMethodSymbol { MethodKind: MethodKind.LocalFunction, IsStatic: false } localFunc)
        {
            return localFunc.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(token);
        }

        if (symbol is ILocalSymbol local
            && local.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(token) is VariableDeclaratorSyntax
            {
                Initializer.Value: ExpressionSyntax init,
            })
        {
            ExpressionSyntax unwrappedInit = _Unwrap(init);
            if (unwrappedInit is AnonymousFunctionExpressionSyntax initAnon)
            {
                return initAnon;
            }

            if (model.GetSymbolInfo(unwrappedInit, token).Symbol is IMethodSymbol
                {
                    MethodKind: MethodKind.LocalFunction,
                    IsStatic: false,
                } initLocalFunc)
            {
                return initLocalFunc.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(token);
            }
        }

        return null;
    }

    /// <summary>Strips surrounding parentheses and explicit casts from an argument expression.</summary>
    /// <param name="expr">Expression to unwrap.</param>
    /// <returns>The underlying non-parenthesized, non-cast expression.</returns>
    private static ExpressionSyntax _Unwrap(ExpressionSyntax expr)
    {
        while (expr is ParenthesizedExpressionSyntax p)
        {
            expr = p.Expression;
        }

        return expr is CastExpressionSyntax c
            ? _Unwrap(c.Expression)
            : expr;
    }

    /// <summary>Checks whether <paramref name="body"/> captures any local or non-<c>this</c> parameter declared outside
    /// its span.</summary>
    /// <param name="body">Anonymous function or local-function statement syntax.</param>
    /// <param name="model">Semantic model for data-flow analysis.</param>
    /// <returns><see langword="true"/> when outer locals or parameters are captured.</returns>
    private static bool _CapturesOuterState(SyntaxNode body, SemanticModel model)
    {
        if (body is AnonymousFunctionExpressionSyntax anon)
        {
            DataFlowAnalysis? anonFlow = model.AnalyzeDataFlow(anon);
            return anonFlow is { Succeeded: true } && _ContainsOuterLocalOrParameter(anonFlow.CapturedInside, body);
        }

        if (body is LocalFunctionStatementSyntax local)
        {
            DataFlowAnalysis? localFlow = local.Body is not null
                ? model.AnalyzeDataFlow(local.Body)
                : local.ExpressionBody is not null
                    ? model.AnalyzeDataFlow(local.ExpressionBody.Expression)
                    : null;
            return localFlow is { Succeeded: true }
                && (_ContainsOuterLocalOrParameter(localFlow.ReadInside, body)
                    || _ContainsOuterLocalOrParameter(localFlow.WrittenInside, body)
                    || _ContainsOuterLocalOrParameter(localFlow.CapturedInside, body));
        }

        return false;
    }

    /// <summary>
    /// Returns whether any symbol in <paramref name="symbols"/> is a local or non-<c>this</c> parameter declared
    /// outside
    /// <paramref name="body"/>.
    /// </summary>
    /// <param name="symbols">Data-flow symbol set to inspect.</param>
    /// <param name="body">Enclosing callback syntax node.</param>
    /// <returns><see langword="true"/> when an outer local or parameter is referenced.</returns>
    private static bool _ContainsOuterLocalOrParameter(ImmutableArray<ISymbol> symbols, SyntaxNode body) =>
        symbols.Any(symbol =>
            (symbol is ILocalSymbol || symbol is IParameterSymbol { IsThis: false })
            && symbol.Locations.Any(location => location.SourceTree != body.SyntaxTree || !body.Span.Contains(location
                .SourceSpan)));

    #endregion

    #region Name helpers

    /// <summary>Extracts the terminal identifier name from an identifier, generic, or member-access
    /// expression.</summary>
    /// <param name="expression">Expression to inspect.</param>
    /// <returns>The simple identifier text, or empty string for unsupported syntax forms.</returns>
    private static string _SimpleName(ExpressionSyntax expression) => expression switch
    {
        IdentifierNameSyntax id => id.Identifier.ValueText,
        GenericNameSyntax g => g.Identifier.ValueText,
        MemberAccessExpressionSyntax ma => ma.Name.Identifier.ValueText,
        _ => string.Empty,
    };

    /// <summary>
    /// Checks by syntax whether <paramref name="expression"/> targets <c>LazyString</c> or <c>*.Fields.LazyString</c>.
    /// </summary>
    /// <param name="expression">Member-access expression of the inner invocation.</param>
    /// <returns><see langword="true"/> when the receiver matches <c>LazyString</c>.</returns>
    /// <remarks>
    /// Syntax-only on purpose: the analyzer runs without a semantic model so it stays cheap. A user type also named
    /// <c>LazyString</c> would match, which is the accepted false-positive trade-off.
    /// </remarks>
    private static bool _IsLazyStringReceiver(ExpressionSyntax expression)
    {
        if (expression is not MemberAccessExpressionSyntax ma)
        {
            return false;
        }

        return ma.Expression switch
        {
            IdentifierNameSyntax id => id.Identifier.ValueText == "LazyString",
            MemberAccessExpressionSyntax outer =>
                outer.Name.Identifier.ValueText == "LazyString"
                && _SimpleName(outer.Expression) == "Fields",
            _ => false,
        };
    }

    #endregion
}
