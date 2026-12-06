// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Immutable options that control how a single <see cref="WebSocketLayer"/> frame is encoded.
/// </summary>
/// <param name="Fin">
/// FIN bit (RFC 6455 §5.2 bit 7 of byte 0).  <c>true</c> for a non-fragmented message
/// or the final fragment; <c>false</c> for continuation frames.  Default <c>true</c>.
/// </param>
/// <param name="Rsv1">
/// RSV1 bit.  Set to <c>true</c> for the first fragment of a permessage-deflate
/// compressed message (RFC 7692).  Default <c>false</c>.
/// </param>
/// <param name="Rsv2">RSV2 bit; reserved for future use.  Default <c>false</c>.</param>
/// <param name="Rsv3">RSV3 bit; reserved for future use.  Default <c>false</c>.</param>
/// <param name="MaskingKey">
/// 32-bit masking key.  When non-<see langword="null"/>, the MASK bit is set and the
/// payload is XOR-masked (mandatory for client→server frames per RFC 6455 §5.3).
/// <see langword="null"/> = unmasked (server→client direction).
/// </param>
/// <remarks>
/// <para>
/// <c>default(WebSocketFrameOptions)</c>, <c>new WebSocketFrameOptions()</c> and the omitted
/// <c>options</c> argument of <see cref="WebSocketLayer"/> all encode a final frame (FIN set).
/// Invariant: the FIN bit is stored inverted, so the all-zero bit pattern of a zero-initialized
/// struct reads back as <see cref="Fin"/> = <see langword="true"/> (RFC 6455 §5.5 requires FIN on
/// control frames).
/// </para>
/// <para>Thread safety: immutable; safe for concurrent use.</para>
/// </remarks>
public readonly record struct WebSocketFrameOptions(
    bool Fin = true,
    bool Rsv1 = false,
    bool Rsv2 = false,
    bool Rsv3 = false,
    uint? MaskingKey = null)
{
    /// <summary>Inverted FIN bit; <see langword="false"/> in a zero-initialized struct, which means FIN set.</summary>
    private readonly bool _NotFin = !Fin;

    /// <summary>
    /// FIN bit (RFC 6455 §5.2 bit 7 of byte 0); <see langword="true"/> unless set to
    /// <see langword="false"/> for a non-final fragment or continuation frame.
    /// </summary>
    public bool Fin
    {
        get => !_NotFin;
        init => _NotFin = !value;
    }

    /// <summary>
    /// Opt-in for a deliberately malformed control frame (opcode 0x8 to 0xF): when <see langword="true"/>,
    /// <see cref="WebSocketLayer"/> accepts a control frame without <see cref="Fin"/> or with a payload above 125
    /// bytes,
    /// which RFC 6455 §5.5 forbids. Default <see langword="false"/>: such a frame is rejected at construction.
    /// </summary>
    /// <remarks>Lets a parser test build the malformed frame on purpose while a slip in ordinary code still
    /// fails.</remarks>
    public bool AllowMalformedControlFrame { get; init; }
}
