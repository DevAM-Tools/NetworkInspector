// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.CLI.Commands;

/// <summary>
/// The session helpers that <c>export</c>, <c>convert</c>, and the inspection commands share: two-stage stop-signal
/// handling,
/// standard-output flag checks, opening sources (including non-blocking multi-<c>live:</c> pumps), the BLF cache
/// option, the
/// text of a refused target, the cleanup of an unfinished output, and the settling of replaced outputs. Stateless;
/// thread-safe.
/// </summary>
internal static class CliCommandSupport
{
    #region Internal API

    /// <summary>
    /// Validates that file-only options (<c>--split-size</c>, <c>--split-count</c>, <c>--overwrite</c>) are not
    /// combined with
    /// standard output.
    /// </summary>
    /// <param name="splitSize">Configured split size in MiB (<c>0</c> when unset).</param>
    /// <param name="splitCount">Configured split count (<c>0</c> when unset).</param>
    /// <param name="overwrite">Whether <c>--overwrite</c> was passed.</param>
    /// <returns>The refusal reason without the leading <c>Error: </c> prefix, or <see langword="null"/> when
    /// valid.</returns>
    internal static string? CheckStdoutFlags(long splitSize, int splitCount, bool overwrite)
    {
        if (splitSize > 0)
        {
            return "Option '--split-size' cannot be used when writing to standard output.";
        }

        if (splitCount > 0)
        {
            return "Option '--split-count' cannot be used when writing to standard output.";
        }

        if (overwrite)
        {
            return "Option '--overwrite' cannot be used when writing to standard output.";
        }

        return null;
    }

    /// <summary>
    /// Applies the BLF cache option (<c>--blf-cache-size</c>) to BLF sources that do not set it themselves. The
    /// command-line
    /// option is only a default: a <c>cacheBudgetBytes</c> given in the source spec wins, and sources of other kinds
    /// never see it.
    /// </summary>
    /// <param name="config">The parsed source.</param>
    /// <param name="blfCacheBudgetBytes">The budget in bytes; 0 leaves the source as it is.</param>
    /// <returns>The source with the default option, or <paramref name="config"/> itself.</returns>
    internal static SourceConfig WithBlfCache(SourceConfig config, int blfCacheBudgetBytes) =>
        string.Equals(config.Registration.Kind, "BLF", StringComparison.OrdinalIgnoreCase) && blfCacheBudgetBytes > 0
            ? config.WithDefaultOption("cacheBudgetBytes", blfCacheBudgetBytes.ToString(CultureInfo.InvariantCulture))
            : config;

    /// <summary>
    /// Creates, registers, and starts every source in the order given (the order is the round-robin order of the
    /// loops); one
    /// error line and an exit code when one fails, and the sources after it are not opened. When two or more sources
    /// include a
    /// <c>Live</c> source, live sources are wrapped in <see cref="CliMultiLiveSourcePump"/> so silent interfaces never
    /// stall active ones.
    /// </summary>
    /// <param name="configs">The parsed sources.</param>
    /// <param name="stack">The stack whose settings the sources read.</param>
    /// <param name="storedLimit">Returns the stored value of a limit key, or <see langword="null"/>; the sources' limit
    /// options start there.</param>
    /// <param name="frames">The registry that gives each source its id.</param>
    /// <param name="sources">Receives the sources that were created (the caller disposes them, also after a
    /// failure).</param>
    /// <param name="io">Receives the error line.</param>
    /// <returns><see cref="ExitCode.Success"/> or the exit code of the failure.</returns>
    internal static int OpenSources(List<SourceConfig> configs, Stack stack, Func<string, LimitValue?> storedLimit,
        FrameInterfaceRegistry frames, List<IFrameSource> sources, CliIo io)
    {
        bool wrapLiveSources = configs.Count >= 2
            && configs.Exists(static cfg => string.Equals(cfg.Registration.Kind, "Live", StringComparison
                .OrdinalIgnoreCase));
        CliLiveReadySignal? sharedLiveSignal = null;

        foreach (SourceConfig config in configs)
        {
            try
            {
                // An expected failure comes back as an error value: an invalid option text is the user's mistake (exit
                // 1), anything
                // else (missing file, bad header) is a source that cannot be opened (exit 2).
                // A stored limit that the option's range refuses is reported as a warning and the default applies: a
                // stale stored
                // value must neither stop the run nor pass unnoticed.
                if (!config.TryCreateSource(stack.Settings, storedLimit, out IFrameSource? source,
                    out PluginError? error,
                    ignored => io.Error.WriteLine("Warning: " + ignored.Message)))
                {
                    io.Error.WriteLine(error.Value.Code == PluginErrorCode.InvalidOption
                        ? "Error: " + error.Value.Message
                        : "Error opening source: " + error.Value.Message);
                    return error.Value.Code == PluginErrorCode.InvalidOption
                        ? (int)ExitCode.ArgumentError
                        : (int)ExitCode.SourceOpenError;
                }

                // The source goes into the caller's list before it is registered and started, so the caller disposes it
                // even
                // when RegisterSource or Start throws. The registry gives the source its id; Start needs the id and the
                // registry.
                sources.Add(source);
                FrameSourceId sourceId = frames.RegisterSource(source);
                source.Start(sourceId, frames);

                if (wrapLiveSources
                    && (source is LiveSource || string.Equals(config.Registration.Kind, "Live", StringComparison
                        .OrdinalIgnoreCase)))
                {
                    sharedLiveSignal ??=
                        new();
                    CliMultiLiveSourcePump pump = new(source, sharedLiveSignal);
                    sources[^1] = pump;
                    pump.StartPump();
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // A plugin's source is plugin code: whatever it throws ends this command with an error line, never the
                // process.
                // A cancellation is excluded on purpose: it is not an open failure and propagates to the cancelling
                // command.
                io.Error.WriteLine(Invariant($"Error opening source: {ex.Message}"));
                return (int)ExitCode.SourceOpenError;
            }
        }

        return (int)ExitCode.Success;
    }

    /// <summary>The text for a target that cannot be used; an existing output also says how to replace it.</summary>
    /// <param name="error">The error of <see cref="ExportTargets.TryPrepare"/> or
    /// <see cref="ExportTargets.TryCheck"/>.</param>
    /// <param name="outputPath">The path that was checked or prepared (a split path in a split run), as the caller
    /// built it.</param>
    /// <returns>One line of English text.</returns>
    internal static string TargetText(PluginError? error, string outputPath)
    {
        // Only the plain "Output '...' exists." refusal gets the hint. The other refusals share the error code but are
        // not cured by
        // --overwrite (a folder where a file is wanted, a foreign non-empty folder), so they keep their own text. The
        // text is the
        // only thing that tells them apart, hence the suffix test.
        if (error is { Code: PluginErrorCode.TargetExists } existing && existing.Message.EndsWith(" exists.", StringComparison
            .Ordinal))
        {
            return Invariant($"Output '{Path.GetFullPath(outputPath)}' exists; pass --overwrite to replace it.");
        }

        return error is null
            ? string.Empty
            : error.Value.Message;
    }

    /// <summary>
    /// Runs <paramref name="body"/> under a two-stage <see cref="CliStop"/> coordinator (<c>0</c> on orderly first stop
    /// signal,
    /// <c>130</c> on forced second stop signal during shutdown).
    /// </summary>
    /// <param name="io">Writers, clock, and seams of the command.</param>
    /// <param name="body">Command body receiving the active <see cref="CliStop"/>.</param>
    /// <param name="cancellationToken">Outer cancellation token.</param>
    /// <returns>The command exit code, or <c>130</c> on forced stop.</returns>
    internal static Task<int> RunWithStopAsync(CliIo io, Func<CliStop, Task<int>> body,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(io);
        ArgumentNullException.ThrowIfNull(body);
        CliStop stop = CliStop.Create(io, cancellationToken);
        return stop.UntilEndAsync(_RunStopBodyAsync(stop, body));
    }

    /// <summary>
    /// Writes one line to the error writer from a thread that is not the command's thread (the console thread of
    /// Ctrl+C). The
    /// plugin log and the session lock the error writer itself, because a text writer is not thread-safe and only the
    /// console
    /// writer is synchronized by the runtime; an injected writer is not. Without the same lock the notice could
    /// interleave with
    /// a plugin's line and tear it. Only the write happens under the lock.
    /// </summary>
    /// <param name="error">The error writer of the command; the lock object shared with
    /// <see cref="CliPluginLog"/>.</param>
    /// <param name="line">The line without line break.</param>
    internal static void WriteLocked(TextWriter error, string line)
    {
        ArgumentNullException.ThrowIfNull(error);
        ArgumentNullException.ThrowIfNull(line);
        lock (error)
        {
            error.WriteLine(line);
        }
    }

    /// <summary>
    /// Disposes an unfinished listener and deletes its output (the Core exporters finish their file on <c>Dispose</c>,
    /// so the
    /// delete comes after it). A problem while deleting is a warning; it must not hide the failure that led here.
    /// </summary>
    /// <typeparam name="TListener">The listener type of the command (frame or packet listener).</typeparam>
    /// <param name="listener">The open listener; <see langword="null"/> afterwards.</param>
    /// <param name="currentPath">The path of its output; <see langword="null"/> afterwards.</param>
    /// <param name="isDirectory"><see langword="true"/> for a directory output.</param>
    /// <param name="error">Receives the warnings.</param>
    internal static void DiscardUnfinished<TListener>(ref TListener? listener, ref string? currentPath,
        bool isDirectory, TextWriter error)
        where TListener : class
    {
        // The state is passed by reference and reset at the end, so the caller cannot discard the same output twice
        // (the call is
        // safe to repeat); a null listener means there is nothing unfinished.
        if (listener is null)
        {
            return;
        }

        // Dispose first: the Core exporters complete their file on Dispose, so only after it is there a final file to
        // delete.
        try
        {
            (listener as IDisposable)?.Dispose();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Plugin code: a listener that cannot close does not stop the cleanup of its file.
            error.WriteLine(Invariant($"Warning: closing the unfinished output failed: {ex.Message}"));
        }

        // Then delete whatever is at the output path. A finished output is never passed here: the loops reset the path
        // when they
        // finish a listener, so only the output still being written is removed.
        if (currentPath is not null)
        {
            string? problem = ExportTargets.DeletePartial(Path.GetFullPath(currentPath), isDirectory);
            if (problem is not null)
            {
                error.WriteLine(Invariant($"Warning: the unfinished output '{currentPath}' could not be removed: {problem}"));
            }
        }

        listener = null;
        currentPath = null;
    }

    /// <summary>
    /// Takes back a prepared target whose listener could not be created: whatever the failed attempt left at the path
    /// is removed,
    /// within the staging folder. The text names a leftover that could not be removed.
    /// </summary>
    /// <param name="fullPath">The prepared full path.</param>
    /// <param name="isDirectory"><see langword="true"/> for a directory output.</param>
    /// <param name="message">The reason the listener was not created.</param>
    /// <returns>The reason, extended by the problem of the removal when there was one.</returns>
    internal static string AbandonTarget(string fullPath, bool isDirectory, string message)
    {
        // The path was free (or the old output was moved aside) when it was prepared, so anything there now is from
        // this attempt.
        string? problem = ExportTargets.DeletePartial(fullPath, isDirectory);
        return problem is null
            ? message
            : message + " (" + problem + ")";
    }

    /// <summary>
    /// Writes one warning line to standard error when the live sources of the run lost packets before <c>ni</c> read
    /// them:
    /// in the kernel capture buffer (<see cref="LiveSource.KernelDroppedFrameCount"/>), in the driver or NIC
    /// (<see cref="LiveSource.InterfaceDroppedFrameCount"/>), or cut at the snapshot length
    /// (<see cref="LiveSource.TruncatedFrameCount"/>). Writes nothing when every counter is zero or no live source ran.
    /// </summary>
    /// <param name="error">Standard error of the run.</param>
    /// <param name="sources">The opened sources, a live one possibly wrapped in
    /// <see cref="CliMultiLiveSourcePump"/>.</param>
    /// <remarks>
    /// Without this line a capture that lost packets ends with a summary that looks complete; the counters are read
    /// once, after
    /// the loop, so the per-packet path pays nothing.
    /// Sync: <c>NetworkInspector.CLI/README.md</c> § Operational Notes and
    /// <c>docs/guides/live-capture.md</c> § Troubleshoot (the warning text).
    /// </remarks>
    /// <seealso cref="LiveSource"/>
    internal static void WriteLiveLosses(TextWriter error, IReadOnlyList<IFrameSource> sources)
    {
        ArgumentNullException.ThrowIfNull(error);
        ArgumentNullException.ThrowIfNull(sources);

        // Sum over every live source; a pump owns its live source and exposes it as Inner.
        long kernel = 0;
        long driver = 0;
        long cut = 0;
        for (int i = 0; i < sources.Count; i++)
        {
            IFrameSource source = sources[i] is CliMultiLiveSourcePump pump
                ? pump.Inner
                : sources[i];
            if (source is LiveSource live)
            {
                kernel = checked(kernel + live.KernelDroppedFrameCount);
                driver = checked(driver + live.InterfaceDroppedFrameCount);
                cut = checked(cut + live.TruncatedFrameCount);
            }
        }

        WriteLiveLosses(error, kernel, driver, cut);
    }

    /// <summary>Writes the live-loss warning lines of
    /// <see cref="WriteLiveLosses(TextWriter, IReadOnlyList{IFrameSource})"/> for summed counts.</summary>
    /// <param name="error">Standard error of the run.</param>
    /// <param name="kernel">Packets the kernel capture buffer dropped (0 or more).</param>
    /// <param name="driver">Packets the driver or NIC dropped (0 or more).</param>
    /// <param name="cut">Packets delivered cut at <c>live.snapLength</c> (0 or more).</param>
    internal static void WriteLiveLosses(TextWriter error, long kernel, long driver, long cut)
    {
        ArgumentNullException.ThrowIfNull(error);

        if (kernel > 0 || driver > 0)
        {
            WriteLocked(error, Invariant(
                $"Warning: live capture dropped {kernel} packets in the kernel buffer and {driver} in the driver; raise live.kernelBufferSize or add a capture filter."));
        }

        if (cut > 0)
        {
            WriteLocked(error, Invariant(
                $"Warning: live capture cut {cut} packets at live.snapLength; raise live.snapLength to keep them whole."));
        }
    }

    #endregion

    #region Private helpers

    /// <summary>
    /// Executes <paramref name="body"/> and disposes <paramref name="stop"/> when the run finishes, mapping orderly
    /// stop
    /// cancellation to exit <c>0</c>.
    /// </summary>
    private static async Task<int> _RunStopBodyAsync(CliStop stop, Func<CliStop, Task<int>> body)
    {
        try
        {
            return await body(stop).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stop.IsStopSignaled && !stop.AbortToken.IsCancellationRequested)
        {
            return (int)ExitCode.Success;
        }
        finally
        {
            stop.Dispose();
        }
    }

    #endregion
}
