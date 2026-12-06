// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core;

/// <summary>
/// Hands out frame buffers as slices of fixed-size slabs, so a sequential read allocates one array per slab
/// instead of one array per frame. Built on <see cref="SlabAllocator{T}"/> with frame policy on top: automatic rollover
/// to a fresh slab, a private array for big frames, and uninitialised backing memory because every frame byte is
/// written
/// before the frame is published.
/// </summary>
/// <remarks>
/// <para>
/// <b>Lifetime model:</b> GC regions (see <see cref="SlabAllocator{T}"/>): frames are handed to consumers that keep
/// them
/// for unrelated periods, so a slab can only die with its last frame. This type adds frame policy (rollover, bypass) on
/// top of that one implementation; it is not a second allocator. The exporter batch arena (<c>BatchByteArena</c>)
/// cannot
/// be used here because it resets all payloads at once.
/// </para>
/// <para>
/// <b>Retention:</b> a slab stays alive while any frame references it. A consumer that holds one frame keeps at most
/// one slab (<see cref="SlabSize"/> bytes) alive; frames above a quarter of the slab get their own array so a single
/// jumbo frame neither wastes most of a slab nor pins it.
/// </para>
/// <para>
/// <b>Thread-safety:</b> not thread-safe. One instance per sequential reader; it is only used on the thread that
/// calls <c>NextFrame</c>. Random access (<c>FrameById</c>) never uses it.
/// </para>
/// </remarks>
/// <seealso cref="SlabAllocator{T}"/>
public sealed class FrameSlabAllocator
{
    #region Constants

    /// <summary>Smallest slab size the options accept (1 KiB).</summary>
    public const int MinSlabSize = 1024;

    /// <summary>
    /// Largest slab size the options accept (16 MiB): bounds what one held frame can keep alive. The slab size is
    /// chosen by
    /// the code that opens a source (a <c>FrameSlabSize</c> option, default 0 = off), never read from a file, so the
    /// range only guards against a misconfigured option. Constant range, the chosen size is configurable; opt-in, so an
    /// untouched configuration pins no slab.
    /// </summary>
    public const int MaxSlabSize = 16 * 1024 * 1024;

    /// <summary>Frames longer than <c>SlabSize / BypassDivisor</c> bypass the slab.</summary>
    public const int BypassDivisor = 4;

    #endregion

    #region Fields

    /// <summary>Current slab; replaced when the rest does not fit. Old slabs live on through their frames.</summary>
    private SlabAllocator<byte> _Slab;

    #endregion

    #region Constructors

    /// <summary>Creates an allocator with <paramref name="slabSize"/>-byte slabs.</summary>
    /// <param name="slabSize">Slab size in bytes, <see cref="MinSlabSize"/> to <see cref="MaxSlabSize"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="slabSize"/> is outside the accepted
    /// range.</exception>
    public FrameSlabAllocator(int slabSize)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(slabSize, MinSlabSize);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(slabSize, MaxSlabSize);
        SlabSize = slabSize;
        _Slab = new(slabSize, uninitialized: true);
    }

    #endregion

    #region Properties

    /// <summary>Slab size in bytes.</summary>
    public int SlabSize { get; }

    #endregion

    #region Public API

    /// <summary>
    /// Validates a <c>FrameSlabSize</c> option value: 0 (off) or <see cref="MinSlabSize"/> to
    /// <see cref="MaxSlabSize"/>.
    /// Called from source option setters.
    /// </summary>
    /// <param name="slabSize">Requested slab size in bytes, or <c>0</c> to disable slabs.</param>
    /// <param name="paramName">Caller parameter name for exception reporting.</param>
    /// <returns>The validated <paramref name="slabSize"/> value.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative, between 1 and 1023, or above 16
    /// MiB.</exception>
    public static int ValidateOption(int slabSize, [CallerArgumentExpression(nameof(slabSize))] string? paramName =
        null)
    {
        if (slabSize == 0)
        {
            return 0;
        }

        if (slabSize < MinSlabSize || slabSize > MaxSlabSize)
        {
            throw new ArgumentOutOfRangeException(
                paramName,
                slabSize,
                Invariant($"FrameSlabSize must be 0 (off) or between {MinSlabSize} and {MaxSlabSize} bytes."));
        }

        return slabSize;
    }

    /// <summary>Creates an allocator for an option value; <see langword="null"/> for 0 (per-frame arrays).</summary>
    /// <param name="slabSize">Validated slab size in bytes, or <c>0</c> to return <see langword="null"/>.</param>
    /// <returns>A new <see cref="FrameSlabAllocator"/> when <paramref name="slabSize"/> is non-zero; otherwise
    /// <see langword="null"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="slabSize"/> is non-zero and outside the accepted
    /// range.</exception>
    public static FrameSlabAllocator? CreateOrNull(int slabSize) => slabSize == 0
        ? null
        : new FrameSlabAllocator(slabSize);

    /// <summary>
    /// Returns a zero-filled writable region of <paramref name="length"/> bytes: a slab region when
    /// <paramref name="slabs"/> is set, otherwise a new array. For frame builders that do not write every byte
    /// (reserved header bytes, padding), so they behave the same with and without slabs.
    /// </summary>
    /// <param name="slabs">Active slab allocator, or <see langword="null"/> to allocate a standalone zeroed
    /// array.</param>
    /// <param name="length">Required length in bytes.</param>
    /// <returns>A zero-filled writable <see cref="Memory{T}"/> of <paramref name="length"/> bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="length"/> is negative.</exception>
    public static Memory<byte> RentZeroed(FrameSlabAllocator? slabs, int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        if (slabs is null)
        {
            return new byte[length];
        }

        Memory<byte> region = slabs.Allocate(length);
        region.Span.Clear();
        return region;
    }

    /// <summary>
    /// Adapter for per-frame-array convenience overloads of frame parsers: returns the array behind
    /// <paramref name="frame"/> (built without slabs, so it covers the whole array) when <paramref name="parsed"/> is
    /// true.
    /// </summary>
    /// <param name="parsed">Whether frame parsing succeeded.</param>
    /// <param name="frame">Parsed frame bytes.</param>
    /// <param name="array">Resulting backing array (empty when <paramref name="parsed"/> is
    /// <see langword="false"/>).</param>
    /// <returns>The value of <paramref name="parsed"/>.</returns>
    public static bool ToArray(bool parsed, ReadOnlyMemory<byte> frame, out byte[] array)
    {
        if (!parsed)
        {
            array = [];
            return false;
        }

        array = MemoryMarshal.TryGetArray(frame, out ArraySegment<byte> segment)
            && segment.Offset == 0
            && segment.Count == segment.Array!.Length
            ? segment.Array
            : frame.ToArray();
        return true;
    }

    /// <summary>
    /// Returns a writable region of exactly <paramref name="length"/> bytes. The bytes are not initialised:
    /// the caller writes every byte before the region is published in a frame.
    /// </summary>
    /// <param name="length">Number of bytes to allocate.</param>
    /// <returns>A writable <see cref="Memory{T}"/> of <paramref name="length"/> bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="length"/> is negative.</exception>
    public Memory<byte> Allocate(int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        if (length == 0)
        {
            return Memory<byte>.Empty;
        }

        // Big frames get their own array: one jumbo frame must not evict the slab for all its neighbours.
        if (length > SlabSize / BypassDivisor)
        {
            return GC.AllocateUninitializedArray<byte>(length);
        }

        // Bump inside the current slab; on exhaustion start a fresh one. The old slab is not referenced by the
        // allocator any more, so it dies with its last frame. length <= SlabSize / 4 always fits a fresh slab.
        if (!_Slab.TryAllocate(length, out byte[] buffer, out int offset))
        {
            _Slab = new(SlabSize, uninitialized: true);
            _ = _Slab.TryAllocate(length, out buffer, out offset);
        }

        return buffer.AsMemory(offset, length);
    }

    #endregion
}
