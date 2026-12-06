// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Hosting;

/// <summary>The answer of one call of a verb channel.</summary>
/// <param name="Ok">Whether the command succeeded.</param>
/// <param name="ResultJson">The result JSON when ok.</param>
/// <param name="Error">The error when not ok.</param>
internal sealed record VerbAnswer(bool Ok, string? ResultJson, CommandError? Error);

/// <summary>Where a verb runs its commands: the running instance (attached) or a core of its own
/// (standalone).</summary>
internal interface IVerbChannel : IAsyncDisposable
{
    /// <summary>Runs one command.</summary>
    /// <param name="name">The command.</param>
    /// <param name="parameters">The UTF-8 parameters.</param>
    /// <param name="options">Target, dry run, confirm.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The answer.</returns>
    Task<VerbAnswer> RunAsync(string name, ReadOnlyMemory<byte> parameters, CommandCallOptions options,
        CancellationToken cancellationToken);

    /// <summary>Runs one command with the parameters of a file (<c>--params-file</c>).</summary>
    /// <param name="name">The command.</param>
    /// <param name="file">The file path.</param>
    /// <param name="options">Target, dry run, confirm.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The answer.</returns>
    Task<VerbAnswer> RunFileAsync(string name, string file, CommandCallOptions options,
        CancellationToken cancellationToken);
}

/// <summary>Why an attached call got no answer of the instance; the runner turns each into one sentence and exit
/// 1.</summary>
internal enum AttachedFailure : byte
{
    /// <summary>HTTP 401 with a token from standard input.</summary>
    TokenRejected,

    /// <summary>HTTP 401 without <c>--token-stdin</c>.</summary>
    TokenRequired,
}

/// <summary>Raised by the attached channel for a 401; carries which sentence applies.</summary>
/// <param name="failure">The failure.</param>
internal sealed class AttachedCallException(AttachedFailure failure) : Exception(failure.ToString())
{
    /// <summary>The failure.</summary>
    public AttachedFailure Failure { get; } = failure;
}

/// <summary>Runs commands over REST on the running instance, labelled <c>X-Ni-Client: cli</c>.</summary>
/// <remarks>
/// Security: the access token (with <c>--token-stdin</c>) is held only by this channel's client as the bearer header
/// and dropped
/// with it; it is never written anywhere. The label is not a proof: the request passes the access gate like any other.
/// Thread safety: one verb call uses one channel on one flow.
/// </remarks>
internal sealed class AttachedChannel : IVerbChannel
{
    /// <summary>The largest answer read (internal tuning for answers of the user's own instance, which pages long
    /// reads).</summary>
    private const long _MaxAnswer = 64L * 1_024 * 1_024;

    /// <summary>The HTTP client of the call.</summary>
    private readonly HttpClient _Http;

    /// <summary>Whether a token from standard input is sent.</summary>
    private readonly bool _WithToken;

    /// <summary>Creates the channel.</summary>
    /// <param name="address">The instance's root address.</param>
    /// <param name="token">The token from standard input, or null.</param>
    public AttachedChannel(Uri address, string? token)
    {
        _Http = new HttpClient { BaseAddress = address, Timeout = Timeout.InfiniteTimeSpan,
            MaxResponseContentBufferSize = _MaxAnswer };
        _Http.DefaultRequestHeaders.Add("X-Ni-Client", "cli");
        if (token is not null)
        {
            _Http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",
                token);
        }

        _WithToken = token is not null;
        Address = address;
    }

    /// <summary>The instance's root address.</summary>
    public Uri Address { get; }

    /// <inheritdoc/>
    public async Task<VerbAnswer> RunAsync(string name, ReadOnlyMemory<byte> parameters, CommandCallOptions options,
        CancellationToken cancellationToken)
    {
        using ReadOnlyMemoryContent content = new(parameters);
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
        return await _PostAsync(name, content, options, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<VerbAnswer> RunFileAsync(string name, string file, CommandCallOptions options,
        CancellationToken cancellationToken)
    {
        // The file is streamed, never read whole here; the instance's agent.requestSize and commands.parametersSize
        // bound it.
        FileStream stream = new(file, FileMode.Open, FileAccess.Read, FileShare.Read, 16 * 1_024, useAsync: true);
        await using (stream.ConfigureAwait(false))
        {
            using StreamContent content = new(stream);
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
            return await _PostAsync(name, content, options, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>POSTs one command and reads the REST answer.</summary>
    /// <param name="name">The command.</param>
    /// <param name="content">The body.</param>
    /// <param name="options">The query options.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The answer.</returns>
    /// <exception cref="AttachedCallException">HTTP 401.</exception>
    /// <exception cref="HttpRequestException">The instance did not answer.</exception>
    private async Task<VerbAnswer> _PostAsync(string name, HttpContent content, CommandCallOptions options,
        CancellationToken cancellationToken)
    {
        StringBuilder path = new(Invariant($"/api/commands/{Uri.EscapeDataString(name)}?dryRun={(options.DryRun ? "true" : "false")}"));
        _ = path.Append(Invariant($"&confirm={(options.Confirm ? "true" : "false")}"));
        if (options.Target is { } target)
        {
            _ = path.Append("&target=").Append(Uri.EscapeDataString(target));
        }

        using HttpResponseMessage response = await _Http.PostAsync(new Uri(path.ToString(), UriKind.Relative), content,
            cancellationToken)
            .ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            throw new AttachedCallException(_WithToken ? AttachedFailure.TokenRejected : AttachedFailure.TokenRequired);
        }

        string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        return Parse(body);
    }

    /// <summary>Reads a REST answer body into a verb answer.</summary>
    /// <param name="body">The body.</param>
    /// <returns>The answer; a body that is not an answer is Failed.</returns>
    internal static VerbAnswer Parse(string body)
    {
        try
        {
            using JsonDocument answer = JsonDocument.Parse(body);
            JsonElement root = answer.RootElement;
            if (root.TryGetProperty("ok", out JsonElement ok) && ok.ValueKind == JsonValueKind.True)
            {
                return new VerbAnswer(true, root.GetProperty("result").GetRawText(), null);
            }

            JsonElement error = root.GetProperty("error");
            CommandErrorCode code = Enum.TryParse(error.GetProperty("code").GetString(), out CommandErrorCode parsed)
                ? parsed
                : CommandErrorCode.Failed;
            string? parameter = error.TryGetProperty("parameter", out JsonElement named) && named.ValueKind == JsonValueKind
                .String
                ? named.GetString()
                : null;
            return new VerbAnswer(false, null, new CommandError(code, error.GetProperty("message").GetString() ?? string.Empty,
                parameter));
        }
        catch (Exception exception) when (exception is JsonException
            or KeyNotFoundException
            or InvalidOperationException)
        {
            return new VerbAnswer(false, null, new CommandError(CommandErrorCode.Failed, "The instance answered with a body that is not a command answer."));
        }
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        _Http.Dispose();
        return ValueTask.CompletedTask;
    }
}

/// <summary>Runs commands on a core of its own (origin cli), composed for this one call and disposed at its
/// end.</summary>
/// <remarks>Thread safety: one verb call uses one channel on one flow.</remarks>
/// <param name="composition">The composition of this call.</param>
/// <param name="runner">The runner over it.</param>
/// <param name="reporter">The unhandled-exception reporter of the call, disposed with the channel.</param>
internal sealed class StandaloneChannel(CoreComposition composition, AgentCommandRunner runner, IDisposable reporter)
    : IVerbChannel
{
    /// <inheritdoc/>
    public async Task<VerbAnswer> RunAsync(string name, ReadOnlyMemory<byte> parameters, CommandCallOptions options,
        CancellationToken cancellationToken)
    {
        JsonCommandAnswer answer = await runner.RunAsync(name, parameters, CommandOrigin.Cli, options,
            cancellationToken).ConfigureAwait(false);
        return new VerbAnswer(answer.Ok, answer.ResultJson, answer.Error);
    }

    /// <inheritdoc/>
    public async Task<VerbAnswer> RunFileAsync(string name, string file, CommandCallOptions options,
        CancellationToken cancellationToken)
    {
        // Bounded by commands.parametersSize + 1, so a larger file is refused by the pipeline's size check, never read
        // whole.
        long ceiling = composition.Settings.View(SettingScopeId.Application).GetLiveLimit(BaseAppLimits
            .CommandsParametersSize.Key)!.Ceiling;
        int bound = ceiling >= int.MaxValue - 1 ? int.MaxValue - 1 : (int)ceiling + 1;
        FileStream stream = new(file, FileMode.Open, FileAccess.Read, FileShare.Read, 16 * 1_024, useAsync: true);
        await using (stream.ConfigureAwait(false))
        {
            byte[] buffer = new byte[(int)Math.Min(stream.Length + 1, bound)];
            int read = 0;
            while (read < buffer.Length)
            {
                int n = await stream.ReadAsync(buffer.AsMemory(read), cancellationToken).ConfigureAwait(false);
                if (n == 0)
                {
                    break;
                }

                read += n;
            }

            return await RunAsync(name, buffer.AsMemory(0, read), options, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Disposes the composition of this call and the reporter.</summary>
    /// <returns>A task.</returns>
    public async ValueTask DisposeAsync()
    {
        await composition.DisposeAsync().ConfigureAwait(false);
        reporter.Dispose();
    }
}
