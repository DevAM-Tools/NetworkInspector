// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Agents.Rest;

/// <summary>Runs a command from a REST request: query options, media type, a bounded body, then the answer. Stateless;
/// thread-safe.</summary>
internal static class RestCommands
{
    /// <summary>The first size of the body buffer.</summary>
    private const int _FirstBuffer = 16 * 1_024;

    /// <summary>The options of a call without query options.</summary>
    private static readonly CommandCallOptions _NoOptions = new();

    /// <summary>
    /// Longest <c>search</c> text. Sync: CatalogCommands._MaxText (the core names the same bound <c>text</c>).
    /// </summary>
    private const int _MaxSearch = 200;

    /// <summary>Runs a command with given parameters and writes the answer.</summary>
    /// <param name="context">The request.</param>
    /// <param name="runner">The runner.</param>
    /// <param name="name">The command.</param>
    /// <param name="body">The parameters.</param>
    /// <param name="options">The call options.</param>
    /// <returns>A task.</returns>
    /// <exception cref="OperationCanceledException">The command was cancelled because the request ended; no answer is
    /// written.</exception>
    public static async Task RunAsync(HttpContext context, AgentCommandRunner runner, string name,
        ReadOnlyMemory<byte> body, CommandCallOptions options)
    {
        // The command-line label: the executable sends X-Ni-Client: cli on attached calls. Security: a label, not a
        // proof; the
        // request passed the access gate like any other (with the token on it carried the token), and whoever can do
        // that can
        // start the executable and be cli legitimately, so a stronger proof would only add a secret on disk. Rejected:
        // an attach
        // key in the record file. Residual risk: with the check off, any local process can claim cli; that is why every
        // call of
        // this route carries ViaHttp, and the settings that bound agents (access.*) refuse it whatever the label says.
        CommandOrigin origin = AgentClients.IsCliLabel(context.Request)
            ? CommandOrigin.Cli
            : CommandOrigin.Rest;
        JsonCommandAnswer answer = await runner.RunAsync(name, body, origin, options with { ViaHttp = true }, context
            .RequestAborted)
            .ConfigureAwait(false);

        // A command cancelled because the request ended (the client left, or agent.requestTime passed) has no one to
        // answer:
        // the cancel goes to AgentLimitsMiddleware, which answers 408 with the limit's sentence when the timer ended
        // it.
        if (answer.Error is { Code: CommandErrorCode.Cancelled } && context.RequestAborted.IsCancellationRequested)
        {
            throw new OperationCanceledException(context.RequestAborted);
        }

        await RestAnswers.WriteAsync(context, answer).ConfigureAwait(false);
    }

    /// <summary>Runs <c>commands.search</c> from the query: <c>search</c> (optional words) and <c>max</c> (optional
    /// count).</summary>
    /// <param name="context">The request.</param>
    /// <param name="runner">The runner.</param>
    /// <returns>A task.</returns>
    /// <remarks>Security: the query is untrusted. Mitigation: each key at most once; <c>max</c> ASCII digits only, 1 to
    /// the
    /// ceiling of agent.pageRows (never clamped); the words go to the strict reader as a JSON string, so no character
    /// of them can
    /// change the parameter shape. Rejected: binding the query to a record (lenient parsing, repeated keys
    /// merged).</remarks>
    public static async Task RunSearchAsync(HttpContext context, AgentCommandRunner runner)
    {
        IQueryCollection query = context.Request.Query;
        StringValues search = query["search"];
        StringValues max = query["max"];
        string? repeated = search.Count > 1 ? "search" : max.Count > 1 ? "max" : null;
        if (repeated is not null)
        {
            await RestAnswers.WriteErrorAsync(context, StatusCodes.Status400BadRequest, new CommandError(
                CommandErrorCode.InvalidParameters,
                Invariant($"{repeated} is given more than once."), repeated)).ConfigureAwait(false);
            return;
        }

        if (search.Count == 1 && search[0]!.Length > _MaxSearch)
        {
            await RestAnswers.WriteErrorAsync(context, StatusCodes.Status400BadRequest, new CommandError(
                CommandErrorCode.InvalidParameters,
                Invariant($"search has more than {_MaxSearch} characters."), "search")).ConfigureAwait(false);
            return;
        }

        // The ceiling of agent.pageRows bounds max; off allows any positive number.
        long rowCeiling = runner.Composition.Settings.View(SettingScopeId.Application).GetLiveLimit(BaseAppLimits
            .AgentPageRows.Key)!.Ceiling;
        int ceiling = rowCeiling >= int.MaxValue
            ? int.MaxValue
            : (int)rowCeiling;
        int most = ceiling;
        if (max.Count == 1 && (!int.TryParse(max[0], NumberStyles.None, CultureInfo.InvariantCulture, out most) || most
            < 1 || most > ceiling))
        {
            await RestAnswers.WriteErrorAsync(context, StatusCodes.Status400BadRequest, new CommandError(
                CommandErrorCode.InvalidParameters,
                Invariant($"max must be a whole number from 1 to {ceiling}."), "max")).ConfigureAwait(false);
            return;
        }

        ArrayBufferWriter<byte> body = new(128);
        using (Utf8JsonWriter writer = new(body))
        {
            writer.WriteStartObject();
            writer.WriteString("text", search.Count == 1 ? search[0] : string.Empty);
            writer.WriteNumber("max", most);
            writer.WriteEndObject();
        }

        await RunAsync(context, runner, "commands.search", body.WrittenMemory, _NoOptions).ConfigureAwait(false);
    }

    /// <summary>Runs <c>commands.describe</c> for the command in the route.</summary>
    /// <param name="context">The request.</param>
    /// <param name="runner">The runner.</param>
    /// <param name="name">The command from the route.</param>
    /// <returns>A task.</returns>
    public static async Task RunDescribeAsync(HttpContext context, AgentCommandRunner runner, string name)
    {
        ArrayBufferWriter<byte> body = new(64);
        using (Utf8JsonWriter writer = new(body))
        {
            writer.WriteStartObject();
            writer.WriteString("name", name);
            writer.WriteEndObject();
        }

        await RunAsync(context, runner, "commands.describe", body.WrittenMemory, _NoOptions).ConfigureAwait(false);
    }

    /// <summary>Reads the options and the body of a request, then runs the command.</summary>
    /// <param name="context">The request.</param>
    /// <param name="runner">The runner.</param>
    /// <param name="name">The command from the route.</param>
    /// <returns>A task.</returns>
    public static async Task RunFromRequestAsync(HttpContext context, AgentCommandRunner runner, string name)
    {
        // 1. Query: target, dryRun, confirm; a flag is exactly true or false.
        IQueryCollection query = context.Request.Query;
        if (!_TryFlag(query, "dryRun", out bool dryRun) || !_TryFlag(query, "confirm", out bool confirm))
        {
            string flag = !_TryFlag(query, "dryRun", out _) ? "dryRun" : "confirm";
            await RestAnswers.WriteErrorAsync(context, StatusCodes.Status400BadRequest,
                new CommandError(CommandErrorCode.InvalidParameters, Invariant($"{flag} must be true or false."), flag)).ConfigureAwait(false);
            return;
        }

        StringValues targets = query["target"];
        if (targets.Count > 1)
        {
            await RestAnswers.WriteErrorAsync(context, StatusCodes.Status400BadRequest,
                new CommandError(CommandErrorCode.InvalidParameters, "target is given more than once.", "target")).ConfigureAwait(false);
            return;
        }

        // 2. Media type: an empty body is {}; a body needs application/json.
        long? length = context.Request.ContentLength;
        bool hasBody = length is null or > 0;
        if (hasBody && length is null && context.Request.ContentType is null)
        {
            hasBody = false;
        }

        if (hasBody && !_IsJson(context.Request.ContentType))
        {
            await RestAnswers.WriteErrorAsync(context, StatusCodes.Status415UnsupportedMediaType,
                new CommandError(CommandErrorCode.InvalidParameters, "The body must be JSON (Content-Type: application/json).")).ConfigureAwait(false);
            return;
        }

        // 3. Body: at most commands.parametersSize + 1 bytes; the pipeline's size check names the limit.
        long ceiling = runner.Composition.Settings.View(SettingScopeId.Application).GetLiveLimit(BaseAppLimits
            .CommandsParametersSize.Key)!.Ceiling;
        int bound = ceiling >= int.MaxValue - 1 ? int.MaxValue - 1 : (int)ceiling + 1;
        byte[] buffer = ArrayPool<byte>.Shared.Rent(Math.Min(_FirstBuffer, bound));
        try
        {
            int read = 0;
            if (hasBody)
            {
                (buffer, read) = await _ReadBoundedAsync(context.Request.Body, buffer, bound, context.RequestAborted)
                    .ConfigureAwait(false);
            }

            CommandCallOptions options = new(targets.Count == 1 ? targets[0] : null, dryRun, confirm);
            await RunAsync(context, runner, name, buffer.AsMemory(0, read), options).ConfigureAwait(false);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Reads at most <paramref name="bound"/> bytes, growing the rented buffer by doubling.</summary>
    /// <param name="body">The body.</param>
    /// <param name="buffer">The rented buffer.</param>
    /// <param name="bound">The most bytes.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The (possibly replaced) buffer and the bytes read.</returns>
    private static async Task<(byte[] Buffer, int Read)> _ReadBoundedAsync(Stream body, byte[] buffer, int bound,
        CancellationToken cancellationToken)
    {
        int read = 0;
        while (read < bound)
        {
            if (read == buffer.Length)
            {
                byte[] larger = ArrayPool<byte>.Shared.Rent((int)Math.Min((long)buffer.Length * 2, bound));
                buffer.AsSpan(0, read).CopyTo(larger);
                ArrayPool<byte>.Shared.Return(buffer);
                buffer = larger;
            }

            int n = await body.ReadAsync(buffer.AsMemory(read, Math.Min(buffer.Length, bound) - read),
                cancellationToken).ConfigureAwait(false);
            if (n == 0)
            {
                break;
            }

            read += n;
        }

        return (buffer, read);
    }

    /// <summary>Reads an optional flag: absent is false; exactly <c>true</c> or <c>false</c> once.</summary>
    /// <param name="query">The query.</param>
    /// <param name="name">The flag.</param>
    /// <param name="value">The value.</param>
    /// <returns><see langword="false"/> for any other text or a repeated key.</returns>
    private static bool _TryFlag(IQueryCollection query, string name, out bool value)
    {
        value = false;
        StringValues values = query[name];
        if (values.Count == 0)
        {
            return true;
        }

        if (values.Count > 1)
        {
            return false;
        }

        value = string.Equals(values[0], "true", StringComparison.Ordinal);
        return value || string.Equals(values[0], "false", StringComparison.Ordinal);
    }

    /// <summary>Whether a content type is <c>application/json</c> (parameters allowed).</summary>
    /// <param name="contentType">The header.</param>
    /// <returns><see langword="true"/> for JSON.</returns>
    private static bool _IsJson(string? contentType) => contentType is not null && MediaTypeHeaderValue.TryParse(
        contentType, out MediaTypeHeaderValue? type)
        && string.Equals(type.MediaType, "application/json", StringComparison.OrdinalIgnoreCase);
}
