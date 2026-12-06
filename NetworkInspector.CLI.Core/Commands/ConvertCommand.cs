// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.CLI.Commands;

/// <summary>
/// Frame-level format conversion command.
/// Reads frames from one or more sources and writes them to a target format
/// (PCAPNG, BLF, ASC, or a plugin's frame format) without protocol parsing. Sources and formats come from the plugin
/// registry.
/// A frame is parsed only when <c>--filter</c> is set; without a filter the frames are handed to the exporter as they
/// were read.
/// Stateless; each run owns its sources, listener, and plugin session, and its frame loop is single-threaded.
/// </summary>
internal static class ConvertCommand
{
    #region Types

    /// <summary>
    /// The parsed arguments of one run. Units: <c>MaxFrames</c> and <c>SplitCount</c> count frames and
    /// <c>ProgressInterval</c> is
    /// a frame interval (zero disables each); <c>SplitSizeBytes</c> and <c>BlfCacheBudgetBytes</c> are bytes, already
    /// converted
    /// from the MiB the user typed (zero disables the split / leaves the BLF default).
    /// </summary>
    private sealed record ConvertArguments(
        List<string> SourceSpecs,
        string OutputPath,
        string? OutputFormatSpec,
        string? FilterExpression,
        CliSettingsOptions Settings,
        int MaxFrames,
        long SplitSizeBytes,
        int SplitCount,
        int ProgressInterval,
        int BlfCacheBudgetBytes,
        bool Tolerant,
        bool Overwrite,
        bool Verbose = false)
    {
        /// <summary>Whether frames are streamed to standard output (<c>-o -</c>).</summary>
        internal bool IsStdout => OutputPath == "-";
    }

    #endregion

    #region Public API

    /// <summary>Runs the convert command on the console (the real standard output and error, no cancellation from
    /// outside).</summary>
    /// <param name="args">The arguments after the command name.</param>
    /// <returns>The exit code.</returns>
    internal static Task<int> RunAsync(string[] args) => RunAsync(args, CliIo.FromConsole(), CancellationToken.None);

    /// <summary>Runs the convert command with injected writers.</summary>
    /// <param name="args">The arguments after the command name.</param>
    /// <param name="io">Output and error writers.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>The exit code.</returns>
    internal static Task<int> RunAsync(string[] args, CliIo io, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(io);
        return CliArgumentParsing.RunWithArgumentGuardAsync(() => _RunCoreAsync(args, io, cancellationToken), io.Error);
    }

    /// <summary>
    /// Reads frames round-robin from <paramref name="sources"/> and hands the accepted ones to
    /// exporters created on demand by <paramref name="createExporter"/>. Returns the number of
    /// frames written and reports how many outputs were finalized in <paramref name="filesWritten"/>.
    /// </summary>
    /// <remarks>
    /// A frame is judged before an output is opened, so a filter that matches nothing leaves no
    /// empty file behind. When <paramref name="filter"/> is <see langword="null"/> the loop stays
    /// frame-level and never parses; <paramref name="stack"/> is then unused and may be
    /// <see langword="null"/>. A filter that cannot produce a verdict aborts the loop rather than
    /// writing an output whose contents silently depend on where filtering stopped. When
    /// <paramref name="cancellationToken"/>
    /// cancels on the first stop signal, input reading stops at the earliest frame boundary and any open output with at
    /// least one
    /// frame is finalized and published; a forced second stop signal (<see cref="CliStop.AbortToken"/>) or runtime
    /// failure discards
    /// the unfinished staging output. Thread safety: single-threaded; the sources, the filter, and the listeners are
    /// driven from
    /// the calling thread only (none of them is thread-safe).
    /// </remarks>
    /// <param name="sources">Active, already-started frame sources; read round-robin, one frame per source per
    /// turn.</param>
    /// <param name="createExporter">Opens the listener for an output path; called for the first output and for every
    /// split.</param>
    /// <param name="splitManager">The split policy and the numbering of output paths.</param>
    /// <param name="stack">The stack for parsing; needed only when <paramref name="filter"/> is set.</param>
    /// <param name="filter">Optional run filter (observer form, or tree form as a fallback); frames of rejected packets
    /// are not written.</param>
    /// <param name="maxFrames">Stop after this many frames were written (0 = unlimited).</param>
    /// <param name="progressInterval">Print a progress line every N written frames (0 = silent).</param>
    /// <param name="tolerant">
    /// When <see langword="true"/>, an exception from reading a frame is reported as a warning and the loop moves on to
    /// the next
    /// source. A source that fails again before it delivered a frame is dropped with a warning that names it, so a
    /// source that
    /// fails on every read cannot keep the loop running forever. It does not cover parse or filter errors, and a
    /// failing writer
    /// always aborts.
    /// </param>
    /// <param name="error">Receives progress lines and warnings.</param>
    /// <param name="planLog">Receives the one <c>parse: …</c> line (<c>--verbose</c>) before the first frame;
    /// <see langword="null"/> prints nothing.</param>
    /// <param name="cancellationToken">Stops input reading cleanly on the first stop signal.</param>
    /// <param name="filesWritten">Number of outputs that were finished (<c>OnFinish</c> called).</param>
    /// <param name="listenerStopped">
    /// <see langword="true"/> when the loop ended early because a listener returned <see langword="false"/> from
    /// <c>OnFrame</c>
    /// (it unsubscribed itself, for example after an error); the unpublished split is discarded when publishing to
    /// disk. The input was not
    /// converted completely. A listener that stops because of a cancellation is not reported here.
    /// </param>
    /// <param name="publication">Publishes completed splits from their staging paths.</param>
    /// <param name="stdoutTarget">Optional standard-output stream target when <c>-o -</c> is active.</param>
    /// <param name="stop">Optional two-stage stop coordinator tracking shutdown steps and forced abort.</param>
    /// <returns>
    /// The number of frames handed to the listener. A <see langword="long"/>: several sources can together deliver more
    /// than
    /// <see cref="int.MaxValue"/> frames when no frame limit is set.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// The filter or a parse failed, size splitting is requested for an exporter without byte progress, or an output
    /// could not be
    /// prepared; the unfinished output was discarded.
    /// </exception>
    /// <exception cref="CliUsageException"><paramref name="createExporter"/> found an invalid option text; the
    /// unfinished output was discarded.</exception>
    /// <exception cref="OperationCanceledException">A forced second stop signal aborted finalization; the unfinished
    /// output was discarded.</exception>
    internal static long RunConvertLoop(
        List<IFrameSource> sources,
        Func<string, IFrameListener> createExporter,
        SplitOutputManager splitManager,
        Stack? stack,
        CliRunFilter? filter,
        int maxFrames,
        int progressInterval,
        bool tolerant,
        TextWriter error,
        TextWriter? planLog,
        CancellationToken cancellationToken,
        out int filesWritten,
        out bool listenerStopped,
        CliOutputPublication? publication = null,
        CliStdoutTarget? stdoutTarget = null,
        CliStop? stop = null)
    {
        // Loop state. exporter and currentPath describe the output that is open right now (and only that one): they are
        // cleared
        // as soon as an output is finished, so the cleanup in the catch block can never delete a finished output.
        // filterPacketId counts every parsed frame, not only the written ones: packet ids must be dense and in order.
        // The frame counters are 64 bits wide: with no frame limit and several sources the total can pass int.MaxValue,
        // and a
        // wrapped 32-bit counter would turn negative, break the progress interval, and compare wrongly against the
        // split count.
        long totalFrames = 0;
        long fileFrames = 0;
        int filterPacketId = 0;
        filesWritten = 0;
        listenerStopped = false;
        IFrameListener? exporter = null;
        string? currentPath = null;
        IExportByteProgress? byteProgress = null;

        // The plan of the run: only the filter has a demand (frame exporters demand frames only). Without a filter the
        // plan needs no
        // parse, so the loop stays at frame level and never parses; with an observer filter the parse is tree-free. The
        // plan is
        // built once, before the first frame, because it does not depend on the output.
        ParsePlan? plan = null;
        Packet? recyclePacket = null;
        if (stack is not null)
        {
            ParseDemand[] demands = filter is null
                ? []
                : [filter.Demand];
            if (!ParsePlan.TryCreate(stack, demands, out plan, out ParsePlanError planError))
            {
                throw new InvalidOperationException(planError.Message);
            }

            planLog?.WriteLine(ExportCommand.DescribePlan(plan, filter));
        }

        RoundRobinSourceIterator iterator = new(sources);
        int idleLivePolls = 0;

        try
        {
            while (iterator.HasActive
                && !cancellationToken.IsCancellationRequested
                && (maxFrames == 0 || totalFrames < maxFrames))
            {
                IFrameSource source = iterator.Current;
                Frame? frame;
                try
                {
                    if (source is CliMultiLiveSourcePump livePump)
                    {
                        if (!livePump.TryDequeue(cancellationToken, out frame, out bool pumpExhausted))
                        {
                            idleLivePolls++;
                            iterator.Advance();
                            if (idleLivePolls >= iterator.ActiveCount)
                            {
                                idleLivePolls = 0;
                                livePump.WaitAnyReady(cancellationToken);
                            }

                            continue;
                        }

                        if (pumpExhausted)
                        {
                            idleLivePolls = 0;
                            iterator.MarkCurrentExhaustedAndAdvance();
                            continue;
                        }
                    }
                    else
                    {
                        frame = source.NextFrame(cancellationToken);
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested
                    && (stop is null || !stop.AbortToken.IsCancellationRequested))
                {
                    break;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    idleLivePolls = 0;
                    if (tolerant)
                    {
                        // A source that fails again before it delivered a frame cannot move past the problem: it is
                        // dropped, so
                        // that a source which throws on every read cannot keep the run alive forever.
                        bool dropped = iterator.RecordReadFailureAndAdvance();
                        error.WriteLine(dropped
                            ? Invariant($"Warning: Giving up on {source.UiName}: it failed again without delivering a frame: {ex.Message}")
                            : Invariant($"Warning: Skipping frame from {source.UiName}: {ex.Message}"));
                        continue;
                    }

                    throw;
                }

                idleLivePolls = 0;

                // A null frame is the end of that source: it leaves the rotation and the others carry on.
                if (frame is null)
                {
                    iterator.MarkCurrentExhaustedAndAdvance();
                    continue;
                }

                iterator.RecordFrameRead();

                // Judged before an output is opened, so a filter that matches nothing leaves no empty file behind. This
                // is the only
                // place where a frame is parsed during a conversion, and only when the plan needs a parse (a filter is
                // set). The
                // packet is parsed with the options of the plan: tree-free for an observer filter, with the shared
                // index and a field
                // tree for the fallback. The capacity check comes first so that a run over too many packets ends with
                // an error that
                // names the packets. One packet is recycled, because only the frame (not the packet) goes to the
                // exporter.
                if (filter is not null && stack is not null && plan is not null && plan.NeedsParse)
                {
                    ArrayIndexIdRange.ThrowIfInvalidNextIndex(filterPacketId, "packet");
                    ParseOptions filterOptions = plan.Options;
                    PacketId pid = filterPacketId++;
                    Packet packet;
                    if (recyclePacket is not null
                        && Packet.TryParse(recyclePacket, pid, stack, frame.Value, in filterOptions, out _))
                    {
                        packet = recyclePacket;
                    }
                    else if (!Packet.TryParse(pid, stack, frame.Value, in filterOptions, out Packet? created,
                        out ParseFailure filterFailure))
                    {
                        throw new InvalidOperationException(filterFailure.ToString());
                    }
                    else
                    {
                        packet = created!; // Invariant: TryParse succeeded with non-null created packet.
                    }

                    recyclePacket = packet;
                    if (!filter.TryMatch(packet, error, out bool matched))
                    {
                        throw new InvalidOperationException(
                            "Filter evaluation failed; the conversion was aborted to avoid writing a partially filtered output.");
                    }

                    // A rejected frame still consumes the source's turn, so a selective filter does not let one source
                    // starve the
                    // others.
                    if (!matched)
                    {
                        iterator.Advance();
                        continue;
                    }
                }

                // Open the first output, or rotate to the next one when the split policy asks for it. The size comes
                // from an
                // in-memory counter of the exporter (no file-system probe), which is cheap enough to read for every
                // frame.
                long estimatedBytes = byteProgress?.EstimatedOutputBytes ?? 0;
                if (exporter is null
                    || (splitManager.IsSplitting
                        && splitManager.NeedsSplit(estimatedBytes, fileFrames)))
                {
                    // Finish the previous output first: OnFinish completes it, Dispose releases the file handle.
                    if (exporter is not null)
                    {
                        stop?.SetStep("finalizing output");
                        stop?.AbortToken.ThrowIfCancellationRequested();
                        exporter.OnFinish();
                        (exporter as IDisposable)?.Dispose();
                        stdoutTarget?.ThrowIfFaulted();
                        stop?.AbortToken.ThrowIfCancellationRequested();
                        publication?.Publish();
                        filesWritten++;

                        // Finished: from here on nothing of it is cleaned up, even when the next output cannot be
                        // opened.
                        exporter = null;
                        currentPath = null;
                        stop?.SetStep("reading frames");
                    }

                    // Begin owns the staging folder even if the factory throws before returning a listener.
                    string nextPath = stdoutTarget is not null
                        ? "-"
                        : splitManager.NextPath();
                    if (publication is not null)
                    {
                        nextPath = publication.Begin(nextPath);
                    }

                    exporter = createExporter(nextPath);
                    currentPath = stdoutTarget is not null
                        ? null
                        : nextPath;

                    // Size splitting reads the exporter's live byte counter; an exporter without one cannot be split by
                    // size, which
                    // is refused here instead of silently never splitting.
                    byteProgress = exporter as IExportByteProgress;
                    if (splitManager.IsSizeSplitting && byteProgress is null)
                    {
                        throw new InvalidOperationException(
                            "Size-based splitting (--split-size) requires an exporter that reports " +
                            "IExportByteProgress.EstimatedOutputBytes.");
                    }

                    fileFrames = 0;
                }

                // Write the frame, then count it. Counters change only after the write, so a failing write is not
                // counted. false
                // means the listener unsubscribed itself (for example an exporter in strict mode after its first
                // recoverable
                // error): reading on would hand frames to a listener that no longer takes them and drop them silently.
                stdoutTarget?.Activate();
                bool continueConvert = exporter.OnFrame(frame.Value);
                stdoutTarget?.AfterRecord();

                totalFrames++;
                fileFrames++;

                if (progressInterval > 0 && totalFrames % progressInterval == 0)
                {
                    error.WriteLine(Invariant($"Progress: {totalFrames} frames written"));
                }

                if (!continueConvert)
                {
                    listenerStopped = !cancellationToken.IsCancellationRequested;
                    break;
                }

                if (maxFrames > 0 && totalFrames >= maxFrames)
                {
                    break;
                }

                iterator.Advance();
            }

            stop?.AbortToken.ThrowIfCancellationRequested();
            if (listenerStopped && publication is not null)
            {
                CliCommandSupport.DiscardUnfinished(ref exporter, ref currentPath, splitManager.IsDirectoryOutput,
                    error);
                return totalFrames;
            }

            // Finalize the open output whenever at least one frame was written (including after the first stop signal);
            // discard
            // when zero frames were written so empty runs create no file and emit zero bytes on standard output.
            if (exporter is not null)
            {
                if (fileFrames == 0)
                {
                    stdoutTarget?.Discard();
                    CliCommandSupport.DiscardUnfinished(ref exporter, ref currentPath, splitManager.IsDirectoryOutput,
                        error);
                }
                else
                {
                    stop?.SetStep("finalizing output");
                    stop?.AbortToken.ThrowIfCancellationRequested();
                    exporter.OnFinish();
                    (exporter as IDisposable)?.Dispose();
                    stdoutTarget?.ThrowIfFaulted();
                    stop?.AbortToken.ThrowIfCancellationRequested();
                    publication?.Publish();
                    filesWritten++;
                    exporter = null;
                    currentPath = null;
                }
            }
            else
            {
                stdoutTarget?.Discard();
            }

            return totalFrames;
        }
        catch
        {
            // Runtime failure or forced 2nd-signal abort: dispose the listener and delete any unfinished staging file.
            stdoutTarget?.Discard();
            CliCommandSupport.DiscardUnfinished(ref exporter, ref currentPath, splitManager.IsDirectoryOutput, error);
            throw;
        }
    }

    /// <summary>
    /// The loop for callers that hold a compiled tree filter and want no plan line: the filter is wrapped in its tree
    /// form.
    /// </summary>
    /// <param name="sources">Active, already-started frame sources; read round-robin.</param>
    /// <param name="createExporter">Opens the listener for an output path.</param>
    /// <param name="splitManager">The split policy and the numbering of output paths.</param>
    /// <param name="stack">The stack for parsing; needed only when <paramref name="filter"/> is set.</param>
    /// <param name="filter">Optional compiled tree filter.</param>
    /// <param name="maxFrames">Stop after this many frames were written (0 = unlimited).</param>
    /// <param name="progressInterval">Print a progress line every N written frames (0 = silent).</param>
    /// <param name="tolerant">Whether a failed frame read is skipped with a warning.</param>
    /// <param name="error">Receives progress lines and warnings.</param>
    /// <param name="cancellationToken">Passed to the sources.</param>
    /// <param name="filesWritten">Number of output files that were finished.</param>
    /// <param name="listenerStopped">Whether the loop ended early because a listener stopped.</param>
    /// <returns>The number of frames handed to the listener.</returns>
    internal static long RunConvertLoop(
        List<IFrameSource> sources,
        Func<string, IFrameListener> createExporter,
        SplitOutputManager splitManager,
        Stack? stack,
        IFilter? filter,
        int maxFrames,
        int progressInterval,
        bool tolerant,
        TextWriter error,
        CancellationToken cancellationToken,
        out int filesWritten,
        out bool listenerStopped)
    {
        CliRunFilter? runFilter = null;
        if (filter is not null && stack is not null)
        {
            runFilter = CliRunFilter.FromTree(filter, stack);
        }

        return RunConvertLoop(
            sources, createExporter, splitManager, stack, runFilter, maxFrames, progressInterval, tolerant, error,
                planLog: null,
            cancellationToken, out filesWritten, out listenerStopped);
    }

    #endregion

    #region Private Helpers

    /// <summary>
    /// Parses arguments and executes conversion; throws <see cref="ArgumentException"/> on bad args (the caller maps it
    /// to exit
    /// code 1).
    /// </summary>
    /// <param name="args">The arguments after the command name.</param>
    /// <param name="io">Output and error writers.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>The exit code.</returns>
    private static async Task<int> _RunCoreAsync(string[] args, CliIo io, CancellationToken cancellationToken)
    {
        // Help is only recognized as the first argument; no arguments at all is an error with the same usage text.
        if (args.Length == 0 || CliArgumentParsing.IsHelpFlag(args[0]))
        {
            _PrintUsage(io.Error);
            if (args.Length > 0 && CliArgumentParsing.IsHelpFlag(args[0]))
            {
                return (int)ExitCode.Success;
            }

            return (int)ExitCode.ArgumentError;
        }

        List<string> sourceSpecs = [];
        string? outputPath = null;
        string? outputFormatSpec = null;
        string? filterExpression = null;
        CliSettingsOptionsBuilder settings = new();
        int maxFrames = 0;
        long splitSize = 0;          // MiB; converted to bytes before use
        int splitCount = 0;          // frames
        int progressInterval = 0;
        long blfCacheSize = 0;        // MiB; for BLF sources
        bool tolerant = false;
        bool overwrite = false;
        bool verbose = false;

        // One pass over the arguments. Settings options are offered first so that they behave the same in every
        // command; a
        // value-taking option consumes the next argument (GetNextArg advances i). Everything that is not an option is a
        // source
        // spec, including a mistyped option such as "--outptu": it is then rejected by the source parsing with its own
        // message.
        for (int i = 0; i < args.Length; i++)
        {
            if (CliArgumentParsing.ParseSettingsOption(args, ref i, settings))
            {
                continue;
            }

            switch (args[i].ToUpperInvariant())
            {
                case "-O" or "--OUTPUT":
                    outputPath = CliArgumentParsing.GetNextArg(args, ref i, "--output");
                    break;
                case "--OUTPUT-FORMAT" or "--FORMAT" or "-F":
                    outputFormatSpec = CliArgumentParsing.GetNextArg(args, ref i, "--output-format");
                    break;
                case "--FILTER":
                    filterExpression = CliArgumentParsing.GetNextArg(args, ref i, "--filter");
                    break;
                case "-N" or "--MAX-FRAMES":
                    maxFrames = CliArgumentParsing.ParseNonNegativeInt(
                        CliArgumentParsing.GetNextArg(args, ref i, "--max-frames"),
                        "--max-frames");
                    break;
                case "--SPLIT-SIZE":
                    splitSize = CliArgumentParsing.ParseNonNegativeLong(
                        CliArgumentParsing.GetNextArg(args, ref i, "--split-size"));
                    break;
                case "--SPLIT-COUNT":
                    splitCount = CliArgumentParsing.ParseNonNegativeInt(
                        CliArgumentParsing.GetNextArg(args, ref i, "--split-count"),
                        "--split-count");
                    break;
                case "--PROGRESS":
                    progressInterval = CliArgumentParsing.ParseNonNegativeInt(
                        CliArgumentParsing.GetNextArg(args, ref i, "--progress"),
                        "--progress");
                    break;
                case "--TOLERANT":
                    tolerant = true;
                    break;
                case "--VERBOSE":
                    verbose = true;
                    break;
                case "--OVERWRITE":
                    overwrite = true;
                    break;
                case "--BLF-CACHE-SIZE":
                    blfCacheSize = CliArgumentParsing.ParseNonNegativeLong(
                        CliArgumentParsing.GetNextArg(args, ref i, "--blf-cache-size"));
                    break;
                default:
                    sourceSpecs.Add(args[i]);
                    break;
            }
        }

        // Required parts, checked before anything is opened. Omitting -o is refused so binary frames never flood an
        // interactive
        // terminal by mistake; "-o -" streams frames to standard output when file-only options are absent.
        if (sourceSpecs.Count == 0)
        {
            io.Error.WriteLine("Error: No source files specified.");
            return (int)ExitCode.ArgumentError;
        }

        if (string.IsNullOrEmpty(outputPath))
        {
            io.Error.WriteLine("Error: Output file path required (-o <path>, or -o - for standard output).");
            return (int)ExitCode.ArgumentError;
        }

        if (outputPath == "-" && CliCommandSupport.CheckStdoutFlags(splitSize, splitCount, overwrite) is { } flagProblem)
        {
            io.Error.WriteLine("Error: " + flagProblem);
            return (int)ExitCode.ArgumentError;
        }

        // MiB to bytes with overflow checks, so a typo such as 99999999999 is a usage error here and not a wrapped
        // negative size.
        int blfCacheBudgetBytes = 0;
        if (blfCacheSize > 0)
        {
            blfCacheBudgetBytes = CliArgumentParsing.MiBToCacheBudgetBytes(
                blfCacheSize, "--blf-cache-size");
        }

        long splitSizeBytes = CliArgumentParsing.MiBToSplitSizeBytes(splitSize, "--split-size");

        return await _ExecuteAsync(
            new ConvertArguments(sourceSpecs, outputPath, outputFormatSpec, filterExpression, settings.Build(),
                maxFrames,
                splitSizeBytes, splitCount, progressInterval, blfCacheBudgetBytes, tolerant, overwrite, verbose),
            io,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Executes the conversion pipeline inside a plugin session under two-stage stop-signal handling
    /// (<see cref="CliStop"/>).
    /// </summary>
    /// <param name="arguments">The parsed arguments.</param>
    /// <param name="io">Output and error writers.</param>
    /// <param name="cancellationToken">Outer cancellation token.</param>
    /// <returns>The exit code.</returns>
    private static Task<int> _ExecuteAsync(ConvertArguments arguments, CliIo io, CancellationToken cancellationToken) =>
        CliCommandSupport.RunWithStopAsync(io, async stop =>
        {
            stop.SetStep("starting plugins");
            (CliPluginSession? opened, int openExit) = await CliPluginSession.OpenAsync(
                    arguments.Settings,
                    io,
                    stop.InputStopToken)
                .ConfigureAwait(false);
            if (opened is null)
            {
                return openExit;
            }

            await using (opened.ConfigureAwait(false))
            {
                try
                {
                    return _Run(opened, arguments, io, stop);
                }
                finally
                {
                    stop.SetStep("stopping plugins");
                }
            }
        }, cancellationToken);

    /// <summary>
    /// Resolves the specs, builds the stack, opens the sources, and runs the loop. The steps are ordered from cheap to
    /// expensive so that a mistake of the user is reported before any source is opened or any file is touched.
    /// </summary>
    /// <param name="session">The open plugin session.</param>
    /// <param name="arguments">The parsed arguments.</param>
    /// <param name="io">Output and error writers.</param>
    /// <param name="stop">Two-stage stop coordinator.</param>
    /// <returns>The exit code.</returns>
    private static int _Run(CliPluginSession session, ConvertArguments arguments, CliIo io, CliStop stop)
    {
        FrameFormatConfig format;
        List<SourceConfig> configs;
        try
        {
            format = arguments.OutputFormatSpec is { Length: > 0 } formatSpec
                ? FrameFormatConfig.Parse(formatSpec, session.Registry)
                : arguments.IsStdout
                    ? FrameFormatConfig.Parse("pcapng", session.Registry)
                    : FrameFormatConfig.FromExtension(Path.GetExtension(arguments.OutputPath), session.Registry);
            configs = arguments.SourceSpecs.ConvertAll(spec => CliCommandSupport.WithBlfCache(
                SourceConfig.Parse(spec, session.Registry),
                arguments.BlfCacheBudgetBytes));
        }
        catch (ArgumentException ex)
        {
            io.Error.WriteLine("Error: " + ex.Message);
            return (int)ExitCode.ArgumentError;
        }

        // Unknown or mistyped option texts are refused before any work; the registration judges the rest when it opens.
        using (SettingsManager options = RegistrationOptions.CreateDefaults(format.Registration.RegisterOptions))
        {
            if (!RegistrationOptions.TryApplyTexts(options, format.OptionTexts, out PluginError? optionError))
            {
                io.Error.WriteLine("Error: " + optionError.Value.Message);
                return (int)ExitCode.ArgumentError;
            }
        }

        if (arguments.IsStdout)
        {
            if (format.IsDirectoryOutput || !format.Registration.Creation.TryGetForStreams(out _))
            {
                io.Error.WriteLine(Invariant(
                    $"Error: Format '{format.Registration.Format}' requires a file or directory output path and cannot write to standard output."));
                return (int)ExitCode.ArgumentError;
            }
        }
        else
        {
            SplitOutputManager firstPathManager = new(
                arguments.OutputPath,
                arguments.SplitSizeBytes,
                arguments.SplitCount,
                format.IsDirectoryOutput);
            string firstPath = firstPathManager.NextPath();
            if (!ExportTargets.TryCheck(firstPath, format.IsDirectoryOutput, arguments.Overwrite, out _,
                out PluginError? targetError))
            {
                io.Error.WriteLine("Error: " + CliCommandSupport.TargetText(targetError, firstPath));
                return (int)ExitCode.ArgumentError;
            }
        }

        FrameInterfaceRegistry frames = new();
        if (!session.TryBuildStack(frames, out Stack? stack, out int stackExit))
        {
            return stackExit;
        }

        List<IFrameSource> sources = [];
        using (stack)
        {
            try
            {
                if (!CliRunFilter.TryCompile(arguments.FilterExpression, stack, io.Error, out CliRunFilter? filter))
                {
                    return (int)ExitCode.ArgumentError;
                }

                if (stop.InputStopToken.IsCancellationRequested && !stop.AbortToken.IsCancellationRequested)
                {
                    _WriteSummary(io.Error, totalFrames: 0, filesWritten: 0, arguments.IsStdout, stopped: true);
                    return (int)ExitCode.Success;
                }

                stop.SetStep("opening sources");
                int sourceExit = CliCommandSupport.OpenSources(configs, stack, session.StoredLimit, frames, sources,
                    io);
                if (sourceExit != (int)ExitCode.Success)
                {
                    return sourceExit;
                }

                return _RunLoop(arguments, format, sources, stack, session.StoredLimit, filter, io, stop);
            }
            finally
            {
                stop.SetStep("closing sources");
                CliSourceLifetime.DisposeSources(sources, io.Error);
            }
        }
    }

    /// <summary>
    /// Runs the convert loop and prints the summary on the error writer.
    /// </summary>
    private static int _RunLoop(ConvertArguments arguments, FrameFormatConfig format, List<IFrameSource> sources,
        Stack stack,
        Func<string, LimitValue?> storedLimit, CliRunFilter? filter, CliIo io, CliStop stop)
    {
        using CliOutputPublication? publication = arguments.IsStdout
            ? null
            : new CliOutputPublication(format.IsDirectoryOutput, arguments.Overwrite, io.Error);
        using CliStdoutTarget? stdoutTarget = arguments.IsStdout
            ? new CliStdoutTarget(io)
            : null;
        try
        {
            stop.SetStep("reading frames");
            SplitOutputManager splitManager = new(
                arguments.OutputPath,
                arguments.SplitSizeBytes,
                arguments.SplitCount,
                format.IsDirectoryOutput);
            long totalFrames = RunConvertLoop(
                sources,
                path => stdoutTarget is not null
                    ? _CreateStdoutListener(format, stdoutTarget, stack, storedLimit, io, stop.AbortToken)
                    : _CreateListener(format, path, stack, storedLimit, io, stop.AbortToken),
                splitManager,
                stack,
                filter,
                arguments.MaxFrames,
                arguments.ProgressInterval,
                arguments.Tolerant,
                io.Error,
                arguments.Verbose
                    ? io.Error
                    : null,
                stop.InputStopToken,
                out int filesWritten,
                out bool listenerStopped,
                publication,
                stdoutTarget,
                stop);

            if (listenerStopped)
            {
                io.Error.WriteLine(Invariant(
                    $"Error during conversion: the output format stopped after {totalFrames} frames, before the input was converted completely."));
                return (int)ExitCode.RuntimeError;
            }

            _WriteSummary(io.Error, totalFrames, filesWritten, arguments.IsStdout, stop.IsStopSignaled);
            CliCommandSupport.WriteLiveLosses(io.Error, sources);
            return (int)ExitCode.Success;
        }
        catch (OperationCanceledException) when (!stop.AbortToken.IsCancellationRequested)
        {
            _WriteSummary(io.Error, totalFrames: 0, filesWritten: 0, arguments.IsStdout, stopped: true);
            CliCommandSupport.WriteLiveLosses(io.Error, sources);
            return (int)ExitCode.Success;
        }
        catch (CliUsageException ex)
        {
            io.Error.WriteLine("Error: " + ex.Message);
            return (int)ExitCode.ArgumentError;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            io.Error.WriteLine(Invariant($"Error during conversion: {ex.Message}"));
            return (int)ExitCode.RuntimeError;
        }
    }

    /// <summary>Writes the completion or orderly-stop summary line to standard error.</summary>
    private static void _WriteSummary(TextWriter error, long totalFrames, int filesWritten, bool isStdout, bool stopped)
    {
        string verb = stopped
            ? "stopped"
            : "complete";
        error.WriteLine(isStdout
            ? Invariant($"Conversion {verb}: {totalFrames} frames written to stdout.")
            : Invariant($"Conversion {verb}: {totalFrames} frames written to {filesWritten} file(s)."));
    }

    /// <summary>Creates the listener at the private staging path of this split.</summary>
    private static IFrameListener _CreateListener(FrameFormatConfig format, string path, Stack stack,
        Func<string, LimitValue?> storedLimit, CliIo io, CancellationToken token)
    {
        string fullPath = path;
        if (!format.TryCreate(fullPath, stack, storedLimit, ignored => io.Error.WriteLine("Warning: " + ignored.Message),
            out IFrameListener? listener, out PluginError? error, token))
        {
            string message = CliCommandSupport.AbandonTarget(fullPath, format.IsDirectoryOutput, error.Value.Message);
            throw error.Value.Code == PluginErrorCode.InvalidOption
                ? new CliUsageException(message)
                : new InvalidOperationException(message);
        }

        if (format.IsDirectoryOutput && ExportTargets.MarkDataset(fullPath) is { } problem)
        {
            (listener as IDisposable)?.Dispose();
            throw new InvalidOperationException(problem);
        }

        return listener;
    }

    /// <summary>Creates a stream frame listener writing to <paramref name="stdoutTarget"/>.</summary>
    private static IFrameListener _CreateStdoutListener(FrameFormatConfig format, CliStdoutTarget stdoutTarget,
        Stack stack,
        Func<string, LimitValue?> storedLimit, CliIo io, CancellationToken token)
    {
        if (!format.TryCreateToStdout(
                stdoutTarget,
                stack,
                storedLimit,
                ignored => io.Error.WriteLine("Warning: " + ignored.Message),
                out IFrameListener? listener,
                out PluginError? error,
                token))
        {
            throw error.Value.Code == PluginErrorCode.InvalidOption
                ? new CliUsageException(error.Value.Message)
                : new InvalidOperationException(error.Value.Message);
        }

        return listener;
    }

    /// <summary>Prints usage information for the convert command.</summary>
    private static void _PrintUsage(TextWriter error)
    {
        error.WriteLine("Usage: ni convert <sources...> -o <output | -> [options]");
        error.WriteLine();
        error.WriteLine("Convert capture files or live traffic between formats (frame-level, no protocol parsing).");
        error.WriteLine();
        error.WriteLine("Arguments:");
        error.WriteLine("  <sources...>          One or more source files or specs");
        error.WriteLine();
        error.WriteLine("Options:");
        error.WriteLine("  -o, --output          Output file path, or -o - to stream frames to standard output (required)");
        error.WriteLine("  --output-format, -f   Output format spec (see below; overrides extension)");
        error.WriteLine("  --overwrite           Replace an existing output (otherwise an existing output is an error)");
        error.WriteLine("  -n, --max-frames      Maximum number of frames to convert");
        error.WriteLine("  --split-size <MB>     Split when exporter EstimatedOutputBytes reaches this size (MiB; live, no FS probe)");
        error.WriteLine("  --split-count <N>     Split output every N frames");
        CliFilter.PrintUsageLines(error);
        error.WriteLine("                        (frames are parsed only when a filter is set)");
        error.WriteLine("  --profile <name>      Settings profile (must exist; 'default' is created on first use)");
        error.WriteLine("  --settings-path <dir> Base directory for settings storage");
        error.WriteLine("  --set <key>=<value>   Override one setting for this run only, e.g. --set settings.maxFileSize=1GiB (repeatable;");
        error.WriteLine("                        a limit takes a number with a unit, or off; see ni settings describe --limits)");
        error.WriteLine("  --blf-cache-size <MB> Container cache budget for BLF sources (MiB)");
        error.WriteLine("  --progress <N>        Report progress every N frames");
        error.WriteLine("  --tolerant            Skip malformed frames instead of aborting");
        error.WriteLine("  --verbose             Print the parse work chosen for the run (parse: none | fields only, no tree (…) | field tree (…))");
        error.WriteLine("  -h, --help            Show this help message");
        error.WriteLine();
        error.WriteLine("Output format is auto-detected from the output extension (plugins add more; see 'ni plugins list'):");
        error.WriteLine("  .pcapng / other       PCAPNG (default)");
        error.WriteLine("  .blf                  BLF with default compression");
        error.WriteLine("  .asc                  CANalyzer ASCII log (CAN, CAN FD, CAN XL, LIN, FlexRay, Ethernet)");
        error.WriteLine("                        AFDX data frames are read. AFDX status, AFDX bus statistics, ETH STAT, and ETH RxEr are not read.");
        error.WriteLine();
        error.WriteLine("Output format specifications (--output-format):");
        error.WriteLine("  pcapng                PCAPNG format");
        error.WriteLine("  blf                   BLF, default compression");
        error.WriteLine("  blf:compression=off   BLF, no compression");
        error.WriteLine("  blf:compression=fast  BLF, fast compression");
        error.WriteLine("  blf:compression=best  BLF, best compression ratio");
        error.WriteLine("  asc                   CANalyzer ASCII log (CAN, CAN FD, CAN XL, LIN, FlexRay, Ethernet)");
        error.WriteLine("                        AFDX data frames are read. AFDX status, AFDX bus statistics, ETH STAT, and ETH RxEr are not read.");
        error.WriteLine();
        error.WriteLine("Source specifications (plugins add more kinds; see 'ni plugins list'):");
        error.WriteLine("  capture.pcap[ng]      Auto-detected PCAP/PCAPNG");
        error.WriteLine("  data.blf              Auto-detected BLF");
        error.WriteLine("  log.asc               Auto-detected CANalyzer ASC");
        error.WriteLine("  pcap:path=<file>      Explicit PCAP spec; pcapng:path=<file>, blf:path=<file>, asc:path=<file>");
        error.WriteLine("  live:interface=any|<selector>[,filter=...,count=N,duration=T]");
        error.WriteLine("                        Capture live traffic from all local interfaces or one adapter");
        error.WriteLine("  random:count=N,seed=S,mode=udp4|udp6|random  Synthetic frames");
        error.WriteLine();
        error.WriteLine("Examples:");
        error.WriteLine("  ni convert capture.pcap -o output.pcapng");
        error.WriteLine("  ni convert live:interface=any,count=100 -o - > capture.pcapng");
        error.WriteLine("  ni convert input.blf -o output.pcapng --progress 1000");
        error.WriteLine("  ni convert input.pcap -o output.blf --output-format blf:compression=best");
        error.WriteLine("  ni convert big.pcapng -o split.pcapng --split-count 10000");
        error.WriteLine("  ni convert big.blf -o out.pcapng --blf-cache-size 256 --split-size 512");
        error.WriteLine("  ni convert input.pcap -o filtered.pcapng --filter \"udp.dstport == 53\"");
        error.WriteLine("  ni convert input.pcap -o output.pcapng --overwrite");
    }

    #endregion
}
