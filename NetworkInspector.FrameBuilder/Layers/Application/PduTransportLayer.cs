// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Single-PDU AUTOSAR PDU-Transport application layer for the
/// <see cref="FrameStack"/> API. Wire format per AUTOSAR
/// <c>SoAdSocketProtocolPduHeader</c>:
/// <code>
/// [PDU ID:   1, 2 or 4 bytes, big-endian]
/// [Length:   1, 2 or 4 bytes, big-endian]
/// [Payload:  N bytes — supplied by the next layer]
/// </code>
/// </summary>
/// <remarks>
/// <para>Capabilities:</para>
/// <list type="bullet">
///   <item><see cref="IInteriorLayer"/> — sub-layer (e.g.
///   <see cref="SignalMessageLayer"/>) chains beneath it.</item>
///   <item><see cref="IPayloadLayer"/> — needs no next-protocol field on its outer
///   UDP/TCP layer, so it composes onto any interior layer.</item>
///   <item><see cref="IStatelessLayer"/> — no per-frame mutable state.</item>
///   <item><see cref="IPseudoHeaderIndependent"/> — needs no transport pseudo
///   header.</item>
/// </list>
/// <para>Post-fix phases:</para>
/// <list type="bullet">
///   <item><see cref="FixPhase.Length"/> — patches the Length field with the
///   number of payload bytes following the header.</item>
/// </list>
/// <para>
/// Construction goes exclusively through the <see cref="Single"/> factory so
/// the caller hands in a <see cref="PduTransportConfigFb"/> that the test
/// bridge also writes into the parser settings and the tshark UAT profile;
/// thus all three sides agree on the ID/Length field sizes.
/// </para>
/// <para>For multi-PDU datagrams (concatenated PDUs with one
/// <c>[ID][Len][Payload]</c> tuple per slot) use
/// <see cref="PduTransportMultiLayer"/>.</para>
/// <para>Thread safety: immutable struct, safe for concurrent use.</para>
/// </remarks>
public readonly struct PduTransportLayer : IFixPhaseParticipant, IStatelessLayer, IInteriorLayer, IPayloadLayer,
    IPseudoHeaderIndependent
{
    #region Header configuration

    /// <summary>The PDU identifier this layer encodes.</summary>
    public uint PduId { get; }

    /// <summary>Size of the on-the-wire ID field in bytes.</summary>
    public byte IdSize { get; }

    /// <summary>Size of the on-the-wire Length field in bytes.</summary>
    public byte LengthSize { get; }

    /// <summary>
    /// Creates a single-PDU PDU-Transport header layer that emits one
    /// <c>[ID][Length]</c> tuple followed by the inner layer's payload.
    /// </summary>
    /// <param name="config">Configuration with ID/Length field sizes (validated at config-construction time).</param>
    /// <param name="pduId">
    /// PDU identifier, written big-endian into <see cref="PduTransportConfigFb.IdFieldSize"/> bytes; must fit
    /// that width (≤ 0xFF, 0xFFFF or 0xFFFFFFFF).
    /// </param>
    /// <returns>The layer; a build fails with <see cref="BuildStatus.InvalidLayerState"/> when the payload
    /// does not fit the configured Length field.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="config"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="pduId"/> does not fit the ID field width.
    /// </exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static PduTransportLayer Single(PduTransportConfigFb config, uint pduId)
    {
        ArgumentNullException.ThrowIfNull(config);
        return new PduTransportLayer(pduId, config.IdFieldSize, config.LengthFieldSize);
    }

    /// <summary>Stores the validated header fields; reached only through <see cref="Single"/>.</summary>
    /// <param name="pduId">PDU identifier; must fit <paramref name="idSize"/> bytes.</param>
    /// <param name="idSize">
    /// ID field width in bytes (1, 2 or 4; validated by <see cref="PduTransportConfigFb"/>).
    /// </param>
    /// <param name="lengthSize">
    /// Length field width in bytes (1, 2 or 4; validated by <see cref="PduTransportConfigFb"/>).
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="pduId"/> does not fit the ID field width.
    /// </exception>
    private PduTransportLayer(uint pduId, byte idSize, byte lengthSize)
    {
        // A wider id would lose its high bytes on the wire and desynchronize the decoder, so reject it.
        if (pduId > MaxValueForFieldWidth(idSize))
        {
            throw new ArgumentOutOfRangeException(
                nameof(pduId), pduId, Invariant($"PDU ID exceeds {idSize}-byte field capacity."));
        }

        PduId = pduId;
        IdSize = idSize;
        LengthSize = lengthSize;
    }

    /// <summary>
    /// Largest value a big-endian PDU-Transport ID or Length field of <paramref name="widthBytes"/> bytes holds.
    /// </summary>
    /// <param name="widthBytes">
    /// Field width in bytes: 1, 2 or 4 (the sizes <see cref="PduTransportConfigFb"/> accepts).
    /// </param>
    /// <returns>0xFF, 0xFFFF or 0xFFFFFFFF.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="widthBytes"/> is not 1, 2 or 4; unreachable through the public API, so a throw is a bug.
    /// </exception>
    /// <remarks>Sync: <see cref="PduTransportEncoding.WriteBigEndian"/> (same width set).</remarks>
    internal static ulong MaxValueForFieldWidth(byte widthBytes) => widthBytes switch
    {
        1 => 0xFFUL,
        2 => 0xFFFFUL,
        4 => 0xFFFF_FFFFUL,
        _ => throw new ArgumentOutOfRangeException(
            nameof(widthBytes), widthBytes, "Field width must be 1, 2 or 4 bytes."),
    };

    #endregion

    #region Layer contract

    /// <inheritdoc />
    public int HeaderSize
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => IdSize + LengthSize;
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteHeader(scoped Span<byte> dst)
    {
        PduTransportEncoding.WriteBigEndian(dst[..IdSize], PduId, IdSize);
        // Length stays zero; patched in FixPhase.Length once the inner layer's
        // contribution is known.
        dst.Slice(IdSize, LengthSize).Clear();
    }

    /// <summary>Returns the phases in which <see cref="ApplyPostFix"/> acts
    /// (<see cref="IFixPhaseParticipant"/>).</summary>
    /// <returns>Every phase in which <see cref="ApplyPostFix"/> writes a frame byte or a context member.</returns>
    /// <remarks>Sync: <see cref="ApplyPostFix"/> (a phase it starts acting in joins this set).</remarks>
    FixPhaseMask IFixPhaseParticipant.FixPhases() => FixPhaseMask.Length;

    /// <inheritdoc />
    /// <remarks>
    /// In <see cref="FixPhase.Length"/> sets <see cref="BuildStatus.InvalidLayerState"/> instead of writing when
    /// the layer is <c>default(PduTransportLayer)</c> (no ID field) or the payload does not fit the Length field.
    /// Sync: <see cref="IFixPhaseParticipant.FixPhases"/> (lists every phase this method acts in).
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ApplyPostFix(FixPhase phase, scoped Span<byte> frame, int myOffset, int myLength,
        scoped ref PostFixContext ctx)
    {
        if (phase != FixPhase.Length)
        {
            return;
        }

        // default(PduTransportLayer) bypasses Single and has a zero-width header; report it through the
        // build status, because a build never throws.
        if (IdSize == 0)
        {
            ctx.Status = BuildStatus.InvalidLayerState;
            return;
        }

        // myLength = ID + Length + payload; we want only the payload count.  A count the Length field
        // cannot hold would be truncated and desynchronize every following PDU, so the frame is refused.
        int payloadLength = myLength - HeaderSize;
        if (payloadLength < 0 || (ulong)payloadLength > MaxValueForFieldWidth(LengthSize))
        {
            ctx.Status = BuildStatus.InvalidLayerState;
            return;
        }

        PduTransportEncoding.WriteBigEndian(
            frame.Slice(myOffset + IdSize, LengthSize), (uint)payloadLength, LengthSize);
    }

    #endregion
}

#region Shared field encoding

/// <summary>
/// Shared big-endian writer used by <see cref="PduTransportLayer"/> and
/// <see cref="PduTransportMultiLayer"/>; centralises the 1/2/4-byte switch
/// so the two layers cannot drift apart.
/// </summary>
internal static class PduTransportEncoding
{
    /// <summary>
    /// Writes <paramref name="value"/> into the first <paramref name="size"/>
    /// bytes of <paramref name="dst"/> in big-endian order.
    /// </summary>
    /// <remarks>
    /// Only sizes 1, 2 and 4 are valid — the validation lives in
    /// <see cref="PduTransportConfigFb"/>'s constructor so callers cannot
    /// reach this method with an unsupported size.  Omitted validation: the
    /// callers guarantee that <paramref name="value"/> fits <paramref name="size"/>
    /// bytes (checked against <see cref="PduTransportLayer.MaxValueForFieldWidth"/>).
    /// Sync: <see cref="PduTransportLayer.MaxValueForFieldWidth"/> (same width set).
    /// </remarks>
    /// <param name="dst">Destination; at least <paramref name="size"/> bytes.</param>
    /// <param name="value">Value to write; fits <paramref name="size"/> bytes.</param>
    /// <param name="size">Field width in bytes: 1, 2 or 4.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void WriteBigEndian(scoped Span<byte> dst, uint value, byte size)
    {
        switch (size)
        {
            case 1:
                dst[0] = (byte)value;
                break;
            case 2:
                BinaryPrimitives.WriteUInt16BigEndian(dst, (ushort)value);
                break;
            case 4:
                BinaryPrimitives.WriteUInt32BigEndian(dst, value);
                break;
        }
    }
}

#endregion
