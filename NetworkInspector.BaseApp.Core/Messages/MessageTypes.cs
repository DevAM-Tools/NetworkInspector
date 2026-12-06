// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Messages;

/// <summary>The kind of a message, most severe first.</summary>
public enum MessageType : byte
{
    /// <summary>Something failed; a person should look at it.</summary>
    Error,

    /// <summary>Something is off; the application keeps working.</summary>
    Warning,

    /// <summary>Progress worth knowing.</summary>
    Info,
}

/// <summary>Takes messages of every part of the application: the core, plugins, and agents report through it.</summary>
/// <seealso cref="MessageHub"/>
public interface IMessageSink
{
    /// <summary>Reports one message. Never blocks and never throws for a valid call.</summary>
    /// <param name="type">The kind of the message.</param>
    /// <param name="source">Who reports, for example a plugin's UI name or <c>settings</c>.</param>
    /// <param name="text">What happened, one or more sentences.</param>
    /// <param name="exception">The exception behind the message, or <see langword="null"/>.</param>
    void Emit(MessageType type, string source, string text, Exception? exception = null);

    /// <summary>Reports one message that belongs to one instance; agents read the instance and its display name with
    /// the message
    /// and narrow the list to it. Never blocks and never throws for a valid call.</summary>
    /// <param name="type">The kind of the message.</param>
    /// <param name="source">Who reports.</param>
    /// <param name="text">What happened.</param>
    /// <param name="instance">The instance, <c>kind:instance</c> (for example <c>counter:1</c>), or
    /// <see langword="null"/> for none,
    /// which is the same as the overload without it.</param>
    /// <param name="exception">The exception behind the message, or <see langword="null"/>: an instance that fails
    /// names both, so
    /// the entry shows the instance's badge and the details show the exception (with its stack trace while
    /// <c>messages.stackTraces</c> is on).</param>
    /// <remarks>Equal messages of two instances are two entries: the instance is part of the key that counts
    /// repeats.</remarks>
    /// <example>
    /// <code>
    /// messages.Emit(MessageType.Info, "Sample Application", "Counting to 10 started.", "counter:1");
    /// messages.Emit(MessageType.Error, "Sample Application", "Saving failed.", "counter:1", exception);
    /// </code>
    /// </example>
    void Emit(MessageType type, string source, string text, string? instance, Exception? exception = null);
}

/// <summary>The identity of one message entry: increases with every new entry of a hub, never reused.</summary>
/// <param name="Value">The id; 0 is no entry.</param>
public readonly record struct MessageId(long Value);

/// <summary>One entry of the message list as read at one moment.</summary>
/// <param name="Id">The entry's id.</param>
/// <param name="Type">The kind of the message.</param>
/// <param name="Source">Who reported it.</param>
/// <param name="Text">The shown text: the full text, or its first <c>messages.textSize</c> bytes plus
/// <c>… (shortened)</c> when
/// <paramref name="Shortened"/>; the log file keeps the full text.</param>
/// <param name="Shortened">Whether <paramref name="Text"/> was shortened.</param>
/// <param name="ExceptionText">The exception chain as <c>Type: message</c> per level (at most 16 levels, no stack
/// trace), or
/// <see langword="null"/>.</param>
/// <param name="Count">How often the message arrived (1 for a single message).</param>
/// <param name="First">When it arrived first.</param>
/// <param name="Last">When it arrived last.</param>
/// <param name="Instance">The instance the message belongs to, <c>kind:instance</c>, or <see langword="null"/> for
/// none; kept after
/// the instance ended.</param>
/// <param name="Returned">Whether the entry started because its message arrived again after a person or an agent
/// deleted the
/// previous entry of the same message; the hub remembers at most <c>messages.entries</c> deleted messages, and a clear
/// remembers none.</param>
/// <param name="StackTrace">The stack frames of the exception chain that <paramref name="ExceptionText"/> does not
/// repeat (the frames
/// of each level, the inner levels' <c>Type: message</c> between them), shortened like <paramref name="Text"/> at
/// <c>messages.textSize</c> with <c>… (shortened)</c>; <see langword="null"/> without an exception, when no level has
/// frames
/// (an exception that was never thrown), or when the setting <c>messages.stackTraces</c> was off at the entry's arrival
/// (its
/// default: frames name files, folders, and user names; the log file keeps them either way).</param>
public sealed record MessageEntry(MessageId Id, MessageType Type, string Source, string Text, bool Shortened,
    string? ExceptionText, long Count, DateTimeOffset First, DateTimeOffset Last, string? Instance = null,
        bool Returned = false,
    string? StackTrace = null);

/// <summary>The counters of the message list, read in O(1).</summary>
/// <param name="Errors">Error entries in the list.</param>
/// <param name="Warnings">Warning entries in the list.</param>
/// <param name="Infos">Info entries in the list.</param>
/// <param name="UnseenErrors">Error entries that arrived or repeated since the last seen mark.</param>
/// <param name="UnseenWarnings">Warning entries that arrived or repeated since the last seen mark.</param>
/// <param name="Removed">Entries the ring removed because <c>messages.entries</c> was reached, cumulative since the hub
/// was
/// created; they are not in the list and not in the type counts (deleted and cleared entries do not count).</param>
public readonly record struct MessageCounts(long Errors, long Warnings, long Infos, long UnseenErrors,
    long UnseenWarnings,
    long Removed);
