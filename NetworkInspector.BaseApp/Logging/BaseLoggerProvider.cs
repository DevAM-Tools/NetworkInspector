// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Logging;

/// <summary>Writes .NET log output of the host, the application, and plugins to the application's log file at the level
/// of
/// <c>log.level</c>.</summary>
/// <remarks>Thread safety: the level is one int written with <c>Volatile.Write</c> and read with <c>Volatile.Read</c>;
/// the file
/// reference is published once with <c>Volatile.Write</c> when the composition exists (before that, nothing is
/// written).
/// <c>LogFile.Write</c> never blocks.
/// <para>Security: every line passes the <see cref="SecretRedactor"/>, so a token or start key that a framework logs (a
/// request URL
/// with <c>/start?key=…</c>) is replaced by <c>***</c> before it reaches the disk.</para></remarks>
/// <param name="time">The clock of the lines.</param>
/// <param name="redactor">The redactor of the live secrets.</param>
internal sealed class BaseLoggerProvider(TimeProvider time, SecretRedactor redactor) : ILoggerProvider
{
    /// <summary>The clock of the lines.</summary>
    private readonly TimeProvider _Time = time;

    /// <summary>The redactor of the live secrets.</summary>
    private readonly SecretRedactor _Redactor = redactor;

    /// <summary>The lowest level written, as an int (<see cref="LogLevel.None"/> writes nothing).</summary>
    private int _Minimum = (int)LogLevel.Warning;

    /// <summary>The log file, once attached.</summary>
    private LogFile? _File;

    /// <summary>Sets the lowest level written; <see cref="LogLevel.None"/> writes nothing.</summary>
    /// <param name="level">The level.</param>
    public void SetLevel(LogLevel level) => Volatile.Write(ref _Minimum, (int)level);

    /// <summary>Starts writing to <paramref name="log"/>; lines before this call are not kept.</summary>
    /// <param name="log">The log file, or null when none could be opened.</param>
    public void Attach(LogFile? log) => Volatile.Write(ref _File, log);

    /// <summary>Creates a logger for <paramref name="categoryName"/>; the category is written as the line's
    /// source.</summary>
    /// <param name="categoryName">The category.</param>
    /// <returns>The logger.</returns>
    public ILogger CreateLogger(string categoryName) => new BaseLogger(this, categoryName);

    /// <summary>Stops writing; the log file is owned by the composition and not disposed here.</summary>
    public void Dispose() => Volatile.Write(ref _File, null);

    /// <summary>The level of <c>log.level</c>: <c>off</c> 0, <c>error</c> 1, <c>warning</c> 2, <c>information</c> 3,
    /// <c>debug</c> 4.</summary>
    /// <param name="name">The enumeration name.</param>
    /// <returns>The .NET level.</returns>
    internal static LogLevel LevelOf(string? name) => name switch
    {
        "off" => LogLevel.None,
        "error" => LogLevel.Error,
        "information" => LogLevel.Information,
        "debug" => LogLevel.Debug,
        _ => LogLevel.Warning,
    };

    /// <summary>The fixed text of a level.</summary>
    /// <param name="level">The level.</param>
    /// <returns>The text.</returns>
    private static string _LevelText(LogLevel level) => level switch
    {
        LogLevel.Trace => "Trace",
        LogLevel.Debug => "Debug",
        LogLevel.Information => "Information",
        LogLevel.Warning => "Warning",
        LogLevel.Error => "Error",
        _ => "Critical",
    };

    /// <summary>One category's logger. Thread-safe: reads the provider's published state only.</summary>
    /// <param name="provider">The provider.</param>
    /// <param name="category">The category, written as the source.</param>
    private sealed class BaseLogger(BaseLoggerProvider provider, string category) : ILogger
    {
        /// <inheritdoc/>
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        /// <inheritdoc/>
        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None && (int)logLevel >= Volatile.Read(
            ref provider._Minimum)
            && Volatile.Read(ref provider._Minimum) != (int)LogLevel.None && Volatile.Read(ref provider
                ._File) is { Enabled: true };

        /// <inheritdoc/>
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState,
            Exception?, string> formatter)
        {
            ArgumentNullException.ThrowIfNull(formatter);
            LogFile? file = Volatile.Read(ref provider._File);
            if (file is null || !IsEnabled(logLevel))
            {
                return;
            }

            // No stack trace in the line: the type and message say what failed; the hub keeps a full exception a
            // component emits.
            string text = formatter(state, exception);
            if (exception is not null)
            {
                text = Invariant($"{text} ({exception.GetType().Name}: {exception.Message})");
            }

            file.Write(provider._Time.GetUtcNow(), _LevelText(logLevel),
                provider._Redactor.Redact(category), provider._Redactor.Redact(text));
        }
    }
}
