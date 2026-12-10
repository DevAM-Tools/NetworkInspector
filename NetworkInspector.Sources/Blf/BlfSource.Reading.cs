// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Blf;

public sealed partial class BlfSource
{
    #region Constants

    /// <summary>Ids per gate section of <see cref="FramesById"/>: bounds the wait of a concurrent
    /// <see cref="Dispose"/>.</summary>
    private const int _BatchChunk = 64;

    #endregion

    #region Private Helpers

    /// <summary>
    /// Read state of one random-access call: the row cursor of the previous id and the bytes of the container it used.
    /// <see cref="FrameById"/> starts empty; <see cref="FramesById"/> keeps it across its ids, so ids of one container
    /// need neither a row search nor the container cache lock. Container bytes are never mutated after decompression
    /// (the cache drops references, it does not reuse arrays), so holding them is safe.
    /// </summary>
    private struct BlfReadState
    {
        internal BlfRowCursor Cursor;
        internal long ContainerOffset;
        internal byte[]? ContainerData;

        internal static BlfReadState Empty => new() { Cursor = BlfRowCursor.Empty, ContainerOffset = -1 };
    }

    /// <summary>
    /// Performs a full scan of the entire BLF file, populating the index completely.
    /// </summary>
    private void _ScanFull()
    {
        // RecordMarks: the scanner notes every failure with the frame count at that moment (also inside a container),
        // so
        // NextFrame can report each one before the frame that follows it — strict mode in file order.
        BlfIncrementalScanner scanner = new(_Backend, _FileInfo, _Index, gate: _DecompressionSemaphore,
            options: _Options) { RecordMarks = true };
        scanner.OnContainerDecoded = _OnContainerDecoded;
        while (scanner.ScanNext())
        {
            // Index the whole file.
        }

        // Keep what the source needs (channel names, failure marks) and release the scanner with its carry buffers.
        _ChannelNames = scanner.ChannelNames;
        _PendingScanDiagnostics = scanner.TakeMarks();
        _UnreportedSkips = scanner.UnreportedSkips;
        _FullyScanned = true;

        // The scan left the last container in the sequential holder, but reading starts at the first one: holding it
        // would keep up to one decompressed container alive for nothing. The sequential path re-fills the holder.
        _SequentialContainerOffset = -1;
        _SequentialContainer = null;
    }

    /// <summary>
    /// Initializes the scanner for lazy/incremental scanning. Channel names discovered while scanning are read from the
    /// scanner's published snapshot (<see cref="_CurrentChannelNames"/>).
    /// </summary>
    private void _InitializeLazyScanner()
    {
        BlfIncrementalScanner scanner = new(_Backend, _FileInfo, _Index, gate: _DecompressionSemaphore,
            options: _Options) { RecordMarks = true };
        scanner.OnContainerDecoded = _OnContainerDecoded;
        _Scanner = scanner;
    }

    /// <summary>
    /// Channel names for interface naming: the scanner's latest immutable snapshot while a lazy scan runs, the final
    /// names afterwards. Safe from any thread.
    /// </summary>
    private IReadOnlyDictionary<(byte BusType, byte Channel), string>? _CurrentChannelNames
    {
        get
        {
            // One read of the volatile scanner field: a concurrent end of the lazy scan sets _ChannelNames first.
            BlfIncrementalScanner? scanner = _Scanner;
            return scanner is not null
                ? scanner.ChannelNames
                : _ChannelNames;
        }
    }

    /// <summary>
    /// Scanner callback (scanning thread): keeps the decoded container as the current sequential container, so the
    /// first <see cref="_BuildFrame"/> of each of its frames needs no second inflate, and offers it to the
    /// random-access cache. An oversize blob is simply not retained by the cache; the holder still serves it.
    /// </summary>
    private void _OnContainerDecoded(long containerFileOffset, byte[] decoded)
    {
        _SequentialContainerOffset = containerFileOffset;
        _SequentialContainer = decoded;

        lock (_ContainerCacheLock)
        {
            _PutIntoCacheIfEligible(containerFileOffset, decoded);
        }
    }

    /// <summary>
    /// Inserts <paramref name="decoded"/> into <see cref="_CurrentCache"/> only when its byte size fits within
    /// <see cref="BlfSourceOptions.ContainerCacheSize"/>. Caller holds <see cref="_ContainerCacheLock"/>.
    /// </summary>
    private void _PutIntoCacheIfEligible(long containerFileOffset, byte[] decoded)
    {
        LimitValue budget = _Options.ContainerCacheSize;
        if (!budget.IsOff && decoded.Length > budget.Value)
        {
            return;
        }

        _CurrentCache.Put(containerFileOffset, decoded);
    }

    /// <summary>
    /// Pure (read-only) variant of <see cref="_BuildFrame"/> for random-access callers.
    /// Returns <c>null</c> on any failure without mutating statistics, raising the
    /// <see cref="FrameSkipped"/> event, or setting the abort flag. This guarantees
    /// that <see cref="FrameById"/> never poisons sequential consumption.
    /// </summary>
    /// <remarks>
    /// <para><b>Snapshot invariant:</b> Any field that may be mutated concurrently
    /// (e.g. by <see cref="Dispose"/>) must be read exactly once via
    /// <see cref="System.Threading.Volatile"/> and stored in a local
    /// variable. That local is then passed to all helper methods so that no helper
    /// re-reads the field and observes a different (e.g. nulled-out) value.
    /// Specifically, <c>_Registry</c> is snapshotted once and passed to
    /// <see cref="_GetOrRegisterInterface"/>; callers must never re-read <c>_Registry</c>
    /// inside the same logical operation.</para>
    /// </remarks>
    /// <param name="frameIndex">Frame id.</param>
    /// <param name="state">Per-call read state (<see cref="BlfReadState.Empty"/> for one id).</param>
    /// <param name="useCursor">True for a batch: resolve the row through the state's cursor.</param>
    /// <param name="cancellationToken">Cancels a container decompression wait.</param>
    private Frame? _TryBuildFrame(int frameIndex, ref BlfReadState state, bool useCursor,
        CancellationToken cancellationToken = default)
    {
        // A single id resolves its row with one search; a batch keeps the row of its previous id in the cursor.
        bool located = useCursor
            ? _Index.TryGetLocation(frameIndex, ref state.Cursor, out BlfFrameLocation location)
            : _Index.TryGetLocation(frameIndex, out location);
        if (!located)
        {
            return null;
        }

        ReadOnlyMemory<byte>? frameData = _TryExtractFrameData(
            in location, frameIndex, ref state, cancellationToken, out IndexedObject indexed);
        if (frameData is null)
        {
            return null;
        }

        // Snapshot _Registry once (see snapshot invariant in XML remarks above).
        // Dispose() can null _Registry between the disposed check in FrameById() and here.
        FrameInterfaceRegistry? registry = _Registry;
        if (registry is null)
        {
            return null;
        }

        LinkType linkType = BlfFrameDispatcher.LinkTypeForObject(indexed.ObjectType);
        FrameInterfaceId interfaceId = _GetOrRegisterInterface(
            indexed.ObjectType, indexed.Channel, registry, indexed.HardwareChannel);

        ParseResult<Frame> result = Frame.Create(
            frameIndex,
            new Timestamp(indexed.TimestampNanos),
            frameData.Value,
            linkType,
            interfaceId,
            registry);

        if (!result.IsSuccess)
        {
            return null;
        }

        return result.Value;
    }

    /// <summary>
    /// Fields of one indexed object re-read from its header: the values the scanner derived when it accepted the
    /// object (type, channel from <see cref="BlfFrameDispatcher.TryGetChannel"/>, absolute timestamp) plus the
    /// Ethernet hardware channel of the dispatched frame.
    /// </summary>
    private readonly record struct IndexedObject(uint ObjectType, ushort Channel, long TimestampNanos,
        ushort? HardwareChannel);

    /// <summary>
    /// Pure (read-only) variant of <see cref="_ExtractFrameData"/> for random-access callers.
    /// Returns <c>null</c> on any failure without invoking <see cref="_HandleSkip"/>.
    /// Runs inside a <see cref="_Gate"/> section, so backend spans stay valid while they are parsed;
    /// raw objects are parsed straight from the backend and copied once into the frame (never aliased).
    /// </summary>
    private ReadOnlyMemory<byte>? _TryExtractFrameData(
        in BlfFrameLocation location, int frameIndex, ref BlfReadState state, CancellationToken cancellationToken,
            out IndexedObject indexed)
    {
        indexed = default;
        BlfObjectInfo objInfo;
        if (location.ObjectOffset >= 0)
        {
            // The container of the previous id of this call is reused without any lookup; another one is fetched.
            byte[]? containerData = state.ContainerData is { } held && state.ContainerOffset == location.ContainerOffset
                ? held
                : _GetContainerDataMemoized(location.ContainerOffset, cancellationToken);
            state.ContainerOffset = location.ContainerOffset;
            state.ContainerData = containerData is { Length: > 0 }
                ? containerData
                : null;
            if (containerData is null || containerData.Length == 0 || location.ObjectOffset > containerData.Length)
            {
                return null;
            }

            ReadOnlyMemory<byte> objectMemory;
            if (location.ObjectLength >= 0 && (long)location.ObjectOffset + location.ObjectLength > containerData
                .Length)
            {
                byte[]? stitched = _TryMaterializeSpanningObject(
                    location.ContainerOffset, containerData, location.ObjectOffset, location.ObjectLength,
                    frameIndex, randomAccess: true, reportErrors: false, cancellationToken);
                if (stitched is null)
                {
                    return null;
                }

                objectMemory = stitched;
            }
            else
            {
                // The object header bounds the object: the parser slices exactly its skip distance.
                objectMemory = containerData.AsMemory(location.ObjectOffset);
            }

            if (!BlfObjectHeaderParser.TryParse(objectMemory.Span, location.ContainerOffset, objectMemory, out objInfo,
                out _))
            {
                return null;
            }
        }
        else
        {
            // Raw object: the skip-distance rules of the scanner's outer loop give the object length.
            ReadOnlySpan<byte> header = _Backend.GetSpan(location.ContainerOffset, BlfConstants.BlockHeaderSize);
            if (!BlfBlockHeader.TryGetSkipDistance(header, out _, out int rawLength, _Options.MaxObjectSize)
                || location.ContainerOffset + rawLength > _Backend.FileSize)
            {
                return null;
            }

            // Parse in place: the gate section keeps the mapping alive, and the parsers copy the frame bytes out.
            ReadOnlySpan<byte> objectSpan = _Backend.GetSpan(location.ContainerOffset, rawLength);
            if (objectSpan.Length < rawLength
                || !BlfObjectHeaderParser.TryParse(objectSpan, location.ContainerOffset, out objInfo, out _))
            {
                return null;
            }
        }

        // The channel the scanner derived when it accepted the object; a failure means the bytes changed.
        if (!BlfFrameDispatcher.TryGetChannel(objInfo.ObjectType, objInfo.Payload, out ushort channel)
            || !BlfFrameDispatcher.TryDispatch(in objInfo, out BlfFrameResult result))
        {
            return null;
        }

        indexed = new IndexedObject(
            objInfo.ObjectType,
            channel,
            BlfTimestamp.ToAbsolute(_FileInfo.StartOffsetNanos, objInfo.TimestampNanos),
            result.HardwareChannel);
        return result.FrameData;
    }

    /// <summary>
    /// Builds a <see cref="Frame"/> from the index location at the given position.
    /// Re-parses the object from the file or cached container data.
    /// Reports errors via <see cref="_HandleSkip"/> when frame construction fails.
    /// </summary>
    private Frame? _BuildFrame(int frameIndex, CancellationToken cancellationToken = default)
    {
        // The row cursor resolves consecutive frames of one container without any row lookup (NextFrame thread only).
        if (!_Index.TryGetLocation(frameIndex, ref _SequentialRow, out BlfFrameLocation location))
        {
            _HandleSkip(new FrameReadErrorEventArgs
            {
                FrameIndex = frameIndex,
                FileOffset = -1,
                Kind = FrameReadErrorKind.CorruptedBlock,
                Message = Invariant($"Frame {frameIndex} has no index location."),
            });
            return null;
        }

        // Get or decompress the container data
        ReadOnlyMemory<byte>? frameData = _ExtractFrameData(
            in location, frameIndex, cancellationToken, out IndexedObject indexed);
        if (frameData is null)
        {
            // Error already reported in _ExtractFrameData
            return null;
        }

        // Snapshot _Registry; Dispose() can null it between the disposed check in
        // NextFrame() and this Frame.Create call.
        FrameInterfaceRegistry? registry = _Registry;
        if (registry is null)
        {
            return null;
        }

        // Determine link type from object type
        LinkType linkType = BlfFrameDispatcher.LinkTypeForObject(indexed.ObjectType);

        // Get or register the interface, passing the snapshotted registry so we never re-read _Registry inside the lock
        // (TOCTOU race with Dispose() nulling it). Consecutive frames of one channel reuse the last id without the
        // lock;
        // an id never changes once registered for this source.
        (uint, ushort, ushort?) key = (indexed.ObjectType, indexed.Channel, indexed.HardwareChannel);
        FrameInterfaceId interfaceId;
        if (_SequentialInterfaceId.IsValid && key == _SequentialInterfaceKey)
        {
            interfaceId = _SequentialInterfaceId;
        }
        else
        {
            interfaceId = _GetOrRegisterInterface(indexed.ObjectType, indexed.Channel, registry, indexed
                .HardwareChannel);
            _SequentialInterfaceKey = key;
            _SequentialInterfaceId = interfaceId;
        }

        ParseResult<Frame> result = Frame.Create(
            frameIndex,
            new Timestamp(indexed.TimestampNanos),
            frameData.Value,
            linkType,
            interfaceId,
            registry);

        if (result.IsSuccess)
        {
            return result.Value;
        }

        _HandleSkip(new FrameReadErrorEventArgs
        {
            FrameIndex = frameIndex,
            FileOffset = location.ContainerOffset,
            Kind = FrameReadErrorKind.Other,
            Message = Invariant($"Frame creation failed for object type 0x{indexed.ObjectType:X} at offset {location.ContainerOffset}.")
        });

        return null;
    }

    /// <summary>
    /// Extracts the frame data for a given index location.
    /// For container objects: retrieves from cache or decompresses the container,
    /// then re-parses the object at the stored offset.
    /// For raw objects: reads directly from the primary backend span (sequential path).
    /// Reports errors via <see cref="_HandleSkip"/> on failure.
    /// </summary>
    private ReadOnlyMemory<byte>? _ExtractFrameData(
        in BlfFrameLocation location, int frameIndex, CancellationToken cancellationToken, out IndexedObject indexed)
    {
        indexed = default;
        ReadOnlyMemory<byte> objectMemory = default;
        ReadOnlySpan<byte> objectSpan;
        bool hasObjectMemory;

        if (location.ObjectOffset >= 0)
        {
            // Container object: get decompressed container data
            byte[]? containerData = _GetContainerData(location.ContainerOffset, frameIndex, cancellationToken);
            if (containerData is null || containerData.Length == 0)
            {
                // Error already reported in _GetContainerData (or container is empty)
                return null;
            }

            if (location.ObjectOffset > containerData.Length)
            {
                _HandleSkip(new FrameReadErrorEventArgs
                {
                    FrameIndex = frameIndex,
                    FileOffset = location.ContainerOffset,
                    Kind = FrameReadErrorKind.CorruptedBlock,
                    Message = Invariant($"Object offset {location.ObjectOffset} exceeds container size {containerData.Length}.")
                });
                return null;
            }

            if (location.ObjectLength >= 0 && (long)location.ObjectOffset + location.ObjectLength > containerData
                .Length)
            {
                byte[]? stitched = _TryMaterializeSpanningObject(
                    location.ContainerOffset, containerData, location.ObjectOffset, location.ObjectLength,
                    frameIndex, randomAccess: false, reportErrors: true, cancellationToken);
                if (stitched is null)
                {
                    return null;
                }

                objectMemory = stitched;
            }
            else
            {
                // The object header bounds the object: the parser slices exactly its skip distance.
                objectMemory = containerData.AsMemory(location.ObjectOffset);
            }

            objectSpan = objectMemory.Span;
            hasObjectMemory = true;
        }
        else
        {
            // Raw file object — sequential path uses the primary mmap/in-memory span; the outer-loop skip rules give
            // the object length.
            ReadOnlySpan<byte> header = _Backend.GetSpan(location.ContainerOffset, BlfConstants.BlockHeaderSize);
            if (!BlfBlockHeader.TryGetSkipDistance(header, out _, out int rawLength, _Options.MaxObjectSize)
                || location.ContainerOffset + rawLength > _Backend.FileSize)
            {
                _HandleSkip(new FrameReadErrorEventArgs
                {
                    FrameIndex = frameIndex,
                    FileOffset = location.ContainerOffset,
                    Kind = FrameReadErrorKind.CorruptedBlock,
                    Message = Invariant(
                        $"Raw object at offset {location.ContainerOffset} no longer has a valid header within file size {_Backend.FileSize}.")
                });
                return null;
            }

            objectSpan = _Backend.GetSpan(location.ContainerOffset, rawLength);
            hasObjectMemory = false;
        }

        bool parsed = hasObjectMemory
            ? BlfObjectHeaderParser.TryParse(objectSpan, location.ContainerOffset, objectMemory,
                out BlfObjectInfo objInfo, out _)
            : BlfObjectHeaderParser.TryParse(objectSpan, location.ContainerOffset, out objInfo, out _);
        if (!parsed || !BlfFrameDispatcher.TryGetChannel(objInfo.ObjectType, objInfo.Payload, out ushort channel))
        {
            _HandleSkip(new FrameReadErrorEventArgs
            {
                FrameIndex = frameIndex,
                FileOffset = location.ContainerOffset,
                Kind = FrameReadErrorKind.MalformedHeader,
                Message = Invariant($"Failed to parse object header at offset {location.ContainerOffset}.")
            });
            return null;
        }

        // Sequential frames go into the frame slab when slabs are on (also Ethernet, which then no longer aliases the
        // container); random access always builds its own arrays.
        if (!BlfFrameDispatcher.TryDispatch(in objInfo, out BlfFrameResult result, _Slabs))
        {
            _HandleSkip(new FrameReadErrorEventArgs
            {
                FrameIndex = frameIndex,
                FileOffset = location.ContainerOffset,
                Kind = FrameReadErrorKind.MalformedHeader,
                Message = Invariant($"Failed to dispatch object type 0x{objInfo.ObjectType:X} at offset {location.ContainerOffset}.")
            });
            return null;
        }

        indexed = new IndexedObject(
            objInfo.ObjectType,
            channel,
            BlfTimestamp.ToAbsolute(_FileInfo.StartOffsetNanos, objInfo.TimestampNanos),
            result.HardwareChannel);
        return result.FrameData;
    }

    /// <summary>
    /// Random-access container lookup with a per-thread memo of the last container used: ids read one after another
    /// mostly fall into the same container, and the memo answers them without touching
    /// <see cref="_ContainerCacheLock"/>
    /// (several reading threads otherwise queue on that one lock for every frame). Falls back to
    /// <see cref="_TryGetContainerData"/> on a miss.
    /// </summary>
    /// <remarks>
    /// The bytes of a decompressed container are never changed after decompression (the cache drops references, it does
    /// not reuse arrays), so holding them is safe. The memo is keyed by a process-unique source id, never by reference,
    /// so
    /// it keeps no source alive and never matches another source. It holds one container per thread that reads this
    /// way, until that thread's next lookup of another container (or <see cref="Dispose"/> on the same thread); with
    /// <see cref="BlfSourceOptions.CacheBudget"/> 0 nothing is retained, so no memo is used.
    /// </remarks>
    private byte[]? _GetContainerDataMemoized(long containerFileOffset, CancellationToken cancellationToken)
    {
        LimitValue cacheBudget = _Options.ContainerCacheSize;
        if (!cacheBudget.IsOff && cacheBudget.Value == 0)
        {
            return _TryGetContainerData(containerFileOffset, cancellationToken);
        }

        ContainerMemo? memo = _Memo;
        if (memo is not null
            && memo.Owner == _MemoOwner
            && memo.Offset == containerFileOffset
            && memo.Data is not null
            && memo.Data.TryGetTarget(out byte[]? memoized))
        {
            return memoized;
        }

        byte[]? data = _TryGetContainerData(containerFileOffset, cancellationToken);
        if (data is { Length: > 0 } && (cacheBudget.IsOff || data.Length <= cacheBudget.Value))
        {
            memo ??= _Memo = new();
            memo.Owner = _MemoOwner;
            memo.Offset = containerFileOffset;
            if (memo.Data is null)
            {
                memo.Data = new WeakReference<byte[]>(data);
            }
            else
            {
                memo.Data.SetTarget(data);
            }
        }

        return data;
    }

    /// <summary>
    /// The last container one thread read by id: source id, container file offset, and a weak reference to the
    /// decompressed bytes so the per-thread memo never pins containers past cache eviction or <see cref="Dispose"/>.
    /// </summary>
    private sealed class ContainerMemo
    {
        public long Owner;
        public long Offset;
        public WeakReference<byte[]>? Data;
    }

    /// <summary>
    /// Pure (read-only) variant of <see cref="_GetContainerData"/> for random-access callers.
    /// Returns the cached decompressed container if present, otherwise decompresses it silently
    /// (no <see cref="_HandleSkip"/>, no sequential counter mutation).
    /// Returns an empty array on any failure except
    /// <see cref="Format.BlfDecompressionLimitExceededException"/>, which propagates to the
    /// caller so it can react.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Thread-safety: all accesses to <see cref="_ContainerCache"/> and
    /// <see cref="_PendingDecompressions"/> are guarded by <see cref="_ContainerCacheLock"/>.
    /// Decompression and semaphore acquisition run outside the lock so that a long-running
    /// zlib/LZ4 pass on one thread never blocks parallel cache hits on other threads.
    /// </para>
    /// <para>
    /// Deduplication: when several threads request the same container offset concurrently,
    /// exactly one becomes the "winner" and performs the decompression. All others wait on
    /// <see cref="ContainerDecompressionWork.Ready"/> and share the winner's result.
    /// The per-container peak memory is therefore bounded by
    /// <see cref="BlfSourceOptions.MaxUncompressedContainerSize"/> regardless of concurrency.
    /// </para>
    /// <para>
    /// Concurrency limit: <see cref="_DecompressionSemaphore"/> ensures that at most
    /// <see cref="BlfSourceOptions.MaxDecompressionConcurrency"/> decompressions run at the same
    /// time across all container offsets. Waiting threads do not hold a semaphore slot.
    /// </para>
    /// </remarks>
    private byte[]? _TryGetContainerData(long containerFileOffset, CancellationToken cancellationToken = default)
    {
        ContainerDecompressionWork work;
        bool isWinner;

        lock (_ContainerCacheLock)
        {
            if (_CurrentCache.TryGet(containerFileOffset, out byte[]? cached))
            {
                return cached;
            }

            if (_PendingDecompressions.TryGetValue(containerFileOffset, out work!))
            {
                isWinner = false;
            }
            else
            {
                work = new();
                _PendingDecompressions[containerFileOffset] = work;
                isWinner = true;
            }
        }

        if (!isWinner)
        {
            // Another thread is already decompressing this container. Wait for it to finish.
            work.Ready.Wait(cancellationToken);

            lock (_ContainerCacheLock)
            {
                // Winner succeeded: the result is in the cache, or handed over directly when the cache did not keep it.
                if (_CurrentCache.TryGet(containerFileOffset, out byte[]? cached))
                {
                    return cached;
                }

                if (work.Result is { } shared)
                {
                    return shared;
                }

                if (work.Error is BlfDecompressionLimitExceededException limit && _Options.ThrowsOnContainerLimit)
                {
                    throw limit;
                }
            }

            // Winner failed. The failure was already counted by the winner thread.
            // Return null without double-counting; the caller will treat a missing container
            // the same way it would treat any other decompression failure.
            return null;
        }

        // Winner path: read headers, acquire semaphore, decompress.
        byte[]? decompressed = null;
        Exception? failure = null;

        // Problem avoided: any exception that the typed handler below does not take (an IOException from the mapped
        // view,
        // an ObjectDisposedException from a racing Dispose, a defect) used to skip the publish step, so the in-flight
        // entry stayed in _PendingDecompressions and every thread waiting for this container (and a later Dispose that
        // waits for those threads) blocked forever. The finally block completes and removes the entry on every path;
        // waiters see the unexpected exception as the failure and return an empty result. The winner still rethrows it:
        // it is not a malformed-file condition, so it must not be hidden.
        try
        {
            if (!_TryReadContainerPayload(containerFileOffset,
                out ReadOnlySpan<byte> payloadData,
                out ushort compressionMethod, out uint uncompressedSize, out _, out _))
            {
                failure = new BlfException(Invariant($"Failed to parse container headers at offset {containerFileOffset}."));
            }
            else
            {
                // CancellationToken.None is intentional: forwarding the caller token would leave the
                // work entry dangling in _PendingDecompressions if the winner is cancelled while
                // holding the semaphore, deadlocking all waiters for this container. The token is
                // already checked at the FrameById entry point before this code is reached.
                _DecompressionSemaphore.Wait();
                try
                {
                    _ = Interlocked.Increment(ref _SourceDecompressionCount);
                    decompressed = BlfContainer.Decompress(
                        payloadData,
                        compressionMethod,
                        uncompressedSize,
                        _Options.MaxUncompressedContainerSize);
                }
                catch (Exception ex) when (
                    ex is BlfException or OutOfMemoryException or BlfDecompressionLimitExceededException)
                {
                    failure = ex;
                }
                finally
                {
                    _DecompressionSemaphore.Release();
                }
            }
        }
        catch (Exception unexpected)
        {
            // Not a malformed-capture condition: record it for the waiters (published by the finally block), count it
            // like
            // any other failed inflate, and let it propagate to the caller.
            failure = unexpected;
            Interlocked.Increment(ref _RandomAccessFailureCount);
            throw;
        }
        finally
        {
            _PublishContainerWork(containerFileOffset, work, decompressed, failure);
        }

        // Counting the failure happens outside the lock to keep the critical section as short as possible. The counter
        // is
        // only a diagnostic (RandomAccessFailureCount), nobody decides on it, so a waiter that already woke up on
        // Ready.Set() may run before the increment. Only the winner counts: waiters of the same container return []
        // without
        // counting, so one failed inflate is one failure however many threads were waiting for it.
        if (failure is not null)
        {
            Interlocked.Increment(ref _RandomAccessFailureCount);
        }

        if (failure is BlfDecompressionLimitExceededException && _Options.ThrowsOnContainerLimit)
        {
            throw failure;
        }

        if (decompressed is null)
        {
            return null;
        }

        return decompressed;
    }

    /// <summary>
    /// Gets decompressed container data for the sequential read path, using the 2Q cache.
    /// Reports decompression and parse failures via <see cref="_HandleSkip"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Called only from the single-threaded <see cref="NextFrame"/> path.
    /// The cache lock is still taken to remain consistent with parallel
    /// <see cref="_TryGetContainerData"/> calls arriving from <see cref="FrameById"/> on
    /// other threads.
    /// </para>
    /// <para>
    /// Deduplication: shares the same <see cref="_PendingDecompressions"/> dictionary as
    /// <see cref="_TryGetContainerData"/>, so a container that a random-access thread has
    /// already started decompressing will not be re-decompressed by the sequential path;
    /// this path waits and then calls <see cref="_HandleSkip"/> if the other thread failed.
    /// </para>
    /// </remarks>
    private byte[]? _GetContainerData(long containerFileOffset, int frameIndex, CancellationToken cancellationToken =
        default)
    {
        // Sequential fast path: the scanner just decoded this container; no lock, no second inflate.
        if (containerFileOffset == _SequentialContainerOffset && _SequentialContainer is { } current)
        {
            return current;
        }

        ContainerDecompressionWork work;
        bool isWinner;

        lock (_ContainerCacheLock)
        {
            if (_CurrentCache.TryGet(containerFileOffset, out byte[]? cached))
            {
                return _HoldSequentialContainer(containerFileOffset, cached);
            }

            if (_PendingDecompressions.TryGetValue(containerFileOffset, out work!))
            {
                isWinner = false;
            }
            else
            {
                work = new();
                _PendingDecompressions[containerFileOffset] = work;
                isWinner = true;
            }
        }

        if (!isWinner)
        {
            // A random-access thread is already decompressing this container. Wait for it.
            work.Ready.Wait(cancellationToken);

            lock (_ContainerCacheLock)
            {
                if (_CurrentCache.TryGet(containerFileOffset, out byte[]? cached))
                {
                    return _HoldSequentialContainer(containerFileOffset, cached);
                }

                // Handed over directly when the cache did not keep the result (budget 0 or an oversize container).
                if (work.Result is { } shared)
                {
                    return _HoldSequentialContainer(containerFileOffset, shared);
                }

                if (work.Error is BlfDecompressionLimitExceededException limit && _Options.ThrowsOnContainerLimit)
                {
                    throw limit;
                }
            }

            // Winner failed — report via _HandleSkip so the sequential path surfaces the error.
            _HandleSkip(new FrameReadErrorEventArgs
            {
                FrameIndex = frameIndex,
                FileOffset = containerFileOffset,
                Kind = FrameReadErrorKind.DecompressionFailure,
                Message = Invariant($"Container decompression failed at offset {containerFileOffset}: ")
                    + (work.Error is OutOfMemoryException
                        ? "OutOfMemoryException"
                        : work.Error?.Message ?? "unknown error"),
            });
            return null;
        }

        // Winner path: read headers, acquire semaphore, decompress.
        byte[]? decompressed = null;
        Exception? failure = null;
        FrameReadErrorEventArgs? errorArgs = null;

        // Same guarantee as in _TryGetContainerData: an exception outside the typed handler must not leave the
        // in-flight
        // entry behind (a random-access thread waiting for this container would block forever). The finally block
        // completes and removes the entry on every path; the unexpected exception still propagates to the caller.
        try
        {
            if (!_TryReadContainerPayload(containerFileOffset,
                out ReadOnlySpan<byte> payloadData,
                out ushort compressionMethod, out uint uncompressedSize,
                out FrameReadErrorKind errorKind, out string? errorMessage))
            {
                failure = new BlfException(errorMessage ?? Invariant($"Failed to parse container headers at offset {containerFileOffset}."));
                errorArgs = new FrameReadErrorEventArgs
                {
                    FrameIndex = frameIndex,
                    FileOffset = containerFileOffset,
                    Kind = errorKind,
                    Message = failure.Message,
                };
            }
            else
            {
                // CancellationToken.None is intentional: forwarding the caller token would leave the
                // work entry dangling in _PendingDecompressions if the winner is cancelled while
                // holding the semaphore, deadlocking all waiters for this container. The token is
                // already checked at the NextFrame call chain entry point before this code is reached.
                _DecompressionSemaphore.Wait();
                try
                {
                    _ = Interlocked.Increment(ref _SourceDecompressionCount);
                    decompressed = BlfContainer.Decompress(
                        payloadData,
                        compressionMethod,
                        uncompressedSize,
                        _Options.MaxUncompressedContainerSize);
                }
                catch (Exception ex) when (
                    ex is BlfException or OutOfMemoryException or BlfDecompressionLimitExceededException)
                {
                    failure = ex;
                    errorArgs = new FrameReadErrorEventArgs
                    {
                        FrameIndex = frameIndex,
                        FileOffset = containerFileOffset,
                        Kind = FrameReadErrorKind.DecompressionFailure,
                        Message = Invariant($"Container decompression failed at offset {containerFileOffset}: ") +
                                  Invariant($"{(ex is OutOfMemoryException ? "OutOfMemoryException" : ex.Message)}"),
                    };
                }
                finally
                {
                    _DecompressionSemaphore.Release();
                }
            }
        }
        catch (Exception unexpected)
        {
            // Not a malformed-capture condition: waiters get it as the failure (published by the finally block) and the
            // caller sees the exception itself.
            failure = unexpected;
            throw;
        }
        finally
        {
            _PublishContainerWork(containerFileOffset, work, decompressed, failure);
        }

        if (failure is BlfDecompressionLimitExceededException && _Options.ThrowsOnContainerLimit)
        {
            throw failure;
        }

        // Report errors outside the lock to keep the critical section short.
        if (errorArgs is not null)
        {
            _HandleSkip(errorArgs);
        }

        if (decompressed is null)
        {
            return null;
        }

        return _HoldSequentialContainer(containerFileOffset, decompressed);
    }

    /// <summary>
    /// Completes the in-flight entry of a container: stores the result (cache and direct hand-over) or the failure,
    /// removes the entry, and wakes the waiters. Runs in a <c>finally</c> block of the winner, so it must not fail
    /// halfway:
    /// the removal and the signal are in their own <c>finally</c>, which keeps them running even when the cache throws.
    /// Remove, signal, and result form one step under <see cref="_ContainerCacheLock"/>, so no waiter observes a
    /// partial
    /// state.
    /// </summary>
    /// <param name="containerFileOffset">Key of the entry in <see cref="_PendingDecompressions"/>.</param>
    /// <param name="work">The entry the calling winner registered.</param>
    /// <param name="decompressed">The decoded container on success.</param>
    /// <param name="failure">The failure, or null on success.</param>
    private void _PublishContainerWork(long containerFileOffset, ContainerDecompressionWork work, byte[]? decompressed,
        Exception? failure)
    {
        lock (_ContainerCacheLock)
        {
            try
            {
                if (failure is null && decompressed is not null)
                {
                    // Hand the bytes over first: if the cache refuses them, the waiters still get the result.
                    work.Result = decompressed;
                    _PutIntoCacheIfEligible(containerFileOffset, decompressed);
                }
                else
                {
                    // A missing result without a recorded failure cannot happen; it is reported like a failure so a
                    // waiter
                    // never mistakes it for an empty container.
                    work.Error = failure
                        ?? new BlfException(Invariant($"No decompressed data for the container at offset {containerFileOffset}."));
                }
            }
            finally
            {
                _PendingDecompressions.Remove(containerFileOffset);
                work.Ready.Set();
            }
        }
    }

    /// <summary>
    /// Keeps <paramref name="decoded"/> as the current sequential container, so the following frames of the same
    /// container neither take the cache lock nor inflate it again — also with the cache disabled
    /// (<see cref="BlfSourceOptions.CacheBudget"/> 0). NextFrame thread only; holds at most one container.
    /// </summary>
    private byte[] _HoldSequentialContainer(long containerFileOffset, byte[] decoded)
    {
        _SequentialContainerOffset = containerFileOffset;
        _SequentialContainer = decoded;
        return decoded;
    }

    /// <summary>
    /// Copies a container object that starts in one decompressed blob and continues in the
    /// next LOG_CONTAINER blobs. Used when <c>object_length</c> overruns the first container.
    /// </summary>
    /// <remarks>
    /// Mirrors the scanner's carry rule (the unread tail of one container is prepended to the next one), but on demand:
    /// the index keeps only the start and the length of such an object. Split objects are rare (a defective writer), so
    /// the
    /// copy into a fresh array per call is accepted instead of caching stitched blobs. The length is bounded by
    /// <see cref="BlfConstants.MaxBlockReadSize"/> because it originates from an untrusted <c>object_length</c>.
    /// </remarks>
    private byte[]? _TryMaterializeSpanningObject(
        long firstContainerOffset,
        byte[] firstContainerData,
        int objectOffset,
        int objectLength,
        int frameIndex,
        bool randomAccess,
        bool reportErrors,
        CancellationToken cancellationToken)
    {
        if (objectOffset < 0 || objectLength <= 0 || objectLength > _Options.MaxObjectSize)
        {
            if (reportErrors)
            {
                _HandleSkip(new FrameReadErrorEventArgs
                {
                    FrameIndex = frameIndex,
                    FileOffset = firstContainerOffset,
                    Kind = FrameReadErrorKind.CorruptedBlock,
                    Message = Invariant($"Split container object at offset {firstContainerOffset} has invalid bounds."),
                });
            }

            return null;
        }

        // Every byte up to objectLength is overwritten before the array is returned; on early failure the array is
        // discarded unexposed.
        byte[] result = GC.AllocateUninitializedArray<byte>(objectLength);
        int filled = 0;
        long containerOffset = firstContainerOffset;
        int skipInContainer = objectOffset;
        byte[]? currentDecoded = firstContainerData;

        while (filled < objectLength)
        {
            cancellationToken.ThrowIfCancellationRequested();

            byte[]? decoded = currentDecoded
                ?? (randomAccess
                    ? _TryGetContainerData(containerOffset, cancellationToken)
                    : _GetContainerData(containerOffset, frameIndex, cancellationToken));
            currentDecoded = null;
            if (decoded is null)
            {
                return null;
            }

            if (skipInContainer > decoded.Length)
            {
                if (reportErrors)
                {
                    _HandleSkip(new FrameReadErrorEventArgs
                    {
                        FrameIndex = frameIndex,
                        FileOffset = containerOffset,
                        Kind = FrameReadErrorKind.CorruptedBlock,
                        Message = Invariant($"Split object inner offset {skipInContainer} exceeds container size {decoded.Length}."),
                    });
                }

                return null;
            }

            if (decoded.Length > skipInContainer)
            {
                ReadOnlySpan<byte> slice = decoded.AsSpan(skipInContainer);
                int copy = Math.Min(slice.Length, objectLength - filled);
                slice[..copy].CopyTo(result.AsSpan(filled));
                filled += copy;
            }

            skipInContainer = 0;

            if (filled >= objectLength)
            {
                break;
            }

            if (!_TryFindNextLogContainerOffset(containerOffset, out long nextOffset))
            {
                if (reportErrors)
                {
                    _HandleSkip(new FrameReadErrorEventArgs
                    {
                        FrameIndex = frameIndex,
                        FileOffset = containerOffset,
                        Kind = FrameReadErrorKind.TruncatedStream,
                        Message = Invariant($"Split object at offset {firstContainerOffset} has no following log container."),
                    });
                }

                return null;
            }

            containerOffset = nextOffset;
        }

        return result;
    }

    /// <summary>
    /// Finds the next file-level LOG_CONTAINER after the object at
    /// <paramref name="currentContainerOffset"/> using skip-then-1-byte <c>LOBJ</c> scan.
    /// </summary>
    private bool _TryFindNextLogContainerOffset(long currentContainerOffset, out long nextOffset)
    {
        nextOffset = 0;
        long fileSize = _Backend.FileSize;
        if (currentContainerOffset + BlfConstants.BlockHeaderSize > fileSize)
        {
            return false;
        }

        int headerFetch = (int)Math.Min(BlfConstants.BlockHeaderSize, fileSize - currentContainerOffset);
        ReadOnlySpan<byte> headerSpan = _Backend.GetSpan(currentContainerOffset, headerFetch);
        if (!BlfBlockHeader.TryParse(headerSpan, out BlfBlockHeader currentHeader))
        {
            return false;
        }

        // Same skip rule as the scanner's outer loop (see BlfBlockHeader.TryGetSkipDistance): the next object starts at
        // or
        // after offset + max(max(16, object_length), header_size); the alignment zeros are found by the magic search.
        long skip = Math.Max(
            Math.Max((long)BlfConstants.BlockHeaderSize, currentHeader.ObjectLength),
            currentHeader.HeaderSize);
        long searchFrom = currentContainerOffset + skip;

        // Walk the file-level objects until a LOG_CONTAINER shows up. Windows of 4 MiB overlap by 3 bytes so a "LOBJ"
        // magic cut by a window edge is still found; every candidate is validated as a header before it is trusted,
        // because
        // the bytes "LOBJ" can also occur inside compressed payload.
        while (searchFrom + 4 <= fileSize)
        {
            int chunkSize = (int)Math.Min(_ScanForMagicChunkSize, fileSize - searchFrom);
            ReadOnlySpan<byte> chunk = _Backend.GetSpan(searchFrom, chunkSize);
            int found = chunk.IndexOf(BlfConstants.ObjectMagicBytes);
            if (found < 0)
            {
                searchFrom += Math.Max(1, chunkSize - 3);
                continue;
            }

            long pos = searchFrom + found;
            if (pos + BlfConstants.BlockHeaderSize > fileSize)
            {
                return false;
            }

            ReadOnlySpan<byte> nextHeader = _Backend.GetSpan(pos, BlfConstants.BlockHeaderSize);
            if (!BlfBlockHeader.TryParse(nextHeader, out BlfBlockHeader block)
                || block.Signature != BlfConstants.ObjectMagic)
            {
                searchFrom = pos + 1;
                continue;
            }

            if (block.ObjectType == BlfConstants.ObjTypeLogContainer)
            {
                nextOffset = pos;
                return true;
            }

            long objSkip = Math.Max(
                Math.Max((long)BlfConstants.BlockHeaderSize, block.ObjectLength),
                block.HeaderSize);
            if (objSkip > _Options.MaxObjectSize)
            {
                searchFrom = pos + 1;
                continue;
            }

            searchFrom = pos + objSkip;
        }

        return false;
    }

    /// <summary>4 MiB window with 3-byte overlap when locating the next file-level LOBJ.</summary>
    private const int _ScanForMagicChunkSize = 4 * 1024 * 1024;

    /// <summary>
    /// Reads the raw compressed payload from the backend for the container block at
    /// <paramref name="containerFileOffset"/> and returns the parse results needed to
    /// decompress it. All backend I/O and header parsing is done here; no decompression
    /// is performed.
    /// </summary>
    /// <remarks>
    /// Both callers read through <see cref="BlfDataBackend.GetSpan"/> without copying the compressed bytes: the
    /// sequential caller runs on the NextFrame thread, the random-access caller inside a
    /// <see cref="_Gate"/> section, and <see cref="Dispose"/> closes the gate before it unmaps.
    /// The returned span is only valid within that scope.
    /// </remarks>
    private bool _TryReadContainerPayload(
        long containerFileOffset,
        out ReadOnlySpan<byte> payloadData,
        out ushort compressionMethod,
        out uint uncompressedSize,
        out FrameReadErrorKind errorKind,
        out string? errorMessage)
    {
        payloadData = ReadOnlySpan<byte>.Empty;
        compressionMethod = 0;
        uncompressedSize = 0;

        // The offset comes from the frame index, which holds only containers the scanner already validated (signature
        // and
        // skip distance). The checks below re-validate the bounds anyway because a file that changed after the scan
        // (caught
        // by the capture file guard, but not atomically) must end in an error result, never in a read past the mapping.
        if (containerFileOffset >= _Backend.FileSize)
        {
            errorKind = FrameReadErrorKind.CorruptedBlock;
            errorMessage = Invariant($"Container offset {containerFileOffset} exceeds file size {_Backend.FileSize}.");
            return false;
        }

        int headerFetch = (int)Math.Min(BlfConstants.BlockHeaderSize, _Backend.FileSize - containerFileOffset);
        ReadOnlySpan<byte> blockData = _Backend.GetSpan(containerFileOffset, headerFetch);
        if (!BlfBlockHeader.TryParse(blockData, out BlfBlockHeader blockHeader))
        {
            errorKind = FrameReadErrorKind.MalformedHeader;
            errorMessage = Invariant($"Failed to parse container block header at offset {containerFileOffset}.");
            return false;
        }

        ushort headerSize = blockHeader.HeaderSize;
        uint objectLength = blockHeader.ObjectLength;
        long totalSizeLong = Math.Max(Math.Max((long)BlfConstants.BlockHeaderSize, objectLength), headerSize);
        if (totalSizeLong > int.MaxValue)
        {
            errorKind = FrameReadErrorKind.MalformedHeader;
            errorMessage = Invariant($"Container at offset {containerFileOffset} claims size {totalSizeLong} which exceeds the addressable span range.");
            return false;
        }

        if (totalSizeLong > _Options.MaxObjectSize)
        {
            errorKind = FrameReadErrorKind.MalformedHeader;
            errorMessage = Invariant($"Container at offset {containerFileOffset} claims size {totalSizeLong} ")
                + Invariant($"which exceeds the {_Options.MaxObjectSize} byte block-read cap.");
            return false;
        }

        int totalSize = (int)totalSizeLong;
        if (containerFileOffset + totalSize > _Backend.FileSize)
        {
            errorKind = FrameReadErrorKind.CorruptedBlock;
            errorMessage = Invariant($"Container at offset {containerFileOffset} with size {totalSize} exceeds file size {_Backend.FileSize}.");
            return false;
        }

        ReadOnlySpan<byte> fullObjectData = _Backend.GetSpan(containerFileOffset, totalSize);
        if (fullObjectData.Length < totalSize)
        {
            errorKind = FrameReadErrorKind.CorruptedBlock;
            errorMessage = Invariant($"Container at offset {containerFileOffset} with size {totalSize} could not be read.");
            return false;
        }

        int containerHeaderOffset = Math.Max((int)headerSize, BlfConstants.BlockHeaderSize);
        int containerPayloadOffset = containerHeaderOffset + BlfConstants.ContainerHeaderSize;
        if (containerHeaderOffset + BlfConstants.ContainerHeaderSize > fullObjectData.Length)
        {
            errorKind = FrameReadErrorKind.MalformedHeader;
            errorMessage = Invariant($"Invalid container header offset {containerHeaderOffset} at file offset {containerFileOffset}.");
            return false;
        }

        if (!BlfContainerHeader.TryParse(fullObjectData[containerHeaderOffset..],
            out BlfContainerHeader containerHeader))
        {
            errorKind = FrameReadErrorKind.MalformedHeader;
            errorMessage = Invariant($"Failed to parse container header at offset {containerFileOffset}.");
            return false;
        }

        if (fullObjectData.Length < containerPayloadOffset)
        {
            errorKind = FrameReadErrorKind.CorruptedBlock;
            errorMessage = Invariant($"Container at offset {containerFileOffset} has no payload data.");
            return false;
        }

        if (fullObjectData.Length == containerPayloadOffset && containerHeader.UncompressedSize > 0)
        {
            errorKind = FrameReadErrorKind.CorruptedBlock;
            errorMessage = Invariant($"Container at offset {containerFileOffset} has no payload data.");
            return false;
        }

        payloadData = fullObjectData.Length > containerPayloadOffset
            ? fullObjectData[containerPayloadOffset..]
            : ReadOnlySpan<byte>.Empty;
        compressionMethod = containerHeader.CompressionMethod;
        uncompressedSize = containerHeader.UncompressedSize;
        errorKind = FrameReadErrorKind.Other;
        errorMessage = null;
        return true;
    }

    /// <summary>
    /// Handles a skipped frame by updating statistics and raising the event.
    /// In strict mode, sets the abort flag so subsequent NextFrame calls return null.
    /// </summary>
    private void _HandleSkip(FrameReadErrorEventArgs error)
    {
        _SkippedFrameCount.Increment();
        _ErrorCount.Increment();

        // Always signal the error so subscribers can log the first offending block
        // regardless of the tolerance mode. In strict mode the source additionally
        // sets _Aborted so the next NextFrame() call returns null.
        FrameSkipped?.Invoke(this, error);

        if (ErrorTolerance == ErrorToleranceMode.Strict)
        {
            _Aborted = true;
        }
    }

    /// <summary>
    /// Gets or registers a frame interface for the given object type and channel.
    /// Uses discovered channel names from AppText when available.
    /// Thread-safe: a hit reads the immutable snapshot without a lock; a miss registers under the lock and publishes a
    /// new snapshot.
    /// </summary>
    /// <param name="objectType">BLF object type.</param>
    /// <param name="channel">BLF channel index.</param>
    /// <param name="registry">
    /// Caller-supplied registry snapshot. Must be the value obtained via
    /// <c>Volatile.Read</c> immediately before the call so we
    /// never re-read <c>_Registry</c> inside the lock (TOCTOU race with
    /// <see cref="Dispose"/> nulling <c>_Registry</c>).
    /// </param>
    /// <param name="hardwareChannel">
    /// Ethernet hardware channel. Null when the object did not mark one as valid.
    /// A present value, including 0, is stored on <see cref="BlfInterfacePropertyKeys.HardwareChannel"/>
    /// and keeps that interface separate from the same logical channel without a hardware channel.
    /// </param>
    private FrameInterfaceId _GetOrRegisterInterface(
        uint objectType, ushort channel, FrameInterfaceRegistry registry, ushort? hardwareChannel)
    {
        bool hasHardwareChannel = hardwareChannel.HasValue;
        ushort hardwareChannelValue = hardwareChannel ?? 0;
        (uint ObjectType, ushort Channel, bool HasHardwareChannel, ushort HardwareChannel) key =
            (objectType, channel, hasHardwareChannel, hardwareChannelValue);

        // Lock-free hit on the published snapshot (never mutated after publication).
        if (_InterfaceSnapshot.TryGetValue(key, out FrameInterfaceId knownId))
        {
            return knownId;
        }

        lock (_InterfaceLock)
        {
            if (_InterfaceMap.TryGetValue(key, out FrameInterfaceId existingId))
            {
                return existingId;
            }

            // Naming and properties are shared with BlfStreamSource, so both readers register identical interfaces.
            string interfaceName = BlfInterfaceNaming.InterfaceName(objectType, channel, _CurrentChannelNames);
            FrameInterfaceId id = registry.Register(
                _SourceId,
                interfaceName,
                null,
                BlfFrameDispatcher.LinkTypeForObject(objectType),
                BlfInterfaceNaming.BuildProperties(objectType, channel, hardwareChannel));
            _InterfaceMap[key] = id;

            // Publish a fresh copy with one volatile write; readers of the previous snapshot are unaffected.
            _InterfaceSnapshot = new(_InterfaceMap);
            return id;
        }
    }

    #endregion
}
