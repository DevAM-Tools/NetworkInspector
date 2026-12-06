// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Hosting;

/// <summary>Reports a background task that failed without being awaited as one Error, and keeps the process
/// alive.</summary>
/// <remarks>Thread safety: the event may be raised on the finalizer thread; the hub is thread-safe and collapses
/// repeats.</remarks>
internal sealed class UnobservedTaskReporter : IDisposable
{
    /// <summary>The hub.</summary>
    private readonly IMessageSink _Messages;

    /// <summary>Subscribes <see cref="TaskScheduler.UnobservedTaskException"/>.</summary>
    /// <param name="messages">The hub.</param>
    public UnobservedTaskReporter(IMessageSink messages)
    {
        _Messages = messages;
        TaskScheduler.UnobservedTaskException += _OnUnobserved;
    }

    /// <summary>One Error per failing task; the exception is marked observed.</summary>
    /// <param name="sender">The scheduler.</param>
    /// <param name="args">The event.</param>
    private void _OnUnobserved(object? sender, UnobservedTaskExceptionEventArgs args)
    {
        _Messages.Emit(MessageType.Error, "Unobserved task", "A background task failed without being awaited.", args.Exception);
        args.SetObserved();
    }

    /// <summary>Unsubscribes.</summary>
    public void Dispose() => TaskScheduler.UnobservedTaskException -= _OnUnobserved;
}

/// <summary>Writes one Error line to standard error and the log file when an unhandled exception is about to end the
/// process,
/// naming the plugin whose code is on the failing stack.</summary>
/// <remarks>
/// Security: this handler cannot prevent the termination (a plugin runs in this process; .NET ends the process on an
/// unhandled
/// exception of any thread; a stack overflow and an out-of-memory condition never reach a handler). Mitigation: the
/// handler runs
/// before the runtime ends the process, writes one line, and flushes it, bounded by a wait of 2 s (the process is
/// ending and must not
/// hang on a stuck disk). Rejected: swallowing the exception and continuing (the state after an unhandled fault is
/// unknown), and
/// out-of-process plugins (a later redesign). Residual risk: the process ends; work in flight is lost; a fault that
/// never reaches the
/// handler leaves no line. The line carries exception text of plugin code: attacker-controlled text, so control
/// characters are
/// replaced and the text is shortened to 2,000 characters with the count of the dropped characters named.
/// <para>Thread safety: the handler runs on the faulting thread; it reads immutable fields; no lock.</para>
/// </remarks>
internal sealed class UnhandledExceptionReporter : IDisposable
{
    /// <summary>The longest line part from exception text.</summary>
    private const int _MaxText = 2_000;

    /// <summary>The bounded wait of the log line.</summary>
    private static readonly TimeSpan _Wait = TimeSpan.FromSeconds(2);

    /// <summary>Standard error.</summary>
    private readonly TextWriter _Error;

    /// <summary>The log file, or null.</summary>
    private readonly LogFile? _Log;

    /// <summary>The clock.</summary>
    private readonly TimeProvider _Time;

    /// <summary>Maps a load context to the plugin text.</summary>
    private readonly Func<AssemblyLoadContext, string?> _PluginNameOf;

    /// <summary>Subscribes <see cref="AppDomain.UnhandledException"/>.</summary>
    /// <param name="error">Standard error of the process.</param>
    /// <param name="log">The log file, or null when none could be opened.</param>
    /// <param name="time">The clock of the log line.</param>
    /// <param name="pluginNameOf">Maps a plugin load context to the plugin's text (<c>UI name (name)</c>), or
    /// null.</param>
    public UnhandledExceptionReporter(TextWriter error, LogFile? log, TimeProvider time, Func<AssemblyLoadContext,
        string?> pluginNameOf)
    {
        _Error = error;
        _Log = log;
        _Time = time;
        _PluginNameOf = pluginNameOf;
        AppDomain.CurrentDomain.UnhandledException += _OnUnhandled;
    }

    /// <summary>The event handler.</summary>
    /// <param name="sender">The domain.</param>
    /// <param name="args">The event.</param>
    private void _OnUnhandled(object sender, UnhandledExceptionEventArgs args) => Report(args.ExceptionObject);

    /// <summary>Builds the line and writes it. Never throws.</summary>
    /// <param name="exceptionObject">The event's object; not always an <see cref="Exception"/>.</param>
    internal void Report(object? exceptionObject)
    {
        try
        {
            // (1) The line, from sanitized text.
            string line = exceptionObject is Exception exception
                ? _ExceptionLine(exception)
                : Invariant($"Unhandled non-exception object of type {exceptionObject?.GetType().Name ?? "null"}, the application ends now.");

            // (2) Standard error, flushed now.
            _Error.WriteLine(line);
            _Error.Flush();

            // (3) The log file, written and flushed before the runtime ends the process.
            if (_Log is { Enabled: true } log)
            {
                _ = log.TryWriteNow(_Time.GetUtcNow(), "Error", "Process", line, _Wait);
            }
        }
        catch (Exception failure) when (failure is IOException
            or ObjectDisposedException
            or InvalidOperationException
            or UnauthorizedAccessException
            or ArgumentException)
        {
            // Invariant: the process is ending and no channel is left to report a failure of the report itself; the
            // runtime prints the
            // original exception next.
            _ = failure;
        }
    }

    /// <summary>The line of an exception, naming the plugin on its stack.</summary>
    /// <param name="exception">The exception.</param>
    /// <returns>The line.</returns>
    private string _ExceptionLine(Exception exception)
    {
        string text = Sanitize(Invariant($"{exception.GetType().FullName}: {exception.Message}"));
        string line = Invariant($"Unhandled exception, the application ends now: {text}.");
        return PluginAttribution.TryFind(exception, _PluginNameOf, out string? plugin)
            ? Invariant($"{line} Code of plugin {Sanitize(plugin)} is on the failing stack.")
            : line;
    }

    /// <summary>Replaces control characters and shortens to 2,000 characters, naming the dropped count.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The safe text.</returns>
    internal static string Sanitize(string text)
    {
        StringBuilder safe = new(Math.Min(text.Length, _MaxText) + 40);
        foreach (char c in text.AsSpan(0, Math.Min(text.Length, _MaxText)))
        {
            _ = safe.Append(char.IsControl(c) ? '?' : c);
        }

        if (text.Length > _MaxText)
        {
            _ = safe.Append(Invariant($"… ({text.Length - _MaxText} more characters)"));
        }

        return safe.ToString();
    }

    /// <summary>Unsubscribes.</summary>
    public void Dispose() => AppDomain.CurrentDomain.UnhandledException -= _OnUnhandled;
}

/// <summary>Finds the plugin whose code is on the stack of an exception. Stateless; thread-safe.</summary>
internal static class PluginAttribution
{
    /// <summary>
    /// The prefix of the name of every plugin load context. Sync: <c>PluginLoadContext</c> in
    /// NetworkInspector.Plugins.Loader
    /// names its context <c>Plugin:{assembly file name without extension}</c>.</summary>
    internal const string ContextPrefix = "Plugin:";

    /// <summary>The deepest chain walked: a hostile chain must not hang the crash handler (crash-path tuning
    /// value).</summary>
    private const int _MaxDepth = 16;

    /// <summary>Walks the exception and its inner exceptions (innermost first, at most 16 levels) and the frames of
    /// each stack; the
    /// first frame whose declaring assembly lives in a plugin context identifies the plugin.</summary>
    /// <param name="exception">The fault; null finds nothing.</param>
    /// <param name="pluginNameOf">Maps the context to the plugin text; when it returns null the text is the context
    /// name without the
    /// prefix.</param>
    /// <param name="plugin">The plugin text.</param>
    /// <returns><see langword="true"/> when a plugin frame was found.</returns>
    public static bool TryFind(Exception? exception, Func<AssemblyLoadContext, string?> pluginNameOf, [NotNullWhen(
        true)] out string? plugin)
    {
        ArgumentNullException.ThrowIfNull(pluginNameOf);
        plugin = exception is null
            ? null
            : _Visit(exception, 0, pluginNameOf);
        return plugin is not null;
    }

    /// <summary>Visits one exception: inner ones first, then its own frames.</summary>
    /// <param name="current">The exception.</param>
    /// <param name="depth">The depth.</param>
    /// <param name="pluginNameOf">The name mapping.</param>
    /// <returns>The plugin text, or null.</returns>
    private static string? _Visit(Exception current, int depth, Func<AssemblyLoadContext, string?> pluginNameOf)
    {
        if (depth > _MaxDepth)
        {
            return null;
        }

        if (current is AggregateException aggregate)
        {
            foreach (Exception inner in aggregate.InnerExceptions)
            {
                if (_Visit(inner, depth + 1, pluginNameOf) is { } found)
                {
                    return found;
                }
            }
        }
        else if (current.InnerException is { } inner && _Visit(inner, depth + 1, pluginNameOf) is { } found)
        {
            return found;
        }

        foreach (StackFrame frame in new StackTrace(current, fNeedFileInfo: false).GetFrames())
        {
            Assembly? assembly = frame.GetMethod()?.DeclaringType?.Assembly;
            if (assembly is null || AssemblyLoadContext.GetLoadContext(assembly) is not { } context
                || context.Name?.StartsWith(ContextPrefix, StringComparison.Ordinal) != true)
            {
                continue;
            }

            if (pluginNameOf(context) is { } named)
            {
                return named;
            }

            return context.Name[ContextPrefix.Length..];
        }

        return null;
    }
}
