// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.CLI.Commands;

/// <summary>
/// Parse and export command.
/// Reads frames from sources, parses them into packets with the full protocol stack, and exports to an analysis format
/// (CSV, JSON, PBF, text, Parquet, DuckDB, or a plugin's format). Sources and formats come from the plugin registry.
/// Unlike <see cref="ConvertCommand"/> every frame is parsed, because the exporters write packets. Stateless; each run
/// owns its
/// sources, listener, and plugin session, and its packet loop is single-threaded.
/// </summary>
internal static class ExportCommand
{
    #region Types

    /// <summary>
    /// The parsed arguments of one run. Units: <c>MaxPackets</c> and <c>SplitCount</c> count packets and
    /// <c>ProgressInterval</c>
    /// is a packet interval (zero disables each); <c>SplitSizeBytes</c> and <c>BlfCacheBudgetBytes</c> are bytes,
    /// already
    /// converted from the MiB the user typed (zero disables the split / leaves the BLF default).
    /// </summary>
    private sealed record ExportArguments(
        List<string> SourceSpecs,
        string OutputPath,
        string? FormatSpec,
        string? FilterExpression,
        CliSettingsOptions Settings,
        int MaxPackets,
        long SplitSizeBytes,
        int SplitCount,
        int ProgressInterval,
        int BlfCacheBudgetBytes,
        bool Tolerant,
        bool Overwrite,
        bool Verbose = false)
    {
        /// <summary>Whether parsed packets are streamed to standard output (<c>-o -</c> or omitted
        /// <c>-o</c>).</summary>
        internal bool IsStdout => OutputPath == "-";
    }

    #endregion

    #region Public API

    /// <summary>Runs the export command on the console.</summary>
    /// <param name="args">The arguments after the command name.</param>
    /// <returns>The exit code.</returns>
    internal static Task<int> RunAsync(string[] args) => RunAsync(args, CliIo.FromConsole(), CancellationToken.None);

    /// <summary>Runs the export command with injected writers.</summary>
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
    /// Drives the frame-read → parse → export loop across all active sources,
    /// rotating outputs when <paramref name="splitManager"/> requests a split.
    /// </summary>
    /// <remarks>
    /// Performance: the loop parses every frame into one reused <see cref="Packet"/> (a recycle), which keeps the field
    /// storage
    /// and the packet object out of the allocator for the whole run; a new packet is created only when a recycle is
    /// refused.
    /// The assumption is that a listener is finished with the packet when <c>OnPacket</c> returns (it must copy what it
    /// keeps),
    /// because the next iteration overwrites it in place. The parse follows a <see cref="ParsePlan"/> built from the
    /// demands of the
    /// filter and the exporter, so a tree-free exporter and a tree-free filter share one parse without a field tree.
    /// The exporter
    /// is created before the parse of the first frame (its observer is part of the plan), and an output that received
    /// no packet
    /// is discarded when it ends, so a filter that matches nothing still leaves no file behind. Thread safety:
    /// single-threaded;
    /// the sources, the filter, the recycled packet, and the listeners are driven from the calling thread only.
    /// </remarks>
    /// <param name="sources">Active, already-started frame sources in round-robin order.</param>
    /// <param name="createExporter">Factory that opens a new file/directory exporter for a path.</param>
    /// <param name="splitManager">Split policy (size and/or packet count); may disable splitting.</param>
    /// <param name="stack">Protocol stack that owns parsed packets.</param>
    /// <param name="filter">
    /// Optional run filter (an observer form that judges during a tree-free parse, or the tree form as a fallback).
    /// When set,
    /// packets it rejects consume a packet id (every parsed frame does) but are never handed to the exporter and do not
    /// count towards
    /// <paramref name="maxPackets"/>;
    /// an evaluation failure aborts the loop with an
    /// <see cref="InvalidOperationException"/> because a filter that cannot decide must not
    /// silently keep or drop data.
    /// </param>
    /// <param name="maxPackets">Stop after this many packets were handed to the exporter (0 = unlimited).</param>
    /// <param name="progressInterval">Print progress every N exported packets to the error writer (0 = silent).</param>
    /// <param name="tolerant">
    /// When <see langword="true"/>, an exception from reading a frame is reported as a warning and the loop moves on to
    /// the next
    /// source. A source that fails again before it delivered a frame is dropped with a warning that names it, so a
    /// source that
    /// fails on every read cannot keep the loop running forever. It does not cover parse or filter errors, and a
    /// failing exporter
    /// always aborts.
    /// </param>
    /// <param name="error">Receives progress lines and warnings (the error writer of the command).</param>
    /// <param name="planLog">
    /// Receives the one <c>parse: …</c> line (<c>--verbose</c>) before the first frame is parsed;
    /// <see langword="null"/> prints
    /// nothing.
    /// </param>
    /// <param name="packetIdCounter">
    /// Monotonic packet-id allocator. Pass 0 for a fresh loop; each frame consumes the current
    /// value and then increments, so first-parse ids are dense <c>0, 1, 2, …</c>. Ids must be dense and in order
    /// because the
    /// stack accepts a first parse of an id only when it does not jump past the next expected one.
    /// </param>
    /// <param name="cancellationToken">
    /// Cooperative input-stop token: stops reading frames at the earliest boundary while keeping exporter finalization
    /// uncancelled
    /// so any open output with at least one packet is finalized and published.
    /// </param>
    /// <param name="outputsWritten">Number of output files, dataset directories, or standard-output streams
    /// finalized.</param>
    /// <param name="listenerStopped">
    /// <see langword="true"/> when the loop ended early because a listener returned <see langword="false"/> from
    /// <c>OnPacket</c>
    /// (it unsubscribed itself, for example after an error); the unpublished split is discarded when publishing to
    /// disk. The input was not
    /// exported completely. A listener that stops because of a cancellation is not reported here.
    /// </param>
    /// <param name="publication">Publishes completed splits from their staging paths.</param>
    /// <param name="stdoutTarget">Optional standard-output stream target when <c>-o -</c> or omitted <c>-o</c> is
    /// active.</param>
    /// <param name="stop">Optional two-stage stop coordinator tracking shutdown steps and forced abort.</param>
    /// <returns>
    /// Number of packets handed to the exporter. The loop also ends early, without an exception, when a listener
    /// returns
    /// <see langword="false"/> from <c>OnPacket</c> (it unsubscribed itself); <paramref name="listenerStopped"/> tells
    /// the caller,
    /// which reports it as a failure.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// A parse or the filter failed, size splitting is requested for an exporter without byte progress, or an output
    /// could not be
    /// prepared; the unfinished output was discarded.
    /// </exception>
    /// <exception cref="CliUsageException"><paramref name="createExporter"/> found an invalid option text; the
    /// unfinished output was discarded.</exception>
    /// <exception cref="OperationCanceledException">A forced second stop signal aborted finalization; the unfinished
    /// output was discarded.</exception>
    internal static int RunExportLoop(
        List<IFrameSource> sources,
        Func<string, IPacketListener> createExporter,
        SplitOutputManager splitManager,
        Stack stack,
        CliRunFilter? filter,
        int maxPackets,
        int progressInterval,
        bool tolerant,
        TextWriter error,
        TextWriter? planLog,
        ref int packetIdCounter,
        CancellationToken cancellationToken,
        out int outputsWritten,
        out bool listenerStopped,
        CliOutputPublication? publication = null,
        CliStdoutTarget? stdoutTarget = null,
        CliStop? stop = null)
    {
        // Loop state. exporter and currentPath describe the output that is open right now (and only that one): they are
        // cleared
        // as soon as an output is finished, so the cleanup in the catch block can never delete a finished output.
        // recyclePacket is the one packet object that every frame is parsed into (see the remarks).
        int packetCount = 0;
        int filePackets = 0;
        outputsWritten = 0;
        listenerStopped = false;
        Packet? recyclePacket = null;
        IPacketListener? exporter = null;
        string? currentPath = null;
        IExportByteProgress? byteProgress = null;

        // The plan of the open output: the filter's demand, the exporter's demand, and a packet-depth demand. It is
        // rebuilt for
        // every output because each exporter instance brings its own observer.
        ParsePlan? plan = null;
        bool planLogged = false;

        // A rotation is decided after the packet that reached the split threshold (the counters after packet k are the
        // counters
        // that were checked before packet k + 1) and carried out right before the next frame is parsed, because the
        // next output's
        // observer must be in the plan of that parse. Nothing is opened when no further frame follows.
        bool rotatePending = false;

        RoundRobinSourceIterator iterator = new(sources);
        int idleLivePolls = 0;

        try
        {
            // The cancellation token is checked here and not only inside the sources: a source that ignores the token
            // must not
            // be able to keep the loop running after Ctrl+C.
            while (iterator.HasActive
                && !cancellationToken.IsCancellationRequested
                && (maxPackets == 0 || packetCount < maxPackets))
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

                // The exporter must exist before the parse, because its observer is part of the plan. It is created
                // only when a
                // frame is there to parse, so an empty input still creates nothing. A rotation decided after the
                // previous packet
                // happens here, so this frame's fields are staged by the new output's observer and never land in the
                // old output.
                if (exporter is null || rotatePending)
                {
                    // Finish the previous output first (an output without a packet is discarded instead, see
                    // _FinishOutput).
                    if (exporter is not null)
                    {
                        _FinishOutput(
                            ref exporter,
                            ref currentPath,
                            ref outputsWritten,
                            filePackets,
                            splitManager,
                            error,
                            publication,
                            stdoutTarget,
                            stop);
                    }

                    // currentPath is set only after the factory returned, so a factory that fails leaves nothing to
                    // discard here
                    // (the factory used by the command removes what its own attempt left behind).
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

                    plan = _CreatePlan(stack, filter, exporter);
                    if (!planLogged && planLog is not null)
                    {
                        planLog.WriteLine(_DescribePlan(plan, filter));
                        planLogged = true;
                    }

                    filePackets = 0;
                    rotatePending = false;
                }

                // Parse the frame with the plan: one parse for the filter and the exporter, with exactly the depth
                // their demands
                // need.
                int idValue = packetIdCounter++;
                ArrayIndexIdRange.ThrowIfInvalidNextIndex(idValue, "packet");

                PacketId pid = idValue;
                ParseOptions exportOptions = plan!
                    .Options; // Invariant: the plan is built together with the first exporter.
                Packet packet;
                if (recyclePacket is not null
                    && Packet.TryParse(recyclePacket, pid, stack, frame.Value, in exportOptions, out _))
                {
                    packet = recyclePacket;
                }
                else if (!Packet.TryParse(pid, stack, frame.Value, in exportOptions, out Packet? created,
                    out ParseFailure exportFailure))
                {
                    throw new InvalidOperationException(exportFailure.ToString());
                }
                else
                {
                    packet = created!; // Invariant: TryParse succeeded with non-null created packet.
                }

                recyclePacket = packet;

                // A rejected packet consumes the source's turn, so a selective filter does not let one source starve
                // the others.
                // Its staged fields (a tree-free exporter stages while the packet is parsed) are dropped by the next
                // BeginPacket,
                // so a rejected packet never reaches an output.
                if (filter is not null)
                {
                    if (!filter.TryMatch(packet, error, out bool matched))
                    {
                        throw new InvalidOperationException(
                            "Filter evaluation failed; the export was aborted to avoid writing a partially filtered output.");
                    }

                    if (!matched)
                    {
                        iterator.Advance();
                        continue;
                    }
                }

                // Hand the packet over. false means the listener unsubscribed itself (for example an exporter in strict
                // mode after
                // its first recoverable error): the loop ends after this packet and the output is finished normally
                // below.
                stdoutTarget?.Activate();
                bool continueExport = exporter.OnPacket(packet);
                stdoutTarget?.AfterRecord();
                packetCount++;
                filePackets++;

                if (progressInterval > 0 && packetCount % progressInterval == 0)
                {
                    error.WriteLine(Invariant($"Progress: {packetCount} packets exported"));
                }

                // The split decision for the next frame. The size comes from an in-memory counter of the exporter (no
                // file-system
                // probe), which is cheap enough to read for every packet.
                rotatePending = splitManager.IsSplitting
                    && splitManager.NeedsSplit(byteProgress?.EstimatedOutputBytes ?? 0, filePackets);

                iterator.Advance();

                if (!continueExport)
                {
                    listenerStopped = !cancellationToken.IsCancellationRequested;
                    break;
                }

                if (maxPackets > 0 && packetCount >= maxPackets)
                {
                    break;
                }
            }

            stop?.AbortToken.ThrowIfCancellationRequested();

            // Only an exporter that unsubscribed itself in strict mode discards its unpublished staging split; a first
            // stop
            // signal finishes and publishes the open output whenever at least one packet was written (_FinishOutput
            // discards 0).
            if (listenerStopped && publication is not null && exporter is not null)
            {
                CliCommandSupport.DiscardUnfinished(ref exporter, ref currentPath, splitManager.IsDirectoryOutput,
                    error);
                return packetCount;
            }

            if (exporter is not null)
            {
                _FinishOutput(
                    ref exporter,
                    ref currentPath,
                    ref outputsWritten,
                    filePackets,
                    splitManager,
                    error,
                    publication,
                    stdoutTarget,
                    stop);
            }
            else
            {
                stdoutTarget?.Discard();
            }

            return packetCount;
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
    /// <param name="sources">Active, already-started frame sources in round-robin order.</param>
    /// <param name="createExporter">Factory that opens a new file/directory exporter for a path.</param>
    /// <param name="splitManager">Split policy (size and/or packet count); may disable splitting.</param>
    /// <param name="stack">Protocol stack that owns parsed packets.</param>
    /// <param name="filter">Optional compiled tree filter.</param>
    /// <param name="maxPackets">Stop after this many packets were handed to the exporter (0 = unlimited).</param>
    /// <param name="progressInterval">Print progress every N exported packets to the error writer (0 = silent).</param>
    /// <param name="tolerant">Whether a failed frame read is skipped with a warning.</param>
    /// <param name="error">Receives progress lines and warnings.</param>
    /// <param name="packetIdCounter">Monotonic packet-id allocator.</param>
    /// <param name="cancellationToken">Cooperative cancellation.</param>
    /// <param name="outputsWritten">Number of output files or dataset directories finalized.</param>
    /// <param name="listenerStopped">Whether the loop ended early because a listener stopped.</param>
    /// <returns>Number of packets handed to the exporter.</returns>
    internal static int RunExportLoop(
        List<IFrameSource> sources,
        Func<string, IPacketListener> createExporter,
        SplitOutputManager splitManager,
        Stack stack,
        IFilter? filter,
        int maxPackets,
        int progressInterval,
        bool tolerant,
        TextWriter error,
        ref int packetIdCounter,
        CancellationToken cancellationToken,
        out int outputsWritten,
        out bool listenerStopped)
    {
        CliRunFilter? runFilter = null;
        if (filter is not null)
        {
            runFilter = CliRunFilter.FromTree(filter, stack);
        }

        return RunExportLoop(
            sources, createExporter, splitManager, stack, runFilter, maxPackets, progressInterval, tolerant, error,
                planLog: null,
            ref packetIdCounter, cancellationToken, out outputsWritten, out listenerStopped);
    }

    #endregion

    #region Private Helpers

    /// <summary>
    /// Builds the parse plan for one output: the filter's demand first, then the exporter's (a packet listener that
    /// does not state
    /// one gets a field tree, today's behavior), then a minimal packet-depth demand because the export loop always
    /// needs a parsed
    /// packet object to hand to <c>OnPacket</c>. The plan is rebuilt for every output because each exporter instance
    /// brings its
    /// own observer.
    /// </summary>
    /// <param name="stack">The stack that parses the frames.</param>
    /// <param name="filter">The run filter, or <see langword="null"/>.</param>
    /// <param name="exporter">The exporter of the output that was just opened.</param>
    /// <returns>The plan.</returns>
    private static ParsePlan _CreatePlan(Stack stack, CliRunFilter? filter, IPacketListener exporter)
    {
        ParseDemand exporterDemand = ParseDemand.FieldTree;
        if (exporter is IParseDemandSource source)
        {
            exporterDemand = source.ParseDemand;
        }

        ParseDemand packetDepth = new() { Depth = ParseDepth.Packet };
        ParseDemand[] demands = filter is null
            ? [exporterDemand, packetDepth]
            : [filter.Demand, exporterDemand, packetDepth];

        // Only conflicting caches or indexes can fail here; the CLI never adds a cache and adds at most one index.
        if (!ParsePlan.TryCreate(stack, demands, out ParsePlan? plan, out ParsePlanError planError))
        {
            throw new InvalidOperationException(planError.Message);
        }

        return plan;
    }

    /// <summary>The line of <c>--verbose</c>: the plan, and why a filter builds a field tree when it does.</summary>
    /// <param name="plan">The plan of the first output.</param>
    /// <param name="filter">The run filter, or <see langword="null"/>.</param>
    /// <returns>The line without a line end.</returns>
    internal static string DescribePlan(ParsePlan plan, CliRunFilter? filter) => _DescribePlan(plan, filter);

    private static string _DescribePlan(ParsePlan plan, CliRunFilter? filter)
    {
        string line = "parse: " + plan;
        if (filter?.FallbackReason is { } reason)
        {
            line += " — filter needs the field tree: " + reason;
        }

        return line;
    }

    /// <summary>
    /// Finishes the open output, or discards it when it received no packet: an exporter that is created before the
    /// first parse
    /// may end up without packets (every frame filtered out, or a rotation followed only by rejected frames), and such
    /// an output
    /// must not appear (JSON would otherwise write an empty array file, a dataset folder would stay behind, or stdout
    /// would emit headers).
    /// </summary>
    private static void _FinishOutput(
        ref IPacketListener? exporter,
        ref string? currentPath,
        ref int outputsWritten,
        int filePackets,
        SplitOutputManager splitManager,
        TextWriter error,
        CliOutputPublication? publication,
        CliStdoutTarget? stdoutTarget,
        CliStop? stop)
    {
        if (filePackets == 0)
        {
            stdoutTarget?.Discard();
            CliCommandSupport.DiscardUnfinished(ref exporter, ref currentPath, splitManager.IsDirectoryOutput, error);
            return;
        }

        // OnFinish completes the output, Dispose releases the file handle.
        stop?.SetStep("finalizing output");
        stop?.AbortToken.ThrowIfCancellationRequested();
        exporter!.OnFinish(); // Invariant: callers pass an open exporter.
        (exporter as IDisposable)?.Dispose();
        stdoutTarget?.ThrowIfFaulted();
        stop?.AbortToken.ThrowIfCancellationRequested();
        publication?.Publish();
        outputsWritten++;

        // Finished: from here on nothing of it is cleaned up, even when the next output cannot be opened.
        exporter = null;
        currentPath = null;
        stop?.SetStep("reading frames");
    }

    /// <summary>
    /// Parses arguments and executes export; throws <see cref="ArgumentException"/> on bad args (the caller maps it to
    /// exit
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
        string? formatSpec = null;
        string? filterExpression = null;
        CliSettingsOptionsBuilder settings = new();
        int maxPackets = 0;
        long splitSize = 0;          // MiB
        int splitCount = 0;         // packets
        int progressInterval = 0;
        long blfCacheSize = 0;  // MiB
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
                case "-F" or "--FORMAT":
                    formatSpec = CliArgumentParsing.GetNextArg(args, ref i, "--format");
                    break;
                case "-N" or "--MAX-PACKETS":
                    maxPackets = CliArgumentParsing.ParseNonNegativeInt(
                        CliArgumentParsing.GetNextArg(args, ref i, "--max-packets"),
                        "--max-packets");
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
                case "--FILTER":
                    filterExpression = CliArgumentParsing.GetNextArg(args, ref i, "--filter");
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

        // Required parts, checked before anything is opened. Omitting -o or passing "-o -" streams packets to standard
        // output
        // (defaulting to text:level=line when -f is omitted) unless file-only options were given.
        if (sourceSpecs.Count == 0)
        {
            io.Error.WriteLine("Error: No source files specified.");
            return (int)ExitCode.ArgumentError;
        }

        bool isStdout = string.IsNullOrEmpty(outputPath) || outputPath == "-";
        if (isStdout && CliCommandSupport.CheckStdoutFlags(splitSize, splitCount, overwrite) is { } flagProblem)
        {
            io.Error.WriteLine("Error: " + flagProblem);
            return (int)ExitCode.ArgumentError;
        }

        string effectiveOutputPath = isStdout
            ? "-"
            : outputPath!; // Invariant: !isStdout guarantees outputPath is non-empty.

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
            new ExportArguments(sourceSpecs, effectiveOutputPath, formatSpec, filterExpression, settings.Build(),
                maxPackets,
                splitSizeBytes, splitCount, progressInterval, blfCacheBudgetBytes, tolerant, overwrite, verbose),
            io,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Executes the export pipeline inside a plugin session under two-stage stop-signal handling
    /// (<see cref="CliStop"/>).
    /// </summary>
    /// <param name="arguments">The parsed arguments.</param>
    /// <param name="io">Output and error writers.</param>
    /// <param name="cancellationToken">Outer cancellation token.</param>
    /// <returns>The exit code.</returns>
    private static Task<int> _ExecuteAsync(ExportArguments arguments, CliIo io, CancellationToken cancellationToken) =>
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
    private static int _Run(CliPluginSession session, ExportArguments arguments, CliIo io, CliStop stop)
    {
        PacketFormatConfig format;
        List<SourceConfig> configs;
        try
        {
            format = arguments.FormatSpec is { Length: > 0 } formatSpec
                ? PacketFormatConfig.Parse(formatSpec, session.Registry)
                : arguments.IsStdout
                    ? PacketFormatConfig.Parse("text:level=line", session.Registry)
                    : PacketFormatConfig.FromExtension(Path.GetExtension(arguments.OutputPath), session.Registry);
            configs = arguments.SourceSpecs.ConvertAll(spec => CliCommandSupport.WithBlfCache(
                SourceConfig.Parse(spec, session.Registry),
                arguments.BlfCacheBudgetBytes));
        }
        catch (ArgumentException ex)
        {
            io.Error.WriteLine("Error: " + ex.Message);
            return (int)ExitCode.ArgumentError;
        }

        if (!_OptionTextsAreValid(format, io))
        {
            return (int)ExitCode.ArgumentError;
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
                    _WriteSummary(io.Error, packetCount: 0, outputsWritten: 0, format.IsDirectoryOutput, arguments
                        .IsStdout, stopped: true);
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
    /// Runs the export loop and prints the summary on the error writer.
    /// </summary>
    private static int _RunLoop(ExportArguments arguments, PacketFormatConfig format, List<IFrameSource> sources,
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
            int packetIdCounter = 0;
            int packetCount = RunExportLoop(
                sources,
                path => stdoutTarget is not null
                    ? _CreateStdoutListener(format, stdoutTarget, stack, storedLimit, io, stop.AbortToken)
                    : _CreateListener(format, path, stack, storedLimit, io, stop.AbortToken),
                splitManager,
                stack,
                filter,
                arguments.MaxPackets,
                arguments.ProgressInterval,
                arguments.Tolerant,
                io.Error,
                arguments.Verbose
                    ? io.Error
                    : null,
                ref packetIdCounter,
                stop.InputStopToken,
                out int outputsWritten,
                out bool listenerStopped,
                publication,
                stdoutTarget,
                stop);

            if (listenerStopped)
            {
                io.Error.WriteLine(Invariant(
                    $"Error during export: the exporter stopped after {packetCount} packets, before the input was exported completely."));
                return (int)ExitCode.RuntimeError;
            }

            _WriteSummary(io.Error, packetCount, outputsWritten, format.IsDirectoryOutput, arguments.IsStdout, stop
                .IsStopSignaled);
            CliCommandSupport.WriteLiveLosses(io.Error, sources);
            return (int)ExitCode.Success;
        }
        catch (OperationCanceledException) when (!stop.AbortToken.IsCancellationRequested)
        {
            _WriteSummary(io.Error, packetCount: 0, outputsWritten: 0, format.IsDirectoryOutput, arguments.IsStdout,
                stopped: true);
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
            io.Error.WriteLine(Invariant($"Error during export: {ex.Message}"));
            return (int)ExitCode.RuntimeError;
        }
    }

    /// <summary>Writes the completion or orderly-stop summary line to standard error.</summary>
    private static void _WriteSummary(
        TextWriter error,
        int packetCount,
        int outputsWritten,
        bool isDirectory,
        bool isStdout,
        bool stopped)
    {
        string verb = stopped
            ? "stopped"
            : "complete";
        if (isStdout)
        {
            error.WriteLine(Invariant($"Export {verb}: {packetCount} packets written to stdout."));
            return;
        }

        string outputUnit = isDirectory
            ? "dataset(s)"
            : "file(s)";
        error.WriteLine(Invariant($"Export {verb}: {packetCount} packets written to {outputsWritten} {outputUnit}."));
    }

    /// <summary>Checks the option texts of the format against its option settings, without creating anything.</summary>
    /// <param name="format">The output format with its option texts.</param>
    /// <param name="io">Receives the error line.</param>
    /// <returns><see langword="true"/> when every text is accepted.</returns>
    private static bool _OptionTextsAreValid(PacketFormatConfig format, CliIo io)
    {
        using SettingsManager options = RegistrationOptions.CreateDefaults(format.Registration.RegisterOptions);
        if (RegistrationOptions.TryApplyTexts(options, format.OptionTexts, out PluginError? error))
        {
            return true;
        }

        io.Error.WriteLine("Error: " + error.Value.Message);
        return false;
    }

    /// <summary>Creates the listener at the private staging path of this split.</summary>
    private static IPacketListener _CreateListener(PacketFormatConfig format, string path, Stack stack,
        Func<string, LimitValue?> storedLimit, CliIo io, CancellationToken token)
    {
        string fullPath = path;
        if (!format.TryCreate(fullPath, stack, storedLimit, ignored => io.Error.WriteLine("Warning: " + ignored.Message),
            out IPacketListener? listener, out PluginError? error, token))
        {
            string message = CliCommandSupport.AbandonTarget(fullPath, format.IsDirectoryOutput, error.Value.Message);
            throw error.Value.Code == PluginErrorCode.InvalidOption
                ? new CliUsageException(message)
                : new InvalidOperationException(message);
        }

        if (format.IsDirectoryOutput)
        {
            string? markProblem = ExportTargets.MarkDataset(fullPath);
            if (markProblem is not null)
            {
                (listener as IDisposable)?.Dispose();
                throw new InvalidOperationException(CliCommandSupport.AbandonTarget(fullPath, isDirectory: true,
                    markProblem));
            }
        }

        return listener;
    }

    /// <summary>Creates a stream packet listener writing to <paramref name="stdoutTarget"/>.</summary>
    private static IPacketListener _CreateStdoutListener(PacketFormatConfig format, CliStdoutTarget stdoutTarget,
        Stack stack,
        Func<string, LimitValue?> storedLimit, CliIo io, CancellationToken token)
    {
        if (!format.TryCreateToStdout(
                stdoutTarget,
                stack,
                storedLimit,
                ignored => io.Error.WriteLine("Warning: " + ignored.Message),
                out IPacketListener? listener,
                out PluginError? error,
                token))
        {
            throw error.Value.Code == PluginErrorCode.InvalidOption
                ? new CliUsageException(error.Value.Message)
                : new InvalidOperationException(error.Value.Message);
        }

        return listener;
    }

    /// <summary>Prints usage information for the export command.</summary>
    private static void _PrintUsage(TextWriter error)
    {
        error.WriteLine("Usage: ni export <sources...> [-o <output> | -o -] [options]");
        error.WriteLine();
        error.WriteLine("Parse and export packets to analysis formats or standard output.");
        error.WriteLine();
        error.WriteLine("Arguments:");
        error.WriteLine("  <sources...>          One or more source files or specs");
        error.WriteLine();
        error.WriteLine("Options:");
        error.WriteLine("  -o, --output          Output file/directory path, or -o - / omit -o for standard output");
        error.WriteLine("  -f, --format          Export format spec (see below; overrides extension)");
        error.WriteLine("  --overwrite           Replace an existing output (otherwise an existing output is an error)");
        error.WriteLine("  -n, --max-packets     Maximum number of packets to export");
        error.WriteLine("  --split-size <MB>     Split when exporter EstimatedOutputBytes reaches this size (MiB; live, no FS probe)");
        error.WriteLine("  --split-count <N>     Split output every N packets (files, or sibling Parquet directories)");
        CliFilter.PrintUsageLines(error);
        error.WriteLine("  --profile <name>      Settings profile (must exist; 'default' is created on first use)");
        error.WriteLine("  --settings-path <dir> Base directory for settings storage");
        error.WriteLine("  --set <key>=<value>   Override one setting for this run only, e.g. --set settings.maxFileSize=1GiB (repeatable;");
        error.WriteLine("                        a limit takes a number with a unit, or off; see ni settings describe --limits)");
        error.WriteLine("  --blf-cache-size <MB> Container cache budget for BLF sources (MiB)");
        error.WriteLine("  --progress <N>        Report progress every N packets");
        error.WriteLine("  --tolerant            Skip malformed frames instead of aborting");
        error.WriteLine("  --verbose             Print the parse work chosen for the run (parse: none | fields only, no tree (…) | field tree (…))");
        error.WriteLine("  -h, --help            Show this help message");
        error.WriteLine();
        error.WriteLine("Source specifications (plugins add more kinds; see 'ni plugins list'):");
        error.WriteLine("  capture.pcap[ng]      Auto-detected PCAP/PCAPNG file");
        error.WriteLine("  data.blf              Auto-detected BLF file");
        error.WriteLine("  log.asc               Auto-detected CANalyzer ASC file");
        error.WriteLine("  pcap:path=<file>      Explicit PCAP spec; pcapng:path=<file>, blf:path=<file>, asc:path=<file>");
        error.WriteLine("  live:interface=any|<selector>[,filter=...,count=N,duration=T]");
        error.WriteLine("                        Capture live traffic from all local interfaces or one adapter");
        error.WriteLine("  random:count=N,seed=S,mode=udp4|udp6|tcp4|tcp6|tcpstream4|tcpstream6|ethernet|ipv4|ipv6|can|canfd|fullrandom");
        error.WriteLine("                        Synthetic frames");
        error.WriteLine("  <kind>:key=value,...  Any source kind; options are Core settings (see the documentation of the kind)");
        error.WriteLine();
        error.WriteLine("Format specifications (plugins add more formats; see 'ni plugins list'):");
        error.WriteLine("  csv                   Comma-separated values (default for .csv); No., Time, Info, Length");
        error.WriteLine("  csv:fields=ip.src;udp.dstport,delimiter=;,header=false,bom=false");
        error.WriteLine("                        One column per field (ip.src:last picks an occurrence), delimiter, header row, byte order mark");
        error.WriteLine("  csv:neutralizeFormulas=false");
        error.WriteLine("                        Write text cells unchanged (default: a text cell that starts with = + - @ tab or CR gets a");
        error.WriteLine("                        leading ' so that a spreadsheet does not run it as a formula)");
        error.WriteLine("  json                  Compact JSON (default for .json)");
        error.WriteLine("  json:style=compact    Compact JSON");
        error.WriteLine("  json:style=pretty     Pretty-printed JSON");
        error.WriteLine("  json:style=array      JSON array format");
        error.WriteLine("  json:style=lines      Newline-delimited JSON (one standalone JSON object per line)");
        error.WriteLine("  pbf                   Standard PBF");
        error.WriteLine("  pbf:format=standard   Standard (row-oriented) PBF");
        error.WriteLine("  pbf:format=columnar   Columnar PBF");
        error.WriteLine("  pbf:format=columnar,compressed  Columnar PBF with LZ4");
        error.WriteLine("  text                  Human-readable protocol tree (default for .txt)");
        error.WriteLine("  text:level=line       Single-line packet summary (default when -o is omitted)");
        error.WriteLine("  text:level=summary    Protocol containers only (no field values)");
        error.WriteLine("  text:level=standard   All fields except raw bytes (default for -f text)");
        error.WriteLine("  text:level=full       All fields including raw bytes");
        error.WriteLine("  text:truncate=N       Truncate values at N characters (0 = unlimited, default: 256)");
        error.WriteLine("  text:level=full,truncate=0  Full detail without any truncation");
        error.WriteLine("  parquet               Columnar Parquet directory (requires -o <dir>)");
        error.WriteLine("  duckdb                DuckDB database file (requires -o <file>.duckdb)");
        error.WriteLine();
        error.WriteLine("Examples:");
        error.WriteLine("  ni export live:interface=any");
        error.WriteLine("  ni export live:interface=any -o - -f \"json:style=lines,fields=ip.src;udp.dstport\"");
        error.WriteLine("  ni export capture.pcap -o output.json -f json:style=pretty");
        error.WriteLine("  ni export input.pcap -o data.pbf -f pbf:format=columnar,compressed");
        error.WriteLine("  ni export input.pcap -o output.json -n 100 --progress 10");
        error.WriteLine("  ni export random:count=1000,mode=udp4 -o out.json -f json");
        error.WriteLine("  ni export capture.pcap -o out.txt -f text");
        error.WriteLine("  ni export capture.pcap -o out.csv -f csv:fields=ip.src;udp.dstport");
        error.WriteLine("  ni export capture.pcap -o out.duckdb -f duckdb:fields=ip.src;udp.dstport --verbose");
        error.WriteLine("  ni export capture.pcap -o split.json --split-count 10000");
        error.WriteLine("  ni export capture.pcap -o out_parquet -f parquet");
        error.WriteLine("  ni export capture.pcap -o out_parquet -f parquet --split-count 50000");
        error.WriteLine("  ni export capture.pcap -o out.duckdb -f duckdb");
        error.WriteLine("  ni export capture.pcap -o out.duckdb -f duckdb --split-count 50000");
        error.WriteLine("  ni export capture.pcap -o dns.json --filter \"udp.dstport == 53\"");
        error.WriteLine("  ni export capture.pcap -o out.json --overwrite");
    }

    #endregion
}
