// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Multi-PDU AUTOSAR PDU-Transport application layer: emits a sequence of
/// <c>[PDU ID][Length][Payload]</c> tuples back-to-back inside one UDP
/// datagram per the AUTOSAR PDU-Router concatenation convention.
/// </summary>
/// <remarks>
/// <para>Capabilities:</para>
/// <list type="bullet">
///   <item><see cref="IPayloadLayer"/> — terminal carrier; the slot
///   payloads are supplied at construction, so no further inner layer is
///   composed in the FrameBuilder stack.</item>
///   <item><see cref="IStatelessLayer"/> — no per-frame mutable state.</item>
///   <item><see cref="IPseudoHeaderIndependent"/> — needs no transport pseudo
///   header.</item>
/// </list>
/// <para>
/// Lengths are written verbatim during <see cref="WriteHeader"/>; no
/// <see cref="FixPhase.Length"/> patch is required because the layer knows
/// each slot's payload size up front.
/// </para>
/// <para>Thread safety: immutable struct after construction; the underlying
/// payload memory must remain valid until the surrounding frame has been
/// emitted.</para>
/// </remarks>
public readonly struct PduTransportMultiLayer : IFixPhaseParticipant, IStatelessLayer, IPayloadLayer,
    IPseudoHeaderIndependent
{
    #region Slot configuration

    /// <summary>Size of the on-the-wire ID field in bytes.</summary>
    public byte IdSize { get; }

    /// <summary>Size of the on-the-wire Length field in bytes.</summary>
    public byte LengthSize { get; }

    /// <inheritdoc />
    public int HeaderSize { get; }

    /// <summary>
    /// Validated defensive copy of the slots in wire order; <see langword="null"/> only in
    /// <c>default(PduTransportMultiLayer)</c>.
    /// </summary>
    private readonly PduTransportSlot[] _Slots;

    /// <summary>Stores the validated field widths and slots; reached only through <see cref="Create"/>.</summary>
    /// <param name="idSize">ID field width in bytes (1, 2 or 4).</param>
    /// <param name="lengthSize">Length field width in bytes (1, 2 or 4).</param>
    /// <param name="slots">Validated defensive copy of the slots; owned by the layer from now on.</param>
    /// <param name="totalSize">Sum of every slot's ID, Length and payload bytes; checked against overflow.</param>
    private PduTransportMultiLayer(byte idSize, byte lengthSize, PduTransportSlot[] slots, int totalSize)
    {
        IdSize = idSize;
        LengthSize = lengthSize;
        _Slots = slots;
        HeaderSize = totalSize;
    }

    /// <summary>
    /// Creates a multi-PDU layer with one or more concatenated slots.
    /// </summary>
    /// <param name="config">Configuration with ID/Length field sizes (validated at config-construction time).</param>
    /// <param name="slots">Slots in wire order; at least one is required.</param>
    /// <returns>The layer; its <see cref="HeaderSize"/> is the sum of all slot headers and payloads.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="config"/> or <paramref name="slots"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="slots"/> is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when any slot's PDU ID cannot fit into the configured
    /// <see cref="PduTransportConfigFb.IdFieldSize"/> or its payload size cannot fit into the configured
    /// <see cref="PduTransportConfigFb.LengthFieldSize"/>.
    /// </exception>
    /// <exception cref="OverflowException">
    /// The total size of all slots exceeds <see cref="int.MaxValue"/> bytes.
    /// </exception>
    public static PduTransportMultiLayer Create(PduTransportConfigFb config, params PduTransportSlot[] slots)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(slots);
        if (slots.Length == 0)
        {
            throw new ArgumentException("PDU-Transport multi-layer needs at least one slot.", nameof(slots));
        }

        // Defensive copy first: the FrameSequence may emit the same stack repeatedly, and a
        // caller-mutated `params` array would otherwise drift.  Validating the copy (not the caller's
        // array) keeps the checked values and the emitted values the same.
        PduTransportSlot[] copy = new PduTransportSlot[slots.Length];
        Array.Copy(slots, copy, slots.Length);

        // Each id and length must fit its field: a truncated field desynchronizes every following PDU.
        // The total is checked because many large slots would otherwise wrap HeaderSize negative.
        byte idSize = config.IdFieldSize;
        byte lengthSize = config.LengthFieldSize;
        ulong maxId = PduTransportLayer.MaxValueForFieldWidth(idSize);
        ulong maxLen = PduTransportLayer.MaxValueForFieldWidth(lengthSize);
        int total = 0;
        for (int i = 0; i < copy.Length; i++)
        {
            if (copy[i].PduId > maxId)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(slots), copy[i].PduId, Invariant($"Slot {i} PDU ID exceeds {idSize}-byte width."));
            }

            int payloadLen = copy[i].Payload.Length;
            if ((ulong)payloadLen > maxLen)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(slots),
                    payloadLen,
                    Invariant($"Slot {i} (PDU ID 0x{copy[i].PduId:X}) payload of {payloadLen} bytes")
                        + Invariant($" exceeds the {lengthSize}-byte Length field range (max {maxLen})."));
            }

            total = checked(total + idSize + lengthSize + payloadLen);
        }

        return new PduTransportMultiLayer(idSize, lengthSize, copy, total);
    }

    /// <summary>The number of slots this layer encodes.</summary>
    public int SlotCount
    {
        get
        {
            if (_Slots is null)
            {
                return 0;
            }

            return _Slots.Length;
        }
    }

    /// <summary>Returns the PDU ID of the slot at <paramref name="index"/>.</summary>
    /// <param name="index">Zero-based slot index in wire order, below <see cref="SlotCount"/>.</param>
    /// <returns>The PDU identifier the slot writes.</returns>
    /// <exception cref="IndexOutOfRangeException"><paramref name="index"/> is negative or not below
    /// <see cref="SlotCount"/>.</exception>
    /// <exception cref="NullReferenceException">The layer is <c>default(PduTransportMultiLayer)</c> and has no
    /// slots.</exception>
    public uint GetSlotPduId(int index) => _Slots[index].PduId;

    #endregion

    #region Layer contract

    /// <inheritdoc />
    /// <remarks>
    /// Writes nothing for <c>default(PduTransportMultiLayer)</c> (no slots); <see cref="ApplyPostFix"/> then
    /// fails the build with <see cref="BuildStatus.InvalidLayerState"/>.
    /// </remarks>
    public void WriteHeader(scoped Span<byte> dst)
    {
        // default(PduTransportMultiLayer) bypasses Create and has no slot array; a build never throws,
        // so the write is skipped here and the build status reports the invalid layer.
        PduTransportSlot[] slots = _Slots;
        if (slots is null)
        {
            return;
        }

        byte idSize = IdSize;
        byte lengthSize = LengthSize;
        int offset = 0;

        for (int i = 0; i < slots.Length; i++)
        {
            PduTransportSlot slot = slots[i];
            int payloadLen = slot.Payload.Length;

            PduTransportEncoding.WriteBigEndian(dst.Slice(offset, idSize), slot.PduId, idSize);
            offset += idSize;

            PduTransportEncoding.WriteBigEndian(dst.Slice(offset, lengthSize), (uint)payloadLen, lengthSize);
            offset += lengthSize;

            slot.Payload.Span.CopyTo(dst.Slice(offset, payloadLen));
            offset += payloadLen;
        }
    }

    /// <summary>Returns the phases in which <see cref="ApplyPostFix"/> acts
    /// (<see cref="IFixPhaseParticipant"/>).</summary>
    /// <returns>Every phase in which <see cref="ApplyPostFix"/> writes a frame byte or a context member.</returns>
    /// <remarks>Sync: <see cref="ApplyPostFix"/> (a phase it starts acting in joins this set).</remarks>
    FixPhaseMask IFixPhaseParticipant.FixPhases() => FixPhaseMask.Length;

    /// <inheritdoc />
    /// <remarks>
    /// Lengths are written verbatim in <see cref="WriteHeader"/>.  The only work is in
    /// <see cref="FixPhase.Length"/>: <c>default(PduTransportMultiLayer)</c> (no slots) sets
    /// <see cref="BuildStatus.InvalidLayerState"/>.
    /// Sync: <see cref="IFixPhaseParticipant.FixPhases"/> (lists every phase this method acts in).
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ApplyPostFix(FixPhase phase, scoped Span<byte> frame, int myOffset, int myLength,
        scoped ref PostFixContext ctx)
    {
        if (phase == FixPhase.Length && _Slots is null)
        {
            ctx.Status = BuildStatus.InvalidLayerState;
        }
    }

    #endregion
}
