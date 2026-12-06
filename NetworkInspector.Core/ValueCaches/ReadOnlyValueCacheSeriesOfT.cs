// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core.ValueCaches;

/// <summary>
/// Zero-allocation read-only view over a <see cref="ValueCacheSeries{T}"/>.
/// <para>For the compatibility byte-array series, the array payloads are shared with other readers. Use
/// <see cref="IReadOnlyValueCache.TryGetBytes"/> for a read-only view of a byte row and copy it when mutable ownership
/// is needed.</para>
/// <para>
/// When the compile-time type is this struct, accessors can inline to the owner.
/// Consume it through generic methods constrained to <see cref="IReadOnlyValueCacheSeries{T}"/>
/// so the JIT does not box.
/// </para>
/// <para>
/// Warning: do not cast this struct to <see cref="IReadOnlyValueCacheSeries{T}"/>, store it in that
/// interface type, or pass it to a non-generic parameter of that type. Those conversions box.
/// Prefer this struct (or a generic constraint) at call sites.
/// </para>
/// <para>
/// Thread safety: the struct is immutable (one reference); every member forwards to the owning
/// <see cref="ValueCacheSeries{T}"/> and is as thread-safe as it is (single writer, any number of readers).
/// </para>
/// </summary>
/// <typeparam name="T">Payload type selected from the stack <see cref="FieldType"/>.</typeparam>
public readonly struct ReadOnlyValueCacheSeries<T> : IReadOnlyValueCacheSeries<T>
{
    /// <summary>The series this view reads. Non-null for any view made with the public constructor; a <c>default</c>
    /// view has none.</summary>
    private readonly ValueCacheSeries<T> _Owner;

    /// <summary>Creates a view over <paramref name="owner"/>.</summary>
    /// <param name="owner">The series to read; the view keeps a reference to it and never changes it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="owner"/> is <see langword="null"/>.</exception>
    public ReadOnlyValueCacheSeries(ValueCacheSeries<T> owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        _Owner = owner;
    }

    /// <inheritdoc/>
    public FieldId FieldId => _Owner.FieldId;

    /// <inheritdoc/>
    public int ChunkShift => _Owner.ChunkShift;

    /// <inheritdoc/>
    public FieldType FieldType => _Owner.FieldType;

    /// <inheritdoc/>
    public ValueCaptureMode CaptureMode => _Owner.CaptureMode;

    /// <inheritdoc/>
    public int Count => _Owner.Count;

    /// <inheritdoc/>
    public ValueCacheSeriesHandle<T> Handle => _Owner.Handle;

    /// <inheritdoc/>
    public bool PacketIdsMonotonic => _Owner.PacketIdsMonotonic;

    /// <inheritdoc/>
    public bool TimestampsMonotonic => _Owner.TimestampsMonotonic;

    /// <inheritdoc/>
    public ValueCacheRow<T> this[int index] => _Owner[index];

    /// <inheritdoc/>
    public int GetPacketId(int index) => _Owner.GetPacketId(index);

    /// <inheritdoc/>
    public long GetTimestamp(int index) => _Owner.GetTimestamp(index);

    /// <inheritdoc/>
    public bool TryGetPacketIdChunk(int chunkIndex, int observedCount, out ReadOnlySpan<int> span) =>
        _Owner.TryGetPacketIdChunk(chunkIndex, observedCount, out span);

    /// <inheritdoc/>
    public bool TryGetTimestampChunk(int chunkIndex, int observedCount, out ReadOnlySpan<long> span) =>
        _Owner.TryGetTimestampChunk(chunkIndex, observedCount, out span);

    /// <inheritdoc/>
    public ValueCacheSeriesHandle GetHandle() => Handle.Keys;

    /// <inheritdoc/>
    public T GetValue(int index) => _Owner.GetValue(index);

    /// <inheritdoc/>
    public bool TryGetValueChunk(int chunkIndex, int observedCount, out ReadOnlySpan<T> span) =>
        _Owner.TryGetValueChunk(chunkIndex, observedCount, out span);
}
