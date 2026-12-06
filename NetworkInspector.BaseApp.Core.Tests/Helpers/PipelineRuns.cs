// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Helpers;

/// <summary>Short calls of the pipeline for the tests of the base command families.</summary>
internal static class PipelineRuns
{
    /// <summary>The default call options.</summary>
    private static readonly CommandCallOptions _Default = new();

    /// <summary>The empty parameters.</summary>
    private static readonly NoParameters _None = new();

    /// <summary>Runs a command from JSON text.</summary>
    /// <param name="pipeline">The pipeline.</param>
    /// <param name="name">The command name.</param>
    /// <param name="json">The parameters.</param>
    /// <param name="origin">The origin; agents (<c>Mcp</c>) by default.</param>
    /// <param name="options">The call options, or the defaults.</param>
    /// <returns>The answer.</returns>
    internal static Task<JsonCommandAnswer> Run(this CommandPipeline pipeline, string name, string json = "{}",
        CommandOrigin origin = CommandOrigin.Mcp,
        CommandCallOptions? options = null) =>
        pipeline.RunJsonAsync(name, Encoding.UTF8.GetBytes(json), origin, options ?? _Default, CancellationToken.None)
            .AsTask();

    /// <summary>Runs a typed command with origin <c>Mcp</c> and the default options.</summary>
    /// <typeparam name="TParameters">The parameters record.</typeparam>
    /// <typeparam name="TResult">The result record.</typeparam>
    /// <param name="pipeline">The pipeline.</param>
    /// <param name="command">The definition.</param>
    /// <param name="parameters">The parameters.</param>
    /// <returns>The answer.</returns>
    internal static Task<CommandResult<TResult>> Run<TParameters, TResult>(this CommandPipeline pipeline,
        CommandDefinition<TParameters, TResult> command,
        TParameters parameters)
        where TParameters : class
        where TResult : class =>
        pipeline.RunAsync(command, parameters, CommandOrigin.Mcp, _Default, CancellationToken.None).AsTask();

    /// <summary>Runs a typed command without parameters.</summary>
    /// <typeparam name="TResult">The result record.</typeparam>
    /// <param name="pipeline">The pipeline.</param>
    /// <param name="command">The definition.</param>
    /// <returns>The answer.</returns>
    internal static Task<CommandResult<TResult>> Run<TResult>(this CommandPipeline pipeline,
        CommandDefinition<NoParameters, TResult> command)
        where TResult : class => pipeline.Run(command, _None);

    /// <summary>Runs a paged read for its first page with the default page size.</summary>
    /// <typeparam name="TResult">The result record.</typeparam>
    /// <param name="pipeline">The pipeline.</param>
    /// <param name="command">The definition.</param>
    /// <returns>The answer.</returns>
    internal static Task<CommandResult<TResult>> Run<TResult>(this CommandPipeline pipeline,
        CommandDefinition<PageParameters, TResult> command)
        where TResult : class => pipeline.Run(command, _FirstPage);

    /// <summary>The parameters of a first page.</summary>
    private static readonly PageParameters _FirstPage = new();

    /// <summary>The names of the properties of a record type that carry <see cref="UntrustedTextAttribute"/>.</summary>
    /// <param name="type">The record type.</param>
    /// <returns>The names, sorted.</returns>
    internal static string[] UntrustedMembers(Type type) =>
        [.. type.GetProperties().Where(static property => property.IsDefined(typeof(UntrustedTextAttribute),
            inherit: true))
            .Select(static property => property.Name).Order(StringComparer.Ordinal)];
}
