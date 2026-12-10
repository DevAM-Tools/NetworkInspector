// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core;

public sealed partial class Packet
{
    #region Buffers and effect layer keys

    /// <summary>
    /// Table of the additional buffers (reassembled or decoded bytes), allocated on the first bound buffer. Entries
    /// [0, <see cref="_AdditionalBufferCount"/>) are valid; written by one thread until <see cref="Seal"/>, frozen
    /// afterwards.
    /// </summary>
    private ReadOnlyMemory<byte>[]? _AdditionalBuffers;

    /// <summary>Number of stored additional buffers, at most 255 (the effect-layer key packs the index in 8
    /// bits).</summary>
    private int _AdditionalBufferCount;

    /// <summary>
    /// Sum of the lengths of the additional buffers (see <see cref="AdditionalBufferBytes"/>). One counter and no
    /// owner: the
    /// packet does not know which protocol bound what, a protocol applies its own per-packet total against this sum.
    /// Perf: one
    /// add per bound buffer, nothing per packet that binds nothing. Single writer until Seal, like the buffer table.
    /// </summary>
    private ulong _AdditionalBufferBytes;

    /// <summary>
    /// Stores one additional data buffer (e.g., reassembled data) and adds its length to
    /// <see cref="AdditionalBufferBytes"/>.
    /// The only place that stores a buffer; <see cref="TryBindBuffer"/> is its only caller and has checked Seal and the
    /// table
    /// size. Not thread-safe: one writer until Seal.
    /// </summary>
    /// <param name="buffer">The bytes to store; kept by reference, not copied, so they must outlive the packet.</param>
    private void _StoreBuffer(ReadOnlyMemory<byte> buffer)
    {
        // The table is allocated lazily on the first bound buffer (packets without reassembly never pay for it) and
        // grows
        // by doubling from a small start.
        if (_AdditionalBuffers is null)
        {
            _AdditionalBuffers = new ReadOnlyMemory<byte>[2];
        }
        else if (_AdditionalBufferCount >= _AdditionalBuffers.Length)
        {
            Array.Resize(ref _AdditionalBuffers, _AdditionalBuffers.Length * 2);
        }
        _AdditionalBuffers[_AdditionalBufferCount] = buffer;
        _AdditionalBufferCount++;

        // Invariant: _AdditionalBufferBytes is the sum of the stored lengths. No overflow check: at most 255 buffers of
        // at most
        // int.MaxValue bytes each stay far below ulong.MaxValue.
        _AdditionalBufferBytes += (ulong)buffer.Length;
    }

    /// <summary>
    /// Sum of the lengths of all additional buffers stored so far, whichever protocol stored them; 0 for a packet
    /// without
    /// additional buffers and again 0 after the packet is recycled. A protocol that derives bytes from untrusted input
    /// reads it
    /// to apply its own per-packet total (see <see cref="TryBindBuffer"/>).
    /// </summary>
    /// <remarks>Thread-safety follows the packet parse contract: one writer until <see cref="Seal"/>; reading is
    /// cheap.</remarks>
    internal ulong AdditionalBufferBytes => _AdditionalBufferBytes;

    /// <summary>
    /// Stores <paramref name="buffer"/> as an additional packet buffer and returns that stored slice, or names why it
    /// could not.
    /// Nested <see cref="IProtocol.Parse"/> calls must use the returned slice so <see cref="TryGetEffectLayerKey"/> can
    /// identify the layer.
    /// </summary>
    /// <param name="buffer">Reassembled, decoded, or otherwise owned bytes that outlive this parse (not a pooled or
    /// stack buffer).</param>
    /// <param name="bound">
    /// The stored slice (the same memory as <paramref name="buffer"/>, no copy), suitable as the <c>data</c> argument
    /// of a nested
    /// parse; empty when the method returns <see langword="false"/>.
    /// </param>
    /// <param name="failure">
    /// <see cref="BufferBindFailure.Sealed"/> after <see cref="Seal"/>, <see cref="BufferBindFailure.TableFull"/> when
    /// 255
    /// buffers are stored, else <see cref="BufferBindFailure.None"/>.
    /// </param>
    /// <returns><see langword="true"/> when the buffer was stored; a refused bind changes nothing.</returns>
    /// <remarks>
    /// <para><b>What the packet decides.</b> Only whether a slot is free. The cap of 255 is a constant, not a setting:
    /// the
    /// effect-layer key packs the buffer index in bits 63–56 (index 0 is the frame, 1..255 are additional). The packet
    /// knows no
    /// protocol and has no byte limit; a protocol that derives bytes from untrusted input applies its own per-packet
    /// total by
    /// reading <see cref="AdditionalBufferBytes"/> before it binds (the bytes of every protocol are counted
    /// together).</para>
    /// <para><b>Replay.</b> A reparse of the same packet binds the same bytes in the same order on the new packet
    /// (recycle clears
    /// the table and the byte counter), so buffer indices and layer keys repeat. An empty buffer is stored like any
    /// other, so
    /// the indices of later buffers do not shift.</para>
    /// <para>Thread-safety follows the packet parse contract: one writer until <see cref="Seal"/>. Cost: one array
    /// store; the
    /// table is allocated on the first bound buffer of a packet object and reused when the packet is recycled.</para>
    /// </remarks>
    /// <seealso cref="AdditionalBufferBytes"/>
    /// <seealso cref="BufferBindFailure"/>
    internal bool TryBindBuffer(ReadOnlyMemory<byte> buffer, out ReadOnlyMemory<byte> bound,
        out BufferBindFailure failure)
    {
        bound = ReadOnlyMemory<byte>.Empty;

        // Sealed first: after Seal the table is frozen whatever it holds.
        if (_Finalized != 0)
        {
            failure = BufferBindFailure.Sealed;
            return false;
        }

        // Effect-layer keys pack the buffer index in 8 bits (0 = frame, 1..255 = additional).
        if (_AdditionalBufferCount >= 255)
        {
            failure = BufferBindFailure.TableFull;
            return false;
        }

        _StoreBuffer(buffer);
        bound = buffer;
        failure = BufferBindFailure.None;
        return true;
    }

    /// <summary>
    /// Gets a buffer by index. 0 = frame data, 1+ = additional buffers.
    /// Negative indexes and indexes at or beyond <see cref="BufferCount"/> return <see langword="null"/>.
    /// </summary>
    /// <param name="index">0 for the frame data, 1 to <c>BufferCount - 1</c> for the additional buffers in bind
    /// order.</param>
    /// <returns>The buffer (no copy), or <see langword="null"/> when <paramref name="index"/> is out of
    /// range.</returns>
    public ReadOnlyMemory<byte>? Buffer(int index)
    {
        if (index < 0)
        {
            return null;
        }
        if (index == 0)
        {
            return Frame.Data;
        }
        int additional = index - 1;
        if (_AdditionalBuffers is not null
            && (uint)additional < (uint)_AdditionalBufferCount)
        {
            return _AdditionalBuffers[additional];
        }
        return null;
    }

    /// <summary>Total buffer count (1 for frame + additional).</summary>
    public int BufferCount => 1 + _AdditionalBufferCount;

    /// <summary>
    /// Packs the location of <paramref name="data"/> inside this packet's frame or additional
    /// buffers into an effect-store layer key (buffer index in bits 63–56, byte offset in bits 55–0).
    /// <para>
    /// <paramref name="data"/> must be a slice of <see cref="Frame.Data"/> or of a memory previously
    /// passed to <see cref="TryBindBuffer"/> — the <c>data</c> argument of
    /// <see cref="IProtocol.Parse"/>, not a heap copy.
    /// Buffers are scanned from index 0 (the frame) upward; the first match wins.
    /// A slice of <see cref="Frame.Data"/> that was also passed to
    /// <see cref="TryBindBuffer"/> therefore packs as the frame, not as that additional buffer.
    /// Nested parsers of reassembled bytes must see a memory that is not a frame slice
    /// (pass an owned copy into <see cref="TryBindBuffer"/>).
    /// A zero-length slice of a packet buffer is
    /// valid and packs that cursor; <see cref="ReadOnlyMemory{T}.Empty"/> is not a packet slice.
    /// Location is resolved from the shared array segment or memory manager of the two memories
    /// (no pointer arithmetic).
    /// </para>
    /// <para>
    /// Thread-safety follows the packet parse contract: one writer until Seal; reparse uses the same
    /// frame bytes and the same additional buffers the first parse recorded.
    /// Miss (not a packet slice) or packed-key overflow returns <see langword="false"/>.
    /// </para>
    /// </summary>
    /// <param name="data">Slice of a packet buffer, typically the <c>data</c> argument of Parse.</param>
    /// <param name="key">Packed layer key on success; 0 on miss.</param>
    /// <returns><see langword="true"/> when <paramref name="data"/> is a packable packet slice.</returns>
    internal bool TryGetEffectLayerKey(ReadOnlyMemory<byte> data, out ulong key)
    {
        int bufferCount = BufferCount;
        for (int i = 0; i < bufferCount; i++)
        {
            ReadOnlyMemory<byte>? buffer = Buffer(i);
            if (buffer is null)
            {
                continue;
            }

            if (_TryGetSliceOffset(buffer.Value, data, out int offset)
                && (uint)i <= 0xFFu
                && offset >= 0)
            {
                key = ((ulong)(uint)i << 56) | (uint)offset;
                return true;
            }
        }

        key = 0;
        return false;
    }

    /// <summary>
    /// Finds the byte offset of <paramref name="slice"/> inside <paramref name="owner"/> when both views cover the same
    /// backing store. <see cref="ReadOnlyMemory{T}"/> exposes no address, so identity is established through the shared
    /// array segment or the shared memory manager instead of pointer arithmetic. Bounds are compared in
    /// <see cref="long"/> so offset plus length cannot overflow.
    /// </summary>
    /// <param name="owner">A packet buffer.</param>
    /// <param name="slice">The memory to locate.</param>
    /// <param name="offset">Byte offset of <paramref name="slice"/> inside <paramref name="owner"/> on success; 0 on a
    /// miss.</param>
    /// <returns><see langword="true"/> when <paramref name="slice"/> lies completely inside
    /// <paramref name="owner"/>.</returns>
    private static bool _TryGetSliceOffset(ReadOnlyMemory<byte> owner, ReadOnlyMemory<byte> slice, out int offset)
    {
        if (slice.Length > owner.Length)
        {
            offset = 0;
            return false;
        }

        if (MemoryMarshal.TryGetArray(owner, out ArraySegment<byte> ownerSeg)
            && MemoryMarshal.TryGetArray(slice, out ArraySegment<byte> sliceSeg)
            && ReferenceEquals(ownerSeg.Array, sliceSeg.Array)
            && sliceSeg.Offset >= ownerSeg.Offset
            && (long)sliceSeg.Offset + sliceSeg.Count <= (long)ownerSeg.Offset + ownerSeg.Count)
        {
            offset = sliceSeg.Offset - ownerSeg.Offset;
            return true;
        }

        if (MemoryMarshal.TryGetMemoryManager(owner, out MemoryManager<byte>? ownerMgr, out int ownerStart,
            out int ownerLength)
            && MemoryMarshal.TryGetMemoryManager(slice, out MemoryManager<byte>? sliceMgr, out int sliceStart,
                out int sliceLength)
            && ReferenceEquals(ownerMgr, sliceMgr)
            && sliceStart >= ownerStart
            && (long)sliceStart + sliceLength <= (long)ownerStart + ownerLength)
        {
            offset = sliceStart - ownerStart;
            return true;
        }

        offset = 0;
        return false;
    }

    #endregion
}
