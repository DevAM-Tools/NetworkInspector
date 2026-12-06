// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Agents;

/// <summary>The live holders of the agent HTTP limits of one session. Immutable.</summary>
/// <param name="RequestSize">agent.requestSize.</param>
/// <param name="RequestTime">agent.requestTime.</param>
/// <param name="Connections">agent.connections.</param>
/// <param name="ConnectionWait">agent.connectionWait.</param>
internal sealed record AgentLimits(Limit RequestSize, Limit RequestTime, Limit Connections, Limit ConnectionWait)
{
    /// <summary>Reads the live holders from the application settings of a composition.</summary>
    /// <param name="composition">The composition.</param>
    /// <returns>The limits.</returns>
    public static AgentLimits Of(CoreComposition composition)
    {
        ArgumentNullException.ThrowIfNull(composition);
        Limit Live(LimitDefinition definition) =>
            composition.Settings.View(SettingScopeId.Application).GetLiveLimit(definition
                .Key)!; // Non-null: core registers BaseAppLimits.All.
        return new AgentLimits(Live(BaseAppLimits.AgentRequestSize), Live(BaseAppLimits.AgentRequestTime), Live(
            BaseAppLimits.AgentConnections),
            Live(BaseAppLimits.AgentConnectionWait));
    }
}

/// <summary>The agent parts of one session the middleware and the commands share. Immutable; the parts are
/// thread-safe.</summary>
/// <param name="Clients">The connected agent clients.</param>
/// <param name="Slots">The request slots.</param>
/// <param name="Limits">The HTTP limits.</param>
/// <param name="Time">The clock of the body timer.</param>
internal sealed record AgentParts(AgentClients Clients, AgentSlots Slots, AgentLimits Limits, TimeProvider Time);

/// <summary>Bounds agent HTTP traffic: concurrent requests with a bounded wait, request body size, and the time to
/// receive it.</summary>
/// <remarks>
/// Security: a local client could open many requests, send endless bodies, or trickle bytes to hold the host (denial of
/// service). Mitigation: at most agent.connections agent requests run at once; a further one waits at most
/// agent.connectionWait,
/// then gets 503 with the hit sentence; the body is read here, bounded by agent.requestSize (413) and agent.requestTime
/// (408),
/// into a pooled buffer before routing, so no handler ever reads from the network. Rejected: Kestrel
/// MaxConcurrentConnections
/// (refuses at once without the owner-chosen wait, counts UI connections, needs a restart to change). Residual risk: up
/// to
/// connections × requestSize of memory while bodies are buffered — that is what the two limits allow.
/// The client list is recorded first, before the slot, so a waiting client is listed too.
/// Thread-safe: stateless apart from the shared slots and clients, which are thread-safe.
/// </remarks>
/// <param name="next">The rest of the pipeline.</param>
internal sealed class AgentLimitsMiddleware(RequestDelegate next)
{
    /// <summary>The path prefix of REST.</summary>
    private static readonly PathString _Api = new("/api");

    /// <summary>The MCP path.</summary>
    private static readonly PathString _Mcp = new("/mcp");

    /// <summary>The first buffer of a body without a length.</summary>
    private const int _FirstBuffer = 16 * 1_024;

    /// <summary>Applies the limits to agent requests; other requests pass untouched.</summary>
    /// <param name="context">The request.</param>
    /// <param name="web">The run-time parts (slots, limits, clients).</param>
    /// <returns>A task.</returns>
    public async Task InvokeAsync(HttpContext context, WebRegistrations web)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(web);
        bool mcp = context.Request.Path.Equals(_Mcp, StringComparison.OrdinalIgnoreCase);
        if ((!mcp && !context.Request.Path.StartsWithSegments(_Api, StringComparison.OrdinalIgnoreCase)) || web
            .Agents is not { } agents)
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        // 0. The client list: the connection is listed (or counted unlisted) before it may wait.
        AgentSurface surface = mcp
            ? AgentSurface.Mcp
            : AgentClients.IsCliLabel(context.Request) ? AgentSurface.Cli : AgentSurface.Rest;
        if (context.Features.Get<IConnectionItemsFeature>() is { } items)
        {
            agents.Clients.Touch(context.Connection.Id, items.Items, surface, context.Request.Headers.UserAgent
                .FirstOrDefault());
        }

        // 1. Slot: wait at most agent.connectionWait, then 503 with the sentence and one Warning.
        SlotResult slot = await agents.Slots.EnterAsync(context.RequestAborted).ConfigureAwait(false);
        if (!slot.Entered)
        {
            web.Composition?.Messages.Emit(MessageType.Warning, AgentClients.Source, slot
                .Refusal!); // Non-null: a refusal carries its sentence.
            context.Response.Headers.RetryAfter = "1";
            await _RefuseAsync(context, StatusCodes.Status503ServiceUnavailable, slot.Refusal!).ConfigureAwait(false);
            return;
        }

        try
        {
            await _BoundedAsync(context, agents.Limits, agents.Time).ConfigureAwait(false);
        }
        finally
        {
            agents.Slots.Leave();
        }
    }

    /// <summary>Bounds the whole request by <c>agent.requestTime</c> and its body by <c>agent.requestSize</c>, reads
    /// the body,
    /// then runs the rest of the pipeline over the buffered bytes.</summary>
    /// <param name="context">The request.</param>
    /// <param name="limits">The limits.</param>
    /// <param name="time">The clock of the request timer.</param>
    /// <returns>A task.</returns>
    /// <remarks>Security: the timer covers the body read, the command run, and the answer write. Threat: a slow
    /// command, a
    /// stalled plugin, or a trickling client holds an agent slot for as long as it likes, so the slots run out.
    /// Mitigation: the
    /// timer token replaces <see cref="HttpContext.RequestAborted"/> for the rest of the pipeline, every handler passes
    /// it on, and
    /// a request that is not finished at the limit answers 408 and frees its slot. Rejected: a timer on the body read
    /// only (it
    /// left the run unbounded). Residual risk: a command whose handler ignores its token still runs to its end on its
    /// queue;
    /// only the request ends.</remarks>
    private async Task _BoundedAsync(HttpContext context, AgentLimits limits, TimeProvider time)
    {
        // 2. Size by header: refused before any byte is read.
        LimitValue sizeValue = limits.RequestSize.Value;
        long sizeCeiling = sizeValue.Ceiling;
        long? length = context.Request.ContentLength;
        if (length > sizeCeiling)
        {
            await _RefuseAsync(context, StatusCodes.Status413PayloadTooLarge, BaseAppLimits.HitMessage(BaseAppLimits
                .AgentRequestSize,
                Invariant($"Request body is {BaseAppLimits.AgentRequestSize.Format(LimitValue.Of(length.Value))}"), sizeValue))
                    .ConfigureAwait(false);
            return;
        }

        // 3. The request timer: from here to the end of the answer. The live value is read once for this request.
        LimitValue timeValue = limits.RequestTime.Value;
        using CancellationTokenSource timer = timeValue.IsOff
            ? new CancellationTokenSource()
            : new CancellationTokenSource(TimeSpan.FromMilliseconds(timeValue.Value), time);
        CancellationToken original = context.RequestAborted;
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(timer.Token, original);
        context.RequestAborted = linked.Token;
        try
        {
            bool chunked = length is null && context.Request.Headers.TransferEncoding.Count > 0;
            if (length is not > 0 && !chunked)
            {
                await next(context).ConfigureAwait(false);
                return;
            }

            await _WithBodyAsync(context, sizeValue, timeValue, timer, original, linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (timer.IsCancellationRequested && !original.IsCancellationRequested
            && !context.Response.HasStarted)
        {
            context.Response.Headers.Connection = "close";
            await _RefuseAsync(context, StatusCodes.Status408RequestTimeout, BaseAppLimits.HitMessage(BaseAppLimits
                .AgentRequestTime,
                Invariant($"The request did not finish within {BaseAppLimits.AgentRequestTime.Format(timeValue)}"), timeValue)).ConfigureAwait(false);
        }
        finally
        {
            context.RequestAborted = original;
        }
    }

    /// <summary>Reads the body within the size limit and the request timer, then runs the rest of the pipeline over the
    /// buffered
    /// bytes.</summary>
    /// <param name="context">The request.</param>
    /// <param name="sizeValue">The live <c>agent.requestSize</c> of this request.</param>
    /// <param name="timeValue">The live <c>agent.requestTime</c> of this request.</param>
    /// <param name="timer">The request timer.</param>
    /// <param name="original">The client's own abort token.</param>
    /// <param name="cancellationToken">The timer and the client, linked.</param>
    /// <returns>A task.</returns>
    private async Task _WithBodyAsync(HttpContext context, LimitValue sizeValue, LimitValue timeValue,
        CancellationTokenSource timer,
        CancellationToken original, CancellationToken cancellationToken)
    {
        // Kestrel's own bound backs ours for chunked bodies; the timer bounds a client that trickles bytes.
        long sizeCeiling = sizeValue.Ceiling;
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } maxBody)
        {
            maxBody.MaxRequestBodySize = sizeValue.IsOff
                ? null
                : sizeCeiling;
        }

        int bound = sizeCeiling >= int.MaxValue - 1 ? int.MaxValue - 1 : (int)sizeCeiling + 1;
        long? length = context.Request.ContentLength;
        byte[] buffer = ArrayPool<byte>.Shared.Rent(length is { } known
            ? (int)Math.Min(known, bound)
            : Math.Min(_FirstBuffer, bound));
        try
        {
            int read;
            try
            {
                (buffer, read) = await _ReadAsync(context.Request.Body, buffer, bound, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (BadHttpRequestException exception) when (exception.StatusCode == StatusCodes.Status413PayloadTooLarge
                && !context.Response.HasStarted)
            {
                await _RefuseAsync(context, StatusCodes.Status413PayloadTooLarge, BaseAppLimits.HitMessage(BaseAppLimits
                    .AgentRequestSize,
                    "The chunked request body is larger", sizeValue)).ConfigureAwait(false);
                return;
            }
            catch (OperationCanceledException) when (timer.IsCancellationRequested && !original.IsCancellationRequested
                && !context.Response.HasStarted)
            {
                context.Response.Headers.Connection = "close";
                await _RefuseAsync(context, StatusCodes.Status408RequestTimeout, BaseAppLimits.HitMessage(BaseAppLimits
                    .AgentRequestTime,
                    Invariant($"The request body was not complete after {BaseAppLimits.AgentRequestTime.Format(timeValue)}"), timeValue)).ConfigureAwait(false);
                return;
            }

            if (read > sizeCeiling)
            {
                await _RefuseAsync(context, StatusCodes.Status413PayloadTooLarge, BaseAppLimits.HitMessage(BaseAppLimits
                    .AgentRequestSize,
                    "The chunked request body is larger", sizeValue)).ConfigureAwait(false);
                return;
            }

            // 4. The rest of the pipeline reads the buffered bytes; no handler reads from the network.
            using MemoryStream body = new(buffer, 0, read, writable: false, publiclyVisible: false);
            context.Request.Body = body;
            context.Request.ContentLength = read;
            await next(context).ConfigureAwait(false);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Reads the whole body into the rented buffer, growing it by doubling, never past
    /// <paramref name="bound"/> bytes.</summary>
    /// <param name="body">The request body.</param>
    /// <param name="buffer">The rented buffer.</param>
    /// <param name="bound">The most bytes to read (the ceiling plus one, so a larger body is seen).</param>
    /// <param name="cancellationToken">The timer and the request.</param>
    /// <returns>The (possibly replaced) buffer and the bytes read.</returns>
    private static async Task<(byte[] Buffer, int Read)> _ReadAsync(Stream body, byte[] buffer, int bound,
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

    /// <summary>Writes a refusal in the REST error shape with code LimitExceeded.</summary>
    /// <param name="context">The request.</param>
    /// <param name="status">The status.</param>
    /// <param name="sentence">The hit sentence.</param>
    /// <returns>A task.</returns>
    private static Task _RefuseAsync(HttpContext context, int status, string sentence) =>
        RestAnswers.WriteErrorAsync(context, status, new CommandError(CommandErrorCode.LimitExceeded, sentence));
}
