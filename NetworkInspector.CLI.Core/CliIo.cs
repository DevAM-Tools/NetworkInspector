// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.CLI;

/// <summary>
/// Optional delegate replacing <see cref="LiveSource.TryListInterfaces"/> during automated CLI tests so tests never
/// open host network adapters or drivers.
/// </summary>
internal delegate bool LiveInterfaceProbe(
    LiveSourceOptions options,
    [NotNullWhen(true)] out IReadOnlyList<LiveInterfaceInfo>? interfaces,
    [NotNullWhen(false)] out LiveCaptureError? error);

/// <summary>
/// The two text writers of a command run: <see cref="Out"/> for results the user asked for (lists, values, JSON) and
/// <see cref="Error"/> for diagnostics (errors, warnings, progress, plugin log lines). Tests inject their own writers,
/// so
/// parallel tests never share the console. The record is immutable; the writers are not thread-safe, so code that can
/// write from
/// several threads (the plugin log) locks <see cref="Error"/> itself before it writes.
/// </summary>
/// <param name="Out">Receives results.</param>
/// <param name="Error">Receives diagnostics.</param>
internal sealed record CliIo(TextWriter Out, TextWriter Error)
{
    /// <summary>
    /// The folder against which relative path arguments that are stored are resolved
    /// (<c>ni settings set plugins.paths</c> stores
    /// full paths); the process directory at creation unless a test sets another. Output paths are not affected: they
    /// resolve
    /// against the current directory like any file argument.
    /// </summary>
    internal string BaseDirectory { get; init; } = Environment.CurrentDirectory;

    /// <summary>Optional test override for the built-in plugin list loaded by <see cref="CliPluginSession"/>.</summary>
    internal IReadOnlyList<Type>? BuiltInPlugins { get; init; }

    /// <summary>Optional test override for live interface discovery in <see cref="InterfacesCommand"/>.</summary>
    internal LiveInterfaceProbe? InterfaceProbe { get; init; }

    /// <summary>
    /// Optional binary standard-output stream used by <see cref="CliStdoutTarget"/> when streaming frames or packets;
    /// when
    /// <see langword="null"/> in text-only test harnesses, <see cref="CliStdoutTarget"/> bridges UTF-8 output onto
    /// <see cref="Out"/>.
    /// </summary>
    internal Stream? OutStream { get; init; }

    /// <summary>Clock used by <see cref="CliStop"/> to schedule the 1-second shutdown waiting hint.</summary>
    internal TimeProvider Time { get; init; } = TimeProvider.System;

    /// <summary>
    /// <see langword="true"/> when running the real console process so <see cref="CliStop"/> hooks
    /// <see cref="Console.CancelKeyPress"/>,
    /// <see cref="PosixSignal.SIGTERM"/>, and <see cref="Environment.Exit(int)"/> on a second stop signal.
    /// </summary>
    internal bool OwnsProcess { get; init; }

    /// <summary>Optional test callback invoked when a command creates its <see cref="CliStop"/> coordinator.</summary>
    internal Action<CliStop>? OnStopCreated { get; init; }

    /// <summary>Creates the writers and standard-output stream of the real console process.</summary>
    /// <returns>An instance over <see cref="Console.Out"/>, <see cref="Console.Error"/>, and
    /// <see cref="Console.OpenStandardOutput()"/>.</returns>
    internal static CliIo FromConsole() => new(Console.Out, Console.Error)
    {
        OutStream = Console.OpenStandardOutput(),
        OwnsProcess = true,
    };
}
