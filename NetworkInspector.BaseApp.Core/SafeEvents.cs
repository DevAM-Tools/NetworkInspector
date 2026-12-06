// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core;

/// <summary>
/// Raises an event so that one throwing handler neither stops the others nor reaches the raiser: each handler runs in
/// its own
/// <c>try</c>, and a failure becomes one Error message. Never call under a lock (a handler may take locks of its own).
/// Stateless; thread-safe.
/// </summary>
internal static class SafeEvents
{
    /// <summary>Calls every handler of <paramref name="handlers"/> with <see cref="EventArgs.Empty"/>.</summary>
    /// <param name="handlers">The event's delegate, or <see langword="null"/> when nobody subscribed.</param>
    /// <param name="sender">The sender passed to each handler.</param>
    /// <param name="messages">Where a failing handler is reported.</param>
    /// <param name="source">Message source of the report.</param>
    /// <param name="eventName">Event name in the report, for example <c>MessageHub.Changed</c>.</param>
    internal static void Raise(EventHandler? handlers, object sender, IMessageSink messages, string source,
        string eventName)
    {
        if (handlers is null)
        {
            return;
        }

        foreach (Delegate handler in handlers.GetInvocationList())
        {
            // Catch everything a handler throws: a subscriber is foreign code, and the raiser must stay alive.
            try
            {
                ((EventHandler)handler)(sender, EventArgs.Empty);
            }
            catch (Exception exception)
            {
                messages.Emit(MessageType.Error, source, Invariant(
                    $"A handler of {eventName} failed: {SafeExceptionText.Message(exception)}"), exception);
            }
        }
    }

    /// <summary>Calls every handler of <paramref name="handlers"/> with <paramref name="args"/>.</summary>
    /// <typeparam name="T">The event argument type.</typeparam>
    /// <param name="handlers">The event's delegate, or <see langword="null"/> when nobody subscribed.</param>
    /// <param name="sender">The sender passed to each handler.</param>
    /// <param name="args">The event arguments.</param>
    /// <param name="messages">Where a failing handler is reported.</param>
    /// <param name="source">Message source of the report.</param>
    /// <param name="eventName">Event name in the report.</param>
    internal static void Raise<T>(EventHandler<T>? handlers, object sender, T args, IMessageSink messages,
        string source, string eventName)
    {
        if (handlers is null)
        {
            return;
        }

        foreach (Delegate handler in handlers.GetInvocationList())
        {
            // Catch everything a handler throws: a subscriber is foreign code, and the raiser must stay alive.
            try
            {
                ((EventHandler<T>)handler)(sender, args);
            }
            catch (Exception exception)
            {
                messages.Emit(MessageType.Error, source, Invariant(
                    $"A handler of {eventName} failed: {SafeExceptionText.Message(exception)}"), exception);
            }
        }
    }
}

/// <summary>
/// Reads exception texts without trusting them: a getter of a foreign exception may throw. Stateless; thread-safe.
/// </summary>
internal static class SafeExceptionText
{
    /// <summary>The most exception levels <see cref="Describe"/> walks; a longer inner chain is cut there.</summary>
    private const int _MaxLevels = 16;

    /// <summary>The text that stands for a message or stack trace whose getter threw.</summary>
    private const string _Unavailable = "(message unavailable)";

    /// <summary>The message of <paramref name="exception"/>, or <c>(message unavailable)</c> when its getter
    /// throws.</summary>
    /// <param name="exception">The exception.</param>
    /// <returns>The message text.</returns>
    internal static string Message(Exception exception)
    {
        // Security: a hostile exception type can throw from Message; the emitter must not break on it.
        try
        {
            return exception.Message;
        }
        catch (Exception)
        {
            return _Unavailable;
        }
    }

    /// <summary>
    /// The exception chain as <c>Type: message</c> per level, joined by <c> ---&gt; </c>, at most 16 levels; with
    /// <paramref name="withStackTrace"/> each level adds its stack trace on the following lines.
    /// </summary>
    /// <param name="exception">The outermost exception.</param>
    /// <param name="withStackTrace">Whether stack traces are added (the log file whole; the hub keeps them shortened
    /// for the
    /// details while <c>messages.stackTraces</c> is on).</param>
    /// <returns>The description.</returns>
    internal static string Describe(Exception exception, bool withStackTrace = false)
    {
        StringBuilder text = new();
        Exception? level = exception;
        for (int depth = 0; level is not null && depth < _MaxLevels; depth++)
        {
            if (depth > 0)
            {
                _ = text.Append(" ---> ");
            }

            _ = text.Append(level.GetType().FullName).Append(": ").Append(Message(level));
            if (withStackTrace)
            {
                string? trace = _StackTrace(level);
                if (!string.IsNullOrEmpty(trace))
                {
                    _ = text.Append('\n').Append(trace);
                }
            }

            level = _Inner(level);
        }

        return text.ToString();
    }

    /// <summary>The stack trace of <paramref name="exception"/>, read guarded.</summary>
    /// <param name="exception">The exception.</param>
    /// <returns>The stack trace, <see langword="null"/>, or <c>(message unavailable)</c>.</returns>
    private static string? _StackTrace(Exception exception)
    {
        try
        {
            return exception.StackTrace;
        }
        catch (Exception)
        {
            return _Unavailable;
        }
    }

    /// <summary>The inner exception of <paramref name="exception"/>, read guarded.</summary>
    /// <param name="exception">The exception.</param>
    /// <returns>The inner exception, or <see langword="null"/> when there is none or its getter throws.</returns>
    private static Exception? _Inner(Exception exception)
    {
        try
        {
            return exception.InnerException;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
