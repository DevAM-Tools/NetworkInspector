// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// LIN bus frame layer for the <see cref="FrameStack"/> API.
/// Uses LINKTYPE_LIN (DLT 212) as the capture link type.
/// </summary>
/// <remarks>
/// <para>
/// The DLT_LIN capture format has an 8-byte fixed header followed by the data
/// payload. The payload is padded with zeros to 4 bytes when the data length is
/// 0..4, and to 8 bytes when it is 5..8. Byte 4 still stores the real data length.
/// </para>
/// <code>
/// Byte 0:     Message Format Revision = 1
/// Bytes 1-3:  Reserved (0x00 0x00 0x00)
/// Byte 4:     (payloadLength &lt;&lt; 4) | (msgType &lt;&lt; 2) | checksumType
///             payloadLength = number of data bytes (0..8)
///             msgType = 0 = Frame (only supported value)
///             checksumType = 1 = Classic, 2 = Enhanced (ISO 17987)
/// Byte 5:     Protected ID = parity[7:6] | frameId[5:0]
/// Byte 6:     Checksum (computed over data bytes, optionally including PID)
/// Byte 7:     Error Flags (0 = no errors)
/// Bytes 8+:   Data payload, then zero pad out to 4 or 8 bytes
/// </code>
/// <para>
/// <b>Parity computation (ISO 17987):</b> P0 = ID0 ⊕ ID1 ⊕ ID2 ⊕ ID4;
/// P1 = ¬(ID1 ⊕ ID3 ⊕ ID4 ⊕ ID5).
/// </para>
/// <para>
/// <b>Checksum:</b> Classic (type 1) sums data bytes only.
/// Enhanced (type 2) includes the PID byte in the sum (ISO 17987).
/// Both use carry-add mod 255 followed by bit-inversion.
/// </para>
/// <para><b>Capabilities:</b></para>
/// <list type="bullet">
///   <item><see cref="IRootLayer"/> — terminal frame; nothing chains beneath it.</item>
/// </list>
/// <para><b>Thread safety:</b> immutable value type; safe for concurrent use.</para>
/// </remarks>
public readonly struct LinLayer : IFixPhaseParticipant, IStatelessLayer, IRootLayer
{
    #region Configuration and state

    /// <summary>Maximum LIN data length (LIN 2.x specification).</summary>
    /// <remarks>FACT: a LIN frame carries at most 8 data bytes.</remarks>
    public const int MaxDataLength = 8;

    /// <summary>6-bit frame identifier; 0..63 (checked by the constructor), parity is added on write.</summary>
    private readonly byte _FrameId;

    /// <summary>DLT_LIN checksum type: 1 = classic, 2 = enhanced (checked by the constructor).</summary>
    private readonly byte _ChecksumType;

    /// <summary>Error-flags byte written verbatim into byte 7.</summary>
    private readonly byte _ErrorFlags;

    /// <summary>Number of real data bytes, 0..<see cref="MaxDataLength"/>; the stored bytes beyond it are
    /// zero.</summary>
    private readonly int _DataLen;

    // Perf: up to 8 data bytes stored inline (LIN specification limit), so the layer owns no heap buffer.

    /// <summary>Data byte 0; zero when <see cref="_DataLen"/> is 0.</summary>
    private readonly byte _D0;

    /// <summary>Data byte 1; zero when <see cref="_DataLen"/> is at most 1.</summary>
    private readonly byte _D1;

    /// <summary>Data byte 2; zero when <see cref="_DataLen"/> is at most 2.</summary>
    private readonly byte _D2;

    /// <summary>Data byte 3; zero when <see cref="_DataLen"/> is at most 3.</summary>
    private readonly byte _D3;

    /// <summary>Data byte 4; zero when <see cref="_DataLen"/> is at most 4.</summary>
    private readonly byte _D4;

    /// <summary>Data byte 5; zero when <see cref="_DataLen"/> is at most 5.</summary>
    private readonly byte _D5;

    /// <summary>Data byte 6; zero when <see cref="_DataLen"/> is at most 6.</summary>
    private readonly byte _D6;

    /// <summary>Data byte 7; zero when <see cref="_DataLen"/> is at most 7.</summary>
    private readonly byte _D7;

    #endregion

    #region Construction

    /// <summary>Creates a LIN frame layer.</summary>
    /// <param name="frameId">6-bit frame identifier (0..63).</param>
    /// <param name="data">Payload bytes (0..8).</param>
    /// <param name="checksumType">
    /// 1 = Classic (sums data bytes only);
    /// 2 = Enhanced (includes PID, per ISO 17987); default 2.
    /// </param>
    /// <param name="errorFlags">Error flags byte (default 0 = no errors).</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="frameId"/> &gt; 63, <paramref name="data"/> is longer than 8 bytes, or
    /// <paramref name="checksumType"/> is not 1 or 2.
    /// </exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public LinLayer(
        byte frameId,
        ReadOnlySpan<byte> data = default,
        byte checksumType = 2,
        byte errorFlags = 0)
    {
        if (frameId > 0x3F)
        {
            throw new ArgumentOutOfRangeException(nameof(frameId), frameId, "LIN frame identifier is 6 bits (0..63).");
        }
        // DLT_LIN checksum type: 1 = classic (data only), 2 = enhanced (PID + data, ISO 17987).
        // Any other value would declare a checksum type that the computed checksum does not follow.
        if (checksumType is not (1 or 2))
        {
            throw new ArgumentOutOfRangeException(nameof(checksumType), checksumType, "LIN checksum type must be 1 (classic) or 2 (enhanced).");
        }
        // A LIN frame carries at most 8 data bytes; reject more instead of dropping the excess.
        ArgumentOutOfRangeException.ThrowIfGreaterThan(data.Length, MaxDataLength, nameof(data));

        _FrameId = frameId;
        _ChecksumType = checksumType;
        _ErrorFlags = errorFlags;

        int len = data.Length;
        _DataLen = len;
        _D0 = len > 0 ? data[0] : (byte)0;
        _D1 = len > 1 ? data[1] : (byte)0;
        _D2 = len > 2 ? data[2] : (byte)0;
        _D3 = len > 3 ? data[3] : (byte)0;
        _D4 = len > 4 ? data[4] : (byte)0;
        _D5 = len > 5 ? data[5] : (byte)0;
        _D6 = len > 6 ? data[6] : (byte)0;
        _D7 = len > 7 ? data[7] : (byte)0;
    }

    #endregion

    #region Header write

    /// <inheritdoc />
    public int HeaderSize
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => 8 + _PaddedDataLength(_DataLen);
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteHeader(scoped Span<byte> dst)
    {
        byte pid = _WithParity(_FrameId);

        // Byte 4: payloadLength[7:4] | msgType[3:2] | checksumType[1:0]
        // msgType = 0 (Frame), so bits 3-2 are 00; the constructor limits the
        // checksum type to 1 or 2.
        byte byte4 = (byte)((_DataLen << 4) | _ChecksumType);

        // dst is exactly HeaderSize = 8 + padded bytes (IStatelessLayer contract), so the
        // data area is always present.  Clear it first: pad bytes are zero and the
        // destination may hold residue from an earlier frame.
        Span<byte> data = dst.Slice(8, _PaddedDataLength(_DataLen));
        data.Clear();
        _WriteData(data);

        // The checksum covers the real data bytes only; pad bytes are not summed.
        byte checksum = _ComputeChecksum(data[.._DataLen], pid, _ChecksumType);

        dst[0] = 1;           // msg_format_rev = 1
        dst[1] = 0;           // reserved
        dst[2] = 0;           // reserved
        dst[3] = 0;           // reserved
        dst[4] = byte4;
        dst[5] = pid;
        dst[6] = checksum;
        dst[7] = _ErrorFlags;
    }

    /// <summary>Writes the first <see cref="_DataLen"/> stored data bytes into <paramref name="data"/>.</summary>
    /// <param name="data">Data area of the header, at least <see cref="_DataLen"/> bytes long; bytes beyond it are left
    /// as they are.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void _WriteData(scoped Span<byte> data)
    {
        if (_DataLen > 0)
        {
            data[0] = _D0;
        }
        if (_DataLen > 1)
        {
            data[1] = _D1;
        }
        if (_DataLen > 2)
        {
            data[2] = _D2;
        }
        if (_DataLen > 3)
        {
            data[3] = _D3;
        }
        if (_DataLen > 4)
        {
            data[4] = _D4;
        }
        if (_DataLen > 5)
        {
            data[5] = _D5;
        }
        if (_DataLen > 6)
        {
            data[6] = _D6;
        }
        if (_DataLen > 7)
        {
            data[7] = _D7;
        }
    }

    /// <summary>
    /// DLT_LIN stores 4 payload bytes when the data length is 0..4, and 8 when it is 5..8.
    /// </summary>
    /// <param name="dataLength">Real data length, 0..<see cref="MaxDataLength"/>.</param>
    /// <returns>The padded data-area length in bytes: 4 or 8.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int _PaddedDataLength(int dataLength)
    {
        if (dataLength <= 4)
        {
            return 4;
        }

        return 8;
    }

    #endregion

    #region Post-fix phases

    /// <summary>Returns the phases in which <see cref="ApplyPostFix"/> acts
    /// (<see cref="IFixPhaseParticipant"/>).</summary>
    /// <returns>Every phase in which <see cref="ApplyPostFix"/> writes a frame byte or a context member.</returns>
    /// <remarks>Sync: <see cref="ApplyPostFix"/> (a phase it starts acting in joins this set).</remarks>
    FixPhaseMask IFixPhaseParticipant.FixPhases() => FixPhaseMask.None;

    /// <inheritdoc />
    /// <remarks>Sync: <see cref="IFixPhaseParticipant.FixPhases"/> (lists every phase this method acts in).</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ApplyPostFix(FixPhase phase, scoped Span<byte> frame, int myOffset, int myLength,
        scoped ref PostFixContext ctx)
    {
        // No post-fix processing needed: the entire frame is written in WriteHeader.
    }

    #endregion

    #region Protected ID and checksum

    /// <summary>Computes the 8-bit Protected ID (frame id + 2 parity bits per ISO 17987).</summary>
    /// <param name="frameId">6-bit frame identifier, 0..63.</param>
    /// <returns>The frame identifier in bits 5..0 with parity P0 in bit 6 and P1 in bit 7.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte _WithParity(byte frameId)
    {
        int id0 = (frameId >> 0) & 1;
        int id1 = (frameId >> 1) & 1;
        int id2 = (frameId >> 2) & 1;
        int id3 = (frameId >> 3) & 1;
        int id4 = (frameId >> 4) & 1;
        int id5 = (frameId >> 5) & 1;
        int p0 = id0 ^ id1 ^ id2 ^ id4;
        int p1 = (id1 ^ id3 ^ id4 ^ id5) ^ 1; // NOT of XOR
        return (byte)(frameId | (p0 << 6) | (p1 << 7));
    }

    /// <summary>
    /// Computes the LIN checksum using carry-add (mod 255) then bit-inversion.
    /// Classic (type 1): sums data bytes only.
    /// Enhanced (type 2): includes the PID byte in the sum (ISO 17987).
    /// </summary>
    /// <param name="data">The real data bytes; pad bytes are not summed.</param>
    /// <param name="pid">Protected ID; summed only for <paramref name="type"/> 2.</param>
    /// <param name="type">Checksum type: 1 = classic, 2 = enhanced.</param>
    /// <returns>The inverted carry-add sum written into byte 6.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte _ComputeChecksum(ReadOnlySpan<byte> data, byte pid, byte type)
    {
        uint sum = type == 2 ? pid : 0u;
        foreach (byte b in data)
        {
            sum += b;
            if (sum > 0xFF)
            {
                sum = (sum & 0xFF) + 1;
            }
        }
        return (byte)(~sum & 0xFF);
    }

    #endregion
}
