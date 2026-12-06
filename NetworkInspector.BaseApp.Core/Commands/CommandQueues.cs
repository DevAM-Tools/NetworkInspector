// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Commands;

/// <summary>One command waiting in a serial queue: it runs, or it is answered with the queue's rejection.</summary>
internal abstract class QueuedCommand
{
    /// <summary>Runs the command and completes its answer; never throws for an expected failure.</summary>
    /// <returns>A task that completes when the answer is set.</returns>
    internal abstract Task RunAsync();

    /// <summary>Answers the command without running it.</summary>
    /// <param name="error">The answer.</param>
    internal abstract void Reject(CommandError error);
}

/// <summary>Why the commands still queued are answered without running.</summary>
/// <param name="Error">The answer of each.</param>
internal sealed record QueueRejection(CommandError Error);

/// <summary>How an enqueue ended.</summary>
internal enum EnqueueResult : byte
{
    /// <summary>The command waits in the queue.</summary>
    Enqueued,

    /// <summary>The queue holds <c>commands.queuePerTarget</c> commands; nothing was queued.</summary>
    Full,

    /// <summary>The queue was removed (target ended, shutdown); nothing was queued.</summary>
    Ended,
}

/// <summary>The serial queue of one target instance (key <c>kind:instance</c>), of the untargeted changing commands
/// (key
/// <c>app</c>), or of a base command with its own queue. One consumer per queue keeps arrival order; different queues
/// run in
/// parallel, so a hanging handler blocks only its own queue. Thread-safe.</summary>
internal sealed class SerialQueue
{
    /// <summary>Unbounded channel; the bound is <see cref="_Waiting"/>, so a refused command allocates no slot. Two
    /// readers: the
    /// consumer, and <see cref="End"/>, which answers the commands still queued at once instead of after the running
    /// one.</summary>
    private readonly Channel<QueuedCommand> _Channel = Channel.CreateUnbounded<QueuedCommand>(
        new UnboundedChannelOptions { SingleReader = false, AllowSynchronousContinuations = false });

    /// <summary>Where a failure of the consumer loop is reported.</summary>
    private readonly IMessageSink _Messages;

    /// <summary>Commands waiting, not yet started. Incremented before the write, decremented when a command
    /// starts.</summary>
    private long _Waiting;

    /// <summary>The answer of every command still queued once the queue ends (target removed, shutdown); null while
    /// open. Set
    /// once by compare-exchange (the first end wins when a removal and the shutdown race); read with a volatile
    /// read.</summary>
    private QueueRejection? _Rejection;

    /// <summary>Creates the queue and starts its consumer.</summary>
    /// <param name="messages">Where a failure of the consumer loop is reported.</param>
    internal SerialQueue(IMessageSink messages)
    {
        _Messages = messages;

        // The consumer must not inherit the async-local state of the first submitter (its command scope above all):
        // each
        // handler run sets its own scope from the caller captured at submit.
        using (ExecutionContext.SuppressFlow())
        {
            _ = Task.Run(_ConsumeAsync);
        }
    }

    /// <summary>Commands waiting, for tests.</summary>
    internal long Waiting => Interlocked.Read(ref _Waiting);

    /// <summary>Queues a command unless the queue holds <paramref name="ceiling"/> waiting commands or has
    /// ended.</summary>
    /// <param name="item">The command.</param>
    /// <param name="ceiling">The live ceiling of <c>commands.queuePerTarget</c>.</param>
    /// <returns>The outcome.</returns>
    internal EnqueueResult TryEnqueue(QueuedCommand item, long ceiling)
    {
        // Perf: one atomic increment admits or refuses; two racing submits cannot both take the last place.
        if (Interlocked.Increment(ref _Waiting) > ceiling)
        {
            _ = Interlocked.Decrement(ref _Waiting);
            return EnqueueResult.Full;
        }

        if (!_Channel.Writer.TryWrite(item))
        {
            _ = Interlocked.Decrement(ref _Waiting);
            return EnqueueResult.Ended;
        }

        return EnqueueResult.Enqueued;
    }

    /// <summary>Ends the queue: every command still queued is answered with <paramref name="rejection"/>; the running
    /// one finishes.</summary>
    /// <param name="rejection">The answer.</param>
    internal void End(QueueRejection rejection)
    {
        // The first end wins: a removal racing the shutdown answers every queued command with one reason, not a mix.
        QueueRejection winner = Interlocked.CompareExchange(ref _Rejection, rejection, null) ?? rejection;
        _ = _Channel.Writer.TryComplete();

        // The commands still queued are answered now; each item is read by exactly one reader, so none is answered
        // twice.
        while (_Channel.Reader.TryRead(out QueuedCommand? item))
        {
            _ = Interlocked.Decrement(ref _Waiting);
            item.Reject(winner.Error);
        }
    }

    /// <summary>The consumer: runs the commands one at a time in arrival order.</summary>
    /// <returns>A task that ends when the queue ended and drained.</returns>
    private async Task _ConsumeAsync()
    {
        await foreach (QueuedCommand item in _Channel.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            _ = Interlocked.Decrement(ref _Waiting);

            // Catch everything at the loop: RunAsync answers every expected failure itself; a missed exception must not
            // stop
            // the queue (top-level boundary of the consumer).
            try
            {
                if (Volatile.Read(ref _Rejection) is { } rejection)
                {
                    item.Reject(rejection.Error);
                }
                else
                {
                    await item.RunAsync().ConfigureAwait(false);
                }
            }
            catch (Exception exception)
            {
                _Messages.Emit(MessageType.Error, "commands", Invariant($"A command queue failed: {SafeExceptionText.Message(exception)}"), exception);
            }
        }
    }
}

/// <summary>Every serial queue by key. Thread-safe: one short lock guards only the lookup, the add, and the removal of
/// a queue;
/// queues are created and ended outside it (no allocation, I/O, or callback while held).</summary>
internal sealed class CommandQueues
{
    /// <summary>The rejection that ends a spare queue no command ever reached.</summary>
    private static readonly QueueRejection _Unused = new(new CommandError(CommandErrorCode.InvalidState, "The queue was not used."));

    /// <summary>Guards the dictionary.</summary>
    private readonly Lock _Lock = new();

    /// <summary>The queues by key; replaced by an empty dictionary at <see cref="CompleteAll"/>, so read and written
    /// under the
    /// lock only.</summary>
    private Dictionary<string, SerialQueue> _Queues = new(StringComparer.Ordinal);

    /// <summary>Where a failure of a consumer loop is reported.</summary>
    private readonly IMessageSink _Messages;

    /// <summary>The rejection of every queue after <see cref="CompleteAll"/>; null while open.</summary>
    private QueueRejection? _Closed;

    /// <summary>Creates the queues.</summary>
    /// <param name="messages">Where a failure of a consumer loop is reported.</param>
    internal CommandQueues(IMessageSink messages) => _Messages = messages;

    /// <summary>Queues a command on the queue of <paramref name="key"/>, creating the queue when it does not
    /// exist.</summary>
    /// <param name="key">The queue key.</param>
    /// <param name="item">The command.</param>
    /// <param name="queuePerTarget">Live <c>commands.queuePerTarget</c>.</param>
    /// <param name="target">The target whose queue this key is; null for a key that is no target (<c>app</c>, an own
    /// queue).</param>
    /// <param name="targetExists">Whether a target still exists; called outside the lock, only when this call added a
    /// new queue
    /// for <paramref name="target"/>.</param>
    /// <returns>The outcome; <see cref="EnqueueResult.Ended"/> also when the target ended while its queue was being
    /// created.</returns>
    internal EnqueueResult TryEnqueue(string key, QueuedCommand item, Limit queuePerTarget, TargetInstanceId? target =
        null,
        Func<TargetInstanceId, bool>? targetExists = null)
    {
        // A new queue (an allocation and a started consumer) is created outside the lock; a racing submit that added
        // the
        // queue first wins, and the spare is ended unused.
        SerialQueue? queue = null;
        SerialQueue? created = null;
        bool added = false;
        while (queue is null)
        {
            bool closed;
            lock (_Lock)
            {
                closed = _Closed is not null;
                if (!closed && !_Queues.TryGetValue(key, out queue) && created is not null)
                {
                    _Queues.Add(key, created);
                    queue = created;
                    created = null;
                    added = true;
                }
            }

            if (closed)
            {
                created?.End(_Unused);
                return EnqueueResult.Ended;
            }

            if (queue is null)
            {
                created = new SerialQueue(_Messages);
            }
        }

        created?.End(_Unused);

        // Invariant: no queue outlives its target. The registry removes the target before it raises Removed, and Remove
        // ends
        // the queue it finds. A queue added after that removal ran is seen here as a dead key and withdrawn by this
        // call; a
        // queue added before it is found and ended by Remove. Rejected: the check under the lock (a callback while it
        // is held).
        if (added && target is { } alive && targetExists is not null && !targetExists(alive))
        {
            _Withdraw(key, queue);
            return EnqueueResult.Ended;
        }

        return queue.TryEnqueue(item, queuePerTarget.Ceiling);
    }

    /// <summary>Removes a queue this call added for a target that ended meanwhile, and ends it like
    /// <see cref="Remove"/>.</summary>
    /// <param name="key">The target key.</param>
    /// <param name="queue">The queue that was added.</param>
    private void _Withdraw(string key, SerialQueue queue)
    {
        lock (_Lock)
        {
            if (_Queues.TryGetValue(key, out SerialQueue? current) && ReferenceEquals(current, queue))
            {
                _ = _Queues.Remove(key);
            }
        }

        // Outside the lock, as in Remove: a racing submit that joined the new queue is answered NotFound.
        queue.End(new QueueRejection(new CommandError(CommandErrorCode.NotFound, Invariant($"Target {key} has ended."), "target")));
    }

    /// <summary>The commands waiting on a queue, for tests; 0 for a queue that does not exist.</summary>
    /// <param name="key">The queue key.</param>
    /// <returns>The count.</returns>
    internal long WaitingOn(string key)
    {
        lock (_Lock)
        {
            return _Queues.TryGetValue(key, out SerialQueue? queue)
                ? queue.Waiting
                : 0;
        }
    }

    /// <summary>Removes the queue of an ended target: its queued commands answer NotFound.</summary>
    /// <param name="target">The target.</param>
    internal void Remove(TargetInstanceId target)
    {
        string key = target.ToString();
        SerialQueue? queue;
        lock (_Lock)
        {
            _ = _Queues.Remove(key, out queue);
        }

        // Outside the lock: ending answers the queued commands, which completes their callers and writes log entries.
        queue?.End(new QueueRejection(new CommandError(CommandErrorCode.NotFound, Invariant($"Target {key} has ended."), "target")));
    }

    /// <summary>Ends every queue at shutdown: queued commands answer InvalidState; running ones finish.</summary>
    internal void CompleteAll()
    {
        QueueRejection rejection = new(new CommandError(CommandErrorCode.InvalidState, "The application is shutting down; the command did not run."));
        Dictionary<string, SerialQueue> empty = new(StringComparer.Ordinal);
        Dictionary<string, SerialQueue> ended;
        lock (_Lock)
        {
            if (_Closed is not null)
            {
                return;
            }

            _Closed = rejection;
            ended = _Queues;
            _Queues = empty;
        }

        // Outside the lock, as in Remove: no queue joins after _Closed is set, and the swapped-out dictionary is
        // reached by no
        // other thread, so it holds every queue and is read alone.
        foreach (SerialQueue queue in ended.Values)
        {
            queue.End(rejection);
        }
    }
}

/// <summary>
/// The command a flow is running and the chain of commands that started it; async-local, so a handler that submits
/// another
/// command on its own queue (also A → B → A) is refused instead of waiting for itself.
/// </summary>
/// <param name="queueKey">The queue the command runs on, or <see langword="null"/> for a read.</param>
/// <param name="name">The command name.</param>
/// <param name="kind">The command kind.</param>
/// <param name="parent">The scope of the caller, or <see langword="null"/>.</param>
/// <param name="origin">Who submitted the command; the popup service stamps the page of a popup opened from code by
/// it.</param>
internal sealed class CommandScope(string? queueKey, string name, CommandKind kind, CommandScope? parent,
    CommandOrigin origin)
{
    /// <summary>The scope of the current flow.</summary>
    internal static AsyncLocal<CommandScope?> Current { get; } = new();

    /// <summary>The queue the command runs on, or <see langword="null"/>.</summary>
    internal string? QueueKey { get; } = queueKey;

    /// <summary>The command name.</summary>
    internal string Name { get; } = name;

    /// <summary>The command kind.</summary>
    internal CommandKind Kind { get; } = kind;

    /// <summary>The scope that started this one.</summary>
    internal CommandScope? Parent { get; } = parent;

    /// <summary>Who submitted the command (its <see cref="CommandContext.Origin"/>).</summary>
    internal CommandOrigin Origin { get; } = origin;

    /// <summary>Finds the command of this chain that runs on <paramref name="key"/>.</summary>
    /// <param name="key">The queue key.</param>
    /// <param name="running">The command of the chain on that queue.</param>
    /// <returns><see langword="true"/> when one of the chain holds the queue.</returns>
    internal bool Holds(string key, [NotNullWhen(true)] out CommandScope? running)
    {
        for (CommandScope? scope = this; scope is not null; scope = scope.Parent)
        {
            if (string.Equals(scope.QueueKey, key, StringComparison.Ordinal))
            {
                running = scope;
                return true;
            }
        }

        running = null;
        return false;
    }
}
