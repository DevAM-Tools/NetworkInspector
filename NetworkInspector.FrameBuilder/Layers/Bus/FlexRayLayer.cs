// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// FlexRay bus frame layer for the <see cref="FrameStack"/> API.
/// Uses LINKTYPE_FLEXRAY (DLT 210) as the capture link type.
/// </summary>
/// <remarks>
/// <para>
/// LINKTYPE_FLEXRAY capture format (per tcpdump.org specification):
/// </para>
/// <code>
/// Byte 0:     Measurement Header: [7] CH | [6:0] Type Index
///             CH = 0 for channel A, 1 for channel B.
///             Type Index = 1 for a regular FlexRay frame.
/// Byte 1:     Error Flags ([4] FCRCERR | [3] HCRCERR | [2] FESERR | [1] CODERR | [0] TSSVIOL)
/// Bytes 2-6:  FlexRay Frame Header (ISO 17458-2 §8):
///   Byte 2:   [7] Reserved | [6] PPI | [5] NFI | [4] SFI | [3] STFI | [2:0] FID[10:8]
///   Byte 3:   [7:0] FID[7:0]
///   Byte 4:   [7:1] Payload Length in 16-bit words (7 bits) | [0] HCRC[10]
///   Byte 5:   [7:0] HCRC[9:2]
///   Byte 6:   [7:6] HCRC[1:0] | [5:0] Cycle Count (6 bits)
/// Bytes 7+:   Payload data bytes
/// </code>
/// <para>
/// The payload length field counts 16-bit words, so the payload byte count must be even; the
/// constructor rejects an odd count.
/// </para>
/// <para><b>Capabilities:</b></para>
/// <list type="bullet">
///   <item><see cref="IRootLayer"/> — terminal frame; nothing chains beneath it.</item>
/// </list>
/// <para><b>Thread safety:</b> immutable value type; safe for concurrent use.</para>
/// </remarks>
public readonly struct FlexRayLayer : IFixPhaseParticipant, IStatelessLayer, IRootLayer
{
    #region Configuration and state

    /// <summary>
    /// Largest payload: the length field is 7 bits of 16-bit words, so at most 127 words
    /// = 254 bytes (ISO 17458-2 §8).
    /// </summary>
    /// <remarks>FACT: the 7-bit word count of the FlexRay frame header cannot announce more.</remarks>
    public const int MaxPayloadBytes = 254;

    /// <summary>Frame identifier written into FID[10:0]; 0..2047 (checked by the constructor).</summary>
    private readonly ushort _FrameId;

    /// <summary>Cycle count written into byte 6 bits 5..0; 0..63 (checked by the constructor).</summary>
    private readonly byte _CycleCount;

    /// <summary><c>true</c> for channel B (measurement header bit 7 set), <c>false</c> for channel A.</summary>
    private readonly bool _ChannelB;

    /// <summary>Measurement-header type index, bits 6..0; 0..127 (checked by the constructor).</summary>
    private readonly byte _TypeIndex;

    /// <summary>Error-flags byte written verbatim; 0..0x1F (checked by the constructor).</summary>
    private readonly byte _ErrorFlags;

    /// <summary>Null Frame Indicator bit (byte 2 bit 5).</summary>
    private readonly bool _Nfi;

    /// <summary>Sync Frame Indicator bit (byte 2 bit 4).</summary>
    private readonly bool _Sfi;

    /// <summary>Startup Frame Indicator bit (byte 2 bit 3).</summary>
    private readonly bool _Stfi;

    /// <summary>Payload Preamble Indicator bit (byte 2 bit 6).</summary>
    private readonly bool _Ppi;

    /// <summary>Header CRC spread over bytes 4..6; 0..2047 (checked by the constructor), never computed.</summary>
    private readonly ushort _Hcrc;

    /// <summary>Caller's payload bytes, referenced and not copied; even length of at most
    /// <see cref="MaxPayloadBytes"/>.</summary>
    private readonly ReadOnlyMemory<byte> _Payload;

    #endregion

    #region Construction

    /// <summary>Creates a FlexRay frame layer.</summary>
    /// <param name="frameId">FlexRay frame identifier (0..2047, 11 bits).</param>
    /// <param name="cycleCount">Cycle count (0..63, 6 bits).</param>
    /// <param name="payload">
    /// Payload bytes (0..<see cref="MaxPayloadBytes"/>, an even count: the length field counts 16-bit
    /// words).  Referenced, not copied.
    /// </param>
    /// <param name="channelB">
    /// <c>false</c> for channel A (default), <c>true</c> for channel B.
    /// </param>
    /// <param name="typeIndex">Type index in the measurement header, 0..127 (default 1 = Frame).</param>
    /// <param name="nfi"><c>true</c> if the Null Frame Indicator is set.</param>
    /// <param name="sfi"><c>true</c> if the Sync Frame Indicator is set.</param>
    /// <param name="stfi"><c>true</c> if the Startup Frame Indicator is set.</param>
    /// <param name="ppi"><c>true</c> if the Payload Preamble Indicator is set.</param>
    /// <param name="hcrc">Header CRC (0..2047, 11 bits); default 0 (no verification in FrameBuilder).</param>
    /// <param name="errorFlags">Error flags (0..0x1F, the five defined flag bits); default 0 = no errors.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="frameId"/> &gt; 2047, <paramref name="cycleCount"/> &gt; 63,
    /// <paramref name="payload"/> longer than <see cref="MaxPayloadBytes"/> or of odd length,
    /// <paramref name="typeIndex"/> &gt; 127, <paramref name="hcrc"/> &gt; 2047, or
    /// <paramref name="errorFlags"/> &gt; 0x1F.
    /// </exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public FlexRayLayer(
        ushort frameId,
        byte cycleCount,
        ReadOnlyMemory<byte> payload = default,
        bool channelB = false,
        byte typeIndex = 1,
        bool nfi = true,
        bool sfi = false,
        bool stfi = false,
        bool ppi = false,
        ushort hcrc = 0,
        byte errorFlags = 0)
    {
        if (frameId > 0x7FF)
        {
            throw new ArgumentOutOfRangeException(nameof(frameId), frameId, "FlexRay frame identifier is 11 bits (0..2047).");
        }
        if (cycleCount > 63)
        {
            throw new ArgumentOutOfRangeException(nameof(cycleCount), cycleCount, "FlexRay cycle count is 6 bits (0..63).");
        }
        if (payload.Length > MaxPayloadBytes)
        {
            throw new ArgumentOutOfRangeException(nameof(payload), payload.Length, "FlexRay payload must not exceed 254 bytes (127 words).");
        }
        // The length field counts 16-bit words; an odd byte count has no exact encoding, so it is
        // rejected instead of padded behind the caller's back.
        if ((payload.Length & 1) != 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(payload), payload.Length, "FlexRay payload length must be even (16-bit words).");
        }
        // HCRC is 11 bits and the DLT_FLEXRAY error flags byte defines bits 0..4; higher bits would be
        // masked off or emit undefined flags.
        if (hcrc > 0x7FF)
        {
            throw new ArgumentOutOfRangeException(nameof(hcrc), hcrc, "FlexRay header CRC is 11 bits (0..2047).");
        }
        if (errorFlags > 0x1F)
        {
            throw new ArgumentOutOfRangeException(
                nameof(errorFlags), errorFlags, "FlexRay error flags are 5 bits (0..0x1F).");
        }
        // Measurement header: bit 7 is the channel, bits 6..0 the type index.
        if (typeIndex > 0x7F)
        {
            throw new ArgumentOutOfRangeException(nameof(typeIndex), typeIndex, "FlexRay type index is 7 bits (0..127).");
        }
        _FrameId = frameId;
        _CycleCount = cycleCount;
        _ChannelB = channelB;
        _TypeIndex = typeIndex;
        _ErrorFlags = errorFlags;
        _Nfi = nfi;
        _Sfi = sfi;
        _Stfi = stfi;
        _Ppi = ppi;
        _Hcrc = hcrc;
        _Payload = payload;
    }

    #endregion

    #region Header write

    /// <inheritdoc />
    public int HeaderSize
    {
        // 7-byte measurement and frame header plus the payload; the constructor guarantees an even
        // byte count, so no pad byte follows.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => 7 + _Payload.Length;
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteHeader(scoped Span<byte> dst)
    {
        // The constructor guarantees _TypeIndex <= 0x7F and a payload of at most 127
        // words, so neither field needs masking here.
        byte measurementHeader = (byte)((_ChannelB ? 0x80 : 0x00) | _TypeIndex);

        // Byte 2: [7] Reserved | [6] PPI | [5] NFI | [4] SFI | [3] STFI | [2:0] FID[10:8]
        byte byte2 = (byte)((_Ppi ? 0x40 : 0)
                           | (_Nfi ? 0x20 : 0)
                           | (_Sfi ? 0x10 : 0)
                           | (_Stfi ? 0x08 : 0)
                           | ((_FrameId >> 8) & 0x07));
        byte byte3 = (byte)(_FrameId & 0xFF);

        ReadOnlySpan<byte> payloadSpan = _Payload.Span;
        int payloadBytes = payloadSpan.Length;
        // Payload length in 16-bit words; the constructor guarantees an even byte count.
        int payloadWords = payloadBytes / 2;

        // Byte 4: [7:1] Payload Length (7 bits, words) | [0] HCRC[10]
        byte byte4 = (byte)((payloadWords << 1) | ((_Hcrc >> 10) & 0x01));
        // Byte 5: HCRC[9:2]
        byte byte5 = (byte)((_Hcrc >> 2) & 0xFF);
        // Byte 6: HCRC[1:0] | Cycle Count[5:0]
        byte byte6 = (byte)(((_Hcrc & 0x03) << 6) | (_CycleCount & 0x3F));

        dst[0] = measurementHeader;
        dst[1] = _ErrorFlags;
        dst[2] = byte2;
        dst[3] = byte3;
        dst[4] = byte4;
        dst[5] = byte5;
        dst[6] = byte6;

        // Copy the payload; its even length fills the words the length field announces.
        payloadSpan.CopyTo(dst[7..]);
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
}
