// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.


namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Linux SocketCAN classic frame layer (16 bytes fixed) for the
/// <see cref="FrameStack"/> API.  PCAP linktype 227 (LINKTYPE_CAN_SOCKETCAN).
/// </summary>
/// <remarks>
/// <para>Capabilities:</para>
/// <list type="bullet">
///   <item><see cref="IRootLayer"/> — terminal frame; nothing chains beneath it.</item>
/// </list>
/// <para>The CAN frame is self-contained: data bytes are part of the layer
/// (passed in the constructor), so the <c>payload</c> argument to
/// <see cref="CreatedStack{TStack,TTrailer,TInterceptor}.Build(System.ReadOnlySpan{byte})"/>
/// must be empty.</para>
/// <para>Thread safety: immutable struct, safe for concurrent use.</para>
/// </remarks>
public readonly struct SocketCanLayer : IFixPhaseParticipant, IStatelessLayer, IRootLayer
{
    #region Configuration and state

    /// <summary>Maximum payload size for classic CAN.</summary>
    /// <remarks>FACT: a classic CAN frame (ISO 11898-1, <c>struct can_frame</c>) carries at most 8 data
    /// bytes.</remarks>
    private const int _MaxClassicCanData = 8;

    /// <summary>CAN identifier with the EFF, RTR and ERR flags (bits 31..29) the constructor requested.</summary>
    private readonly uint _CanIdWithFlags;

    /// <summary>Data length code: the real data length, 0..8.</summary>
    private readonly byte _Dlc;

    /// <summary>Data byte 0; zero when <see cref="_Dlc"/> is 0.</summary>
    private readonly byte _Data0;

    /// <summary>Data byte 1; zero when <see cref="_Dlc"/> is at most 1.</summary>
    private readonly byte _Data1;

    /// <summary>Data byte 2; zero when <see cref="_Dlc"/> is at most 2.</summary>
    private readonly byte _Data2;

    /// <summary>Data byte 3; zero when <see cref="_Dlc"/> is at most 3.</summary>
    private readonly byte _Data3;

    /// <summary>Data byte 4; zero when <see cref="_Dlc"/> is at most 4.</summary>
    private readonly byte _Data4;

    /// <summary>Data byte 5; zero when <see cref="_Dlc"/> is at most 5.</summary>
    private readonly byte _Data5;

    /// <summary>Data byte 6; zero when <see cref="_Dlc"/> is at most 6.</summary>
    private readonly byte _Data6;

    /// <summary>Data byte 7; zero when <see cref="_Dlc"/> is at most 7.</summary>
    private readonly byte _Data7;

    #endregion

    #region Construction

    /// <summary>Creates a SocketCAN classic frame layer.</summary>
    /// <param name="canId">CAN identifier: 0..0x7FF (standard) or 0..0x1FFFFFFF (<paramref name="extended"/>).</param>
    /// <param name="data">Frame data (0..8 bytes).</param>
    /// <param name="extended">Use 29-bit extended identifier (EFF).</param>
    /// <param name="remoteTransmissionRequest">RTR flag.</param>
    /// <param name="errorFrame">ERR flag (error message frame).</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="canId"/> does not fit 11 or 29 bits, or <paramref name="data"/> is longer than 8 bytes.
    /// </exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public SocketCanLayer(
        uint canId,
        ReadOnlySpan<byte> data = default,
        bool extended = false,
        bool remoteTransmissionRequest = false,
        bool errorFrame = false)
    {
        // Linux SocketCAN: 11-bit standard or 29-bit extended identifier; bits 29..31 are
        // the ERR/RTR/EFF flags and must not leak in through the id.
        uint maxId = extended ? 0x1FFF_FFFFu : 0x7FFu;
        if (canId > maxId)
        {
            throw new ArgumentOutOfRangeException(nameof(canId), canId,
                extended ? "Extended CAN identifier is 29 bits (0..0x1FFFFFFF)." : "Standard CAN identifier is 11 bits (0..0x7FF).");
        }

        // A classic CAN frame carries at most 8 data bytes; reject more instead of dropping the excess.
        ArgumentOutOfRangeException.ThrowIfGreaterThan(data.Length, _MaxClassicCanData, nameof(data));

        uint id = canId;
        if (extended)
        {
            id |= SocketCanHeader.EffFlag;
        }
        if (remoteTransmissionRequest)
        {
            id |= SocketCanHeader.RtrFlag;
        }
        if (errorFrame)
        {
            id |= SocketCanHeader.ErrFlag;
        }
        _CanIdWithFlags = id;

        int len = data.Length;
        _Dlc = (byte)len;
        _Data0 = len > 0 ? data[0] : (byte)0;
        _Data1 = len > 1 ? data[1] : (byte)0;
        _Data2 = len > 2 ? data[2] : (byte)0;
        _Data3 = len > 3 ? data[3] : (byte)0;
        _Data4 = len > 4 ? data[4] : (byte)0;
        _Data5 = len > 5 ? data[5] : (byte)0;
        _Data6 = len > 6 ? data[6] : (byte)0;
        _Data7 = len > 7 ? data[7] : (byte)0;
    }

    #endregion

    #region Header write

    /// <inheritdoc />
    public int HeaderSize
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => SocketCanHeader.Size;
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteHeader(scoped Span<byte> dst)
    {
        SocketCanHeader hdr = new()
        {
            CanId = _CanIdWithFlags,
            Dlc = _Dlc,
            Pad = 0,
            Res0 = 0,
            Res1 = 0,
            Data0 = _Data0,
            Data1 = _Data1,
            Data2 = _Data2,
            Data3 = _Data3,
            Data4 = _Data4,
            Data5 = _Data5,
            Data6 = _Data6,
            Data7 = _Data7,
        };
        // Invariant: dst is exactly HeaderSize (IStatelessLayer contract), so TryWrite cannot fail here.
        _ = hdr.TryWrite(dst, out _);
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
        // CAN frames are self-contained and need no post-fix.
    }

    #endregion
}
