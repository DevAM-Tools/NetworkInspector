// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Status;

/// <summary>
/// The closing work of the application and its plugins: pieces of work that run first in the orderly shutdown, while
/// the jobs, the
/// settings, and the UI state are still usable, one after another in registration order (the application's first, then
/// the plugins'
/// in load order). Each piece is bounded by the limit <c>app.closingWait</c>; a piece that overruns is left and named,
/// a piece that
/// throws is named, and the shutdown goes on in both cases.
/// </summary>
/// <remarks>Thread safety: the pieces are an immutable array replaced by compare-exchange, so a plugin's commit on the
/// loader thread
/// and the shutdown on the thread of the stop never block each other; the shutdown reads one snapshot. A piece added
/// after the
/// shutdown took its snapshot does not run.
/// <para>Security: a piece is application or plugin code at the end of the run. Threat: a piece that never returns
/// keeps the
/// process from ending; a piece that throws hides the pieces after it. Mitigation: each piece runs on the pool with its
/// own token,
/// cancelled at the limit, and the shutdown stops waiting at the limit; every exception is caught and named. Rejected:
/// the plugin
/// call bound (<c>plugins.callTimeout</c>, two minutes by default), because the end of the application needs its own,
/// shorter
/// bound that the person sets. Residual risk: a left piece keeps its task until the process ends.</para></remarks>
/// <example><code>
/// builder.Core.Closing.Add("sample.flush", async cancel => await log.FlushAsync(cancel), SampleOwner.Name);
/// </code></example>
/// <seealso cref="BaseAppLimits.AppClosingWait"/>
/// <seealso cref="ShutdownProgress"/>
public sealed class ClosingWorkRegistry
{
    #region State

    /// <summary>The longest name of a piece, in characters. A display rule: the name stands in log lines and in the
    /// step of
    /// <see cref="ShutdownProgress"/>; the work itself has no size.</summary>
    internal const int MaxNameLength = 64;

    /// <summary>The source of every message of the closing work.</summary>
    private const string _Source = "app";

    /// <summary>The pieces in registration order.</summary>
    private Piece[] _Pieces = [];

    /// <summary>The containment, once attached: a disabled plugin's pieces are left out.</summary>
    private PluginContainment? _Containment;

    /// <summary>Creates the empty registry of one builder.</summary>
    internal ClosingWorkRegistry()
    {
    }

    #endregion

    #region Add

    /// <summary>Registers work that runs first in the orderly shutdown; names are unique per owner.</summary>
    /// <param name="name">The name in log lines and in the interrupted step: 1 to 64 characters, no control characters,
    /// for example
    /// <c>sample.flush</c>.</param>
    /// <param name="work">The work; its token is cancelled at the limit <c>app.closingWait</c>. It may use the jobs,
    /// the settings, the
    /// UI state, and commands; it runs on a pool thread.</param>
    /// <param name="owner">Who registers it, for example the application's display name; named with the work in every
    /// message.</param>
    /// <exception cref="ArgumentNullException"><paramref name="work"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> breaks its rule or is registered by
    /// <paramref name="owner"/>
    /// already, or <paramref name="owner"/> is null, empty, or white space.</exception>
    /// <example><code>
    /// builder.Core.Closing.Add("sample.flush", async cancel => await log.FlushAsync(cancel), SampleOwner.Name);
    /// </code></example>
    public void Add(string name, Func<CancellationToken, Task> work, string owner)
    {
        ArgumentNullException.ThrowIfNull(work);
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        if (NameProblem(name) is { } problem)
        {
            throw new ArgumentException(problem, nameof(name));
        }

        _Append(new Piece(name, work, owner, owner, null));
    }

    /// <summary>Registers a plugin's piece at its commit; its owner key is the unique plugin name, so two plugins with
    /// the same UI name
    /// never collide.</summary>
    /// <param name="name">The name; the builder checked its rule and its uniqueness inside the plugin.</param>
    /// <param name="work">The work.</param>
    /// <param name="owner">The plugin's UI name.</param>
    /// <param name="pluginName">The unique plugin name.</param>
    /// <exception cref="ArgumentException">The plugin registered the name already (a bug of the commit).</exception>
    internal void Add(string name, Func<CancellationToken, Task> work, string owner, string pluginName) =>
        _Append(new Piece(name, work, owner, pluginName, pluginName));

    /// <summary>Attaches the containment once, in the composition.</summary>
    /// <param name="containment">The containment.</param>
    internal void Attach(PluginContainment containment) => Volatile.Write(ref _Containment, containment);

    /// <summary>Why a name cannot name a piece of closing work, or null when it can.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The sentence, or <see langword="null"/>.</returns>
    /// <remarks>Security: the name is written into log lines and into the line of a forced end; a control character
    /// could forge a
    /// line. Rejected: escaping it (the name is the application's or plugin's own identifier, never input).</remarks>
    internal static string? NameProblem(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "The name of closing work must not be empty.";
        }

        if (name.Length > MaxNameLength)
        {
            return Invariant($"The name of closing work holds {name.Length} characters; the most is {MaxNameLength}.");
        }

        foreach (char c in name)
        {
            if (char.IsControl(c))
            {
                return Invariant($"The name of closing work '{StrictParameters.Clip(name)}' holds a control character.");
            }
        }

        return null;
    }

    /// <summary>Appends a piece by compare-exchange; refuses a name its owner registered already.</summary>
    /// <param name="piece">The piece.</param>
    /// <exception cref="ArgumentException">The owner registered the name already.</exception>
    private void _Append(Piece piece)
    {
        while (true)
        {
            Piece[] current = Volatile.Read(ref _Pieces);
            foreach (Piece existing in current)
            {
                if (string.Equals(existing.OwnerKey, piece.OwnerKey, StringComparison.Ordinal)
                    && string.Equals(existing.Name, piece.Name, StringComparison.Ordinal))
                {
                    throw new ArgumentException(Invariant($"The closing work {piece.Name} of {piece.Owner} is registered already."));
                }
            }

            Piece[] next = [.. current, piece];
            if (ReferenceEquals(Interlocked.CompareExchange(ref _Pieces, next, current), current))
            {
                return;
            }
        }
    }

    #endregion

    #region Run

    /// <summary>Runs every piece one after another in registration order, each bounded by <paramref name="limit"/>; a
    /// disabled
    /// plugin's pieces are left out. Sets the step of <paramref name="progress"/> before each piece.</summary>
    /// <param name="limit">Live <c>app.closingWait</c>, read once per piece.</param>
    /// <param name="messages">Where an overrun (Warning) and a failure (Error) are reported.</param>
    /// <param name="progress">The shutdown progress of the run.</param>
    /// <param name="cancellationToken">Ends the closing work early: the running piece's token is cancelled and the call
    /// throws.</param>
    /// <returns>A task that completes when every piece ended or was left.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    internal async Task RunAsync(Limit limit, IMessageSink messages, ShutdownProgress progress,
        CancellationToken cancellationToken)
    {
        Piece[] pieces = Volatile.Read(ref _Pieces);
        PluginContainment? containment = Volatile.Read(ref _Containment);
        foreach (Piece piece in pieces)
        {
            // A disabled plugin's code runs no more (its commands and close lines are left out the same way); it was
            // named when it
            // was disabled.
            if (piece.PluginName is { } plugin && containment is not null && containment.IsDisabled(plugin, out _))
            {
                continue;
            }

            progress.Set(Invariant($"running the closing work {piece.Name}"));
            await _RunOneAsync(piece, limit, messages, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Runs one piece on the pool, waits at most the limit, and names an overrun or a failure.</summary>
    /// <param name="piece">The piece.</param>
    /// <param name="limit">Live <c>app.closingWait</c>.</param>
    /// <param name="messages">The message sink.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>A task that completes when the piece ended or was left.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    private static async Task _RunOneAsync(Piece piece, Limit limit, IMessageSink messages,
        CancellationToken cancellationToken)
    {
        // The limit is read once for this piece; the hit sentence names the value this decision used. The range ends at
        // 10 min, so the
        // conversion cannot overflow.
        LimitValue value = limit.Value;
        TimeSpan wait = value.IsOff
            ? Timeout.InfiniteTimeSpan
            : TimeSpan.FromMilliseconds(value.Value);

        // The piece's own token: cancelled at the limit, and with the caller's token. Pool thread: a piece that blocks
        // before it returns
        // its task must not block the shutdown beyond the limit.
        CancellationTokenSource pieceCancel = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (!value.IsOff)
        {
            pieceCancel.CancelAfter(wait);
        }

        Task task = Task.Run(() => _Start(piece.Work, pieceCancel.Token), CancellationToken.None);
        bool left = false;
        try
        {
            await task.WaitAsync(wait, CancellationToken.None).ConfigureAwait(false);
        }
        catch (TimeoutException exception) when (task.Exception?.InnerException != exception)
        {
            // Overrun (the wait's timeout, not a TimeoutException of the piece itself): the piece is left with its
            // token cancelled by
            // the limit's timer; its source stays alive with it.
            left = true;
            _ObserveLater(task);
            messages.Emit(MessageType.Warning, _Source, BaseAppLimits.HitMessage(limit.Definition,
                Invariant($"Closing work {piece.Name} of {piece.Owner} did not end and was left"), value));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The caller ends the closing work: not a failure of the piece.
            throw;
        }
        catch (OperationCanceledException) when (pieceCancel.IsCancellationRequested)
        {
            // The piece honoured its token at the limit: an overrun like the one above.
            messages.Emit(MessageType.Warning, _Source, BaseAppLimits.HitMessage(limit.Definition,
                Invariant($"Closing work {piece.Name} of {piece.Owner} did not end and was left"), value));
        }
        catch (Exception exception)
        {
            // Catch everything: the piece is foreign code at a top-level boundary of the shutdown; one piece must not
            // stop the others.
            messages.Emit(MessageType.Error, _Source,
                Invariant($"Closing work {piece.Name} of {piece.Owner} failed: {SafeExceptionText.Message(exception)}"), exception);
        }
        finally
        {
            // A left piece may still read its token; its source is released with it instead.
            if (!left)
            {
                pieceCancel.Dispose();
            }
        }
    }

    /// <summary>Calls the work; a work that returns no task is a fault of its own, not a cancelled piece.</summary>
    /// <param name="work">The work.</param>
    /// <param name="cancellationToken">The piece's token.</param>
    /// <returns>The work's task.</returns>
    private static Task _Start(Func<CancellationToken, Task> work, CancellationToken cancellationToken) => work(
        cancellationToken)
        ?? Task.FromException(new InvalidOperationException("The closing work returned no task."));

    /// <summary>Observes the fault of a left piece, so its exception never surfaces as an unobserved task
    /// exception.</summary>
    /// <param name="task">The left piece.</param>
    private static void _ObserveLater(Task task) => _ = task.ContinueWith(static ended => _ = ended.Exception,
        CancellationToken.None,
        TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

    #endregion

    #region Piece

    /// <summary>One piece of closing work. Immutable.</summary>
    /// <param name="name">The name.</param>
    /// <param name="work">The work.</param>
    /// <param name="owner">The owner named in messages.</param>
    /// <param name="ownerKey">The key of the name's uniqueness: the owner, or the unique plugin name.</param>
    /// <param name="pluginName">The unique plugin name, or null for the application's pieces.</param>
    private sealed class Piece(string name, Func<CancellationToken, Task> work, string owner, string ownerKey,
        string? pluginName)
    {
        /// <summary>The name.</summary>
        internal string Name { get; } = name;

        /// <summary>The work.</summary>
        internal Func<CancellationToken, Task> Work { get; } = work;

        /// <summary>The owner named in messages.</summary>
        internal string Owner { get; } = owner;

        /// <summary>The key of the name's uniqueness.</summary>
        internal string OwnerKey { get; } = ownerKey;

        /// <summary>The unique plugin name, or null.</summary>
        internal string? PluginName { get; } = pluginName;
    }

    #endregion
}
