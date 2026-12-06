// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Per-thread scratch storage used by the fragmentation path of the shared build
/// engine behind <see cref="FrameSequence{TStack,TTrailer,TInterceptor}"/> and
/// <see cref="StatefulFrameSequence{TStack,TTrailer,TInterceptor}"/>.
/// </summary>
/// <remarks>
/// <para>
/// The fragmentation path follows a "build-once, slice-many" strategy: the
/// full unfragmented frame is materialised once into the scratch buffer (so
/// every checksum and length is computed exactly once) and every emitted
/// fragment then copies a slice of that scratch into the caller's destination
/// buffer.  Both buffers are kept thread-static so the hot path never
/// allocates after the first call on a given thread.
/// </para>
/// <para>
/// Reentrancy: the build pipeline can re-enter itself via user-supplied
/// callbacks (most commonly <see cref="IFrameInterceptor.OnFrameComplete"/>
/// emitting a sibling frame from the same thread).  To prevent the inner
/// call from corrupting the outer call's cached headers,
/// <see cref="TryAcquire"/> reports an in-use flag; reentrant calls fall
/// back to a freshly-allocated non-pooled buffer pair.  Outer (top-level)
/// callers must pair <see cref="TryAcquire"/> with <see cref="Release"/>
/// when they finish their fragment loop so a subsequent top-level call on
/// the same thread reuses the pooled buffers.  The engine releases on the last
/// fragment, on every failure and on <c>Dispose</c> of the sequence, so a
/// caller that stops early must dispose the sequence.
/// </para>
/// <para>
/// Lease token: a sequence is a mutable <c>ref struct</c>, so a by-value copy
/// duplicates its claim on the pooled pair.  Each reservation therefore carries the
/// lease generation it was granted under; <see cref="Release"/> with the token of an
/// ended lease is a no-op, and <see cref="IsLeaseCurrent"/> tells a stale copy that
/// the pair it still references may already belong to a later build.  Without the
/// token, disposing a copy and then the original would free the pair twice, and the
/// second free would hand a buffer in use by a later build to the next one.
/// </para>
/// <para>
/// Thread safety: every accessor operates exclusively on the calling thread's
/// own arrays and lease state (<see cref="ThreadStaticAttribute"/>: nothing is
/// shared, so no synchronization is needed).  Callers must not retain the returned
/// references across thread boundaries; a sequence is a <c>ref struct</c> and cannot
/// leave its thread.
/// </para>
/// </remarks>
internal static class FrameSequenceScratch
{
    #region Per-thread pool state

    /// <summary>
    /// Largest pooled scratch buffer, in bytes, a thread keeps after its build ends;
    /// <see cref="Release"/> drops a larger one for the GC.
    /// </summary>
    /// <remarks>
    /// TUNE: 64 KiB holds every frame up to the largest IPv4 datagram rounded to a power of
    /// two, so ordinary fragmenting builds reuse the buffer without allocating, while a rare
    /// multi-megabyte build does not pin its large-object-heap buffer on the thread for the
    /// thread's lifetime.  Internal tuning, not a limit: it changes no result, only whether
    /// the next large build allocates.
    /// </remarks>
    internal const int MaxRetainedScratchBytes = 65_536;

    /// <summary>The calling thread's pooled frame scratch; <c>null</c> until first use and after a drop.</summary>
    [ThreadStatic]
    private static byte[]? _Buffer;

    /// <summary>The calling thread's pooled header-offset array.</summary>
    [ThreadStatic]
    private static int[]? _Offsets;

    /// <summary><c>true</c> while a top-level build on the calling thread holds the pooled pair.</summary>
    [ThreadStatic]
    private static bool _InUse;

    /// <summary>
    /// Generation of the calling thread's current (or next) lease.  Every effective
    /// <see cref="Release"/> advances it, so the token of an ended lease matches again only
    /// after the counter wraps (2^32 releases later).
    /// </summary>
    [ThreadStatic]
    private static uint _LeaseGeneration;

    #endregion

    #region Lease

    /// <summary>
    /// Attempts to reserve the per-thread scratch buffer pair.
    /// </summary>
    /// <param name="minimumBufferSize">Minimum byte buffer size required.</param>
    /// <param name="buffer">Receives a buffer of at least <paramref name="minimumBufferSize"/> bytes.</param>
    /// <param name="offsets">Receives an offsets array of <see cref="FrameLimits.MaxSupportedDepth"/> entries.</param>
    /// <param name="leaseToken">
    /// Receives the lease generation to pass to <see cref="Release"/> and
    /// <see cref="IsLeaseCurrent"/> when the method returns <c>true</c>; 0 otherwise.
    /// </param>
    /// <returns>
    /// <c>true</c> when the pooled thread-static arrays were rented (caller
    /// must invoke <see cref="Release"/> with <paramref name="leaseToken"/> when done).
    /// <c>false</c> when the call is reentrant; the returned arrays are freshly
    /// allocated and need no release.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="minimumBufferSize"/> is negative or greater than <see cref="Array.MaxLength"/>
    /// on the pooled path (see <see cref="ComputeRoundedCapacity"/>).
    /// </exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool TryAcquire(int minimumBufferSize, out byte[] buffer, out int[] offsets, out uint leaseToken)
    {
        if (_InUse)
        {
            buffer = new byte[Math.Max(minimumBufferSize, _DefaultInitialBytes)];
            offsets = new int[FrameLimits.MaxSupportedDepth];
            leaseToken = 0;
            return false;
        }
        // Rent before marking in use: a rejected size throws without leaving the
        // thread's reservation taken.
        buffer = GetBuffer(minimumBufferSize);
        offsets = GetOffsets();
        _InUse = true;
        leaseToken = _LeaseGeneration;
        return true;
    }

    /// <summary>
    /// Reports whether <paramref name="leaseToken"/> names the reservation that currently
    /// holds the calling thread's pooled pair.
    /// </summary>
    /// <param name="leaseToken">Token from <see cref="TryAcquire"/>.</param>
    /// <returns>
    /// <c>false</c> when that lease has ended (released by its holder or by a by-value copy
    /// of it); the pooled pair may then belong to a later build.
    /// </returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool IsLeaseCurrent(uint leaseToken) => _InUse && _LeaseGeneration == leaseToken;

    /// <summary>
    /// Releases the pooled thread-static reservation acquired via <see cref="TryAcquire"/>
    /// and drops a buffer that grew beyond <see cref="MaxRetainedScratchBytes"/>.
    /// </summary>
    /// <param name="leaseToken">Token from <see cref="TryAcquire"/>.</param>
    /// <remarks>
    /// The token of an ended lease is a no-op, so a second release through a copy of the
    /// owning sequence cannot free a pair that a later build has rented since.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Release(uint leaseToken)
    {
        if (!IsLeaseCurrent(leaseToken))
        {
            return;
        }

        _InUse = false;
        _LeaseGeneration = unchecked(_LeaseGeneration + 1);

        // Perf: keep the common buffer, drop an oversize one (see MaxRetainedScratchBytes).
        byte[]? buffer = _Buffer;
        if (buffer is not null && buffer.Length > MaxRetainedScratchBytes)
        {
            _Buffer = null;
        }
    }

    #endregion

    #region Buffer sizing

    /// <summary>
    /// Returns a per-thread <see cref="byte"/> buffer of at least
    /// <paramref name="minimumSize"/> bytes.  Grown geometrically so the
    /// amortised per-call cost is constant.
    /// </summary>
    /// <param name="minimumSize">Minimum required size in bytes; 0 to <see cref="Array.MaxLength"/>.</param>
    /// <returns>The calling thread's buffer, at least <paramref name="minimumSize"/> bytes long.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="minimumSize"/> is negative or greater than <see cref="Array.MaxLength"/>
    /// (see <see cref="ComputeRoundedCapacity"/>).
    /// </exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static byte[] GetBuffer(int minimumSize)
    {
        byte[]? buffer = _Buffer;
        if (buffer is null || buffer.Length < minimumSize)
        {
            // Round up to the next power of two so subsequent calls within the
            // same order of magnitude do not reallocate.
            buffer = new byte[ComputeRoundedCapacity(minimumSize)];
            _Buffer = buffer;
        }
        return buffer;
    }

    /// <summary>Smallest pooled buffer size in bytes; also the rounding start.</summary>
    /// <remarks>TUNE: a power of two small enough for any thread to keep; not a limit, it changes no result.</remarks>
    private const int _DefaultInitialBytes = 64;

    /// <summary>
    /// Rounds <paramref name="minimumSize"/> up to the capacity the pooled buffer grows to:
    /// the next power of two, at least <see cref="_DefaultInitialBytes"/>, and at most
    /// <see cref="Array.MaxLength"/>.
    /// </summary>
    /// <param name="minimumSize">Required size in bytes; 0 to <see cref="Array.MaxLength"/>.</param>
    /// <returns>A capacity of at least <paramref name="minimumSize"/> bytes that a byte array can have.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="minimumSize"/> is negative or greater than <see cref="Array.MaxLength"/>.
    /// </exception>
    /// <remarks>
    /// Invariant: never loops and never wraps.  A shift loop that doubles a signed
    /// <see cref="int"/> overflows to <see cref="int.MinValue"/> and then to 0 above 2^30 and
    /// spins forever (CWE-835); <see cref="BitOperations.RoundUpToPowerOf2(uint)"/> works in
    /// unsigned arithmetic, and a result above <see cref="Array.MaxLength"/> (2^31) is clamped,
    /// so the largest request still gets a buffer that holds it.  Thread safety: pure function.
    /// </remarks>
    internal static int ComputeRoundedCapacity(int minimumSize)
    {
        // Security: the engine passes the unfragmented frame length, checked against
        // Array.MaxLength before the call; reject anything else as a broken invariant
        // instead of sizing a buffer from a wrapped value.
        ArgumentOutOfRangeException.ThrowIfNegative(minimumSize);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(minimumSize, Array.MaxLength);

        if (minimumSize <= _DefaultInitialBytes)
        {
            return _DefaultInitialBytes;
        }

        uint pow2 = BitOperations.RoundUpToPowerOf2((uint)minimumSize);
        return pow2 > (uint)Array.MaxLength
            ? Array.MaxLength
            : (int)pow2;
    }

    /// <summary>
    /// Returns the per-thread offsets array (length =
    /// <see cref="FrameLimits.MaxSupportedDepth"/>).
    /// </summary>
    /// <returns>The calling thread's offsets array; allocated once per thread.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int[] GetOffsets()
    {
        int[]? offsets = _Offsets;
        if (offsets is null)
        {
            offsets = new int[FrameLimits.MaxSupportedDepth];
            _Offsets = offsets;
        }
        return offsets;
    }

    #endregion
}
