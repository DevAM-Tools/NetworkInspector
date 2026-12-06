// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Protocols;

public sealed partial class WebSocketProtocol
{
    #region Frame header reading (shared by the populator and the eager dispatch walk)

    /// <summary>
    /// The decoded header of one frame (RFC 6455 section 5.2). Immutable; only exists on the stack of a frame walk.
    /// </summary>
    /// <param name="Fin">The FIN bit: the last fragment of a message.</param>
    /// <param name="Rsv">The three RSV bits (RSV1 is 0x04, RSV2 0x02, RSV3 0x01).</param>
    /// <param name="Opcode">The 4-bit opcode.</param>
    /// <param name="Masked">The MASK bit.</param>
    /// <param name="PayloadLength">The declared payload length. May be larger than the bytes present; it is only
    /// displayed and is
    /// clamped to the available bytes before any slicing.</param>
    /// <param name="MaskingKey">The masking key as read big-endian (byte 0 in the high bits); 0 for an unmasked
    /// frame.</param>
    private readonly record struct FrameHeader(bool Fin, byte Rsv, byte Opcode, bool Masked, ulong PayloadLength,
        uint MaskingKey)
    {
        /// <summary>RSV1 is set: per-message compressed (RFC 7692).</summary>
        public bool IsCompressed => (Rsv & 0x04) != 0;
    }

    /// <summary>
    /// Reads one frame header at <paramref name="offset"/> (2 to 14 octets: base header, extended length, masking key).
    /// </summary>
    /// <param name="span">The whole TCP payload.</param>
    /// <param name="offset">Read position; advanced to the first payload octet on success, left unchanged on
    /// failure.</param>
    /// <param name="header">The decoded header; <see langword="default"/> on failure.</param>
    /// <returns><see langword="false"/> when the header is cut by the end of the data (the frame walk ends
    /// there).</returns>
    /// <remarks>
    /// The eager dispatch walk and the populator both read headers through this method, so they visit exactly the same
    /// frames and the eager index groups can mirror the populator's fields. Every length is bounds-checked before any
    /// octet
    /// is read. RFC 6455 requires the most significant bit of a 64-bit length to be 0, but the value is not rejected:
    /// it is
    /// only displayed and is clamped to the available bytes before any slicing, so a huge declared length cannot cause
    /// an
    /// oversized slice or an int overflow.
    /// </remarks>
    private static bool _TryReadFrameHeader(ReadOnlySpan<byte> span, ref int offset, out FrameHeader header)
    {
        header = default;
        int position = offset;
        if (position + 2 > span.Length)
        {
            return false;
        }

        byte firstByte = span[position];
        byte secondByte = span[position + 1];
        position += 2;

        bool masked = (secondByte & 0x80) != 0;
        byte payloadLenByte = (byte)(secondByte & 0x7F);

        // Determine the actual payload length (RFC 6455 section 5.2 three-case scheme)
        ulong payloadLength;
        if (payloadLenByte <= 125)
        {
            // Short frame: the length is encoded directly in the 7 bits.
            payloadLength = payloadLenByte;
        }
        else if (payloadLenByte == 126)
        {
            // 16-bit extended length in the next 2 bytes (big-endian).
            if (position + 2 > span.Length)
            {
                return false;
            }

            payloadLength = BinaryPrimitives.ReadUInt16BigEndian(span[position..]);
            position += 2;
        }
        else
        {
            // 64-bit extended length in the next 8 bytes (big-endian).
            if (position + 8 > span.Length)
            {
                return false;
            }

            payloadLength = BinaryPrimitives.ReadUInt64BigEndian(span[position..]);
            position += 8;
        }

        // Masking key (4 bytes, only if masked)
        uint maskingKey = 0;
        if (masked)
        {
            if (position + 4 > span.Length)
            {
                return false;
            }

            maskingKey = BinaryPrimitives.ReadUInt32BigEndian(span[position..]);
            position += 4;
        }

        header = new FrameHeader(
            Fin: (firstByte & 0x80) != 0,
            Rsv: (byte)((firstByte >> 4) & 0x07),
            Opcode: (byte)(firstByte & 0x0F),
            Masked: masked,
            PayloadLength: payloadLength,
            MaskingKey: maskingKey);
        offset = position;
        return true;
    }

    /// <summary>
    /// Clamps a declared payload length to the bytes present, so the result is a safe slice length. The minimum with
    /// the
    /// available count makes the (int) cast safe (the second operand is at most <see cref="int.MaxValue"/>) and
    /// implements
    /// the "show what was captured" behaviour for a frame cut by the end of the TCP segment.
    /// </summary>
    internal static PduBoundaryResult FrameBoundary(ReadOnlySpan<byte> data)
    {
        int offset = 0;
        if (!_TryReadFrameHeader(data, ref offset, out FrameHeader header))
        {
            return PduBoundaryResult.Incomplete;
        }
        if (header.PayloadLength > (ulong)(int.MaxValue - offset))
        {
            return PduBoundaryResult.Invalid;
        }
        int length = offset + (int)header.PayloadLength;
        if (data.Length < length)
        {
            return PduBoundaryResult.Incomplete;
        }
        return PduBoundaryResult.Complete(length);
    }

    private static int _ClampPayloadLength(ulong declaredLength, int available) =>
        (int)Math.Min(declaredLength, (ulong)available);

    #endregion

    #region Frame-field population (_PopulateWebSocketFields + _ParseClosePayload)

    private ParseResult _PopulateFrame(in MutField frameContainer, FrameHeader header, ReadOnlyMemory<byte> raw,
        FrameMessage message)
    {
        string opcodeText = WebSocketDisplayTables.GetOpcodeDisplayText(header.Opcode);
        frameContainer.Append(_FinFieldId, FieldValue.NewBool(header.Fin));
        frameContainer.Append(_RsvFieldId, FieldValue.NewU64(header.Rsv));
        frameContainer.AppendWithCustomText(_OpcodeFieldId, FieldValue.NewU64(header.Opcode), opcodeText);
        frameContainer.Append(_MaskFieldId, FieldValue.NewBool(header.Masked));
        frameContainer.Append(_PayloadLengthFieldId, FieldValue.NewU64(header.PayloadLength));

        // Masking key (if masked)
        if (header.Masked)
        {
            frameContainer.AppendWithCustomText(_MaskingKeyFieldId,
                FieldValue.NewU64(header.MaskingKey),
                "0x", new UpperHex8(header.MaskingKey));
        }

        // RSV1 = Per-Message Compressed (RFC 7692)
        if (header.IsCompressed)
        {
            frameContainer.Append(_PmcFieldId, FieldValue.NewBool(true));
        }


        if (!raw.IsEmpty)
        {
            frameContainer.Append(_PayloadFieldId, FieldValue.NewBytes(raw));
            switch (header.Opcode)
            {
                case 0:
                    frameContainer.Append(_ContinuationFieldId, FieldValue.NewBool(true));
                    break;
                case 8:
                    _ParseClosePayload(in frameContainer, raw);
                    break;
                case 9:
                    frameContainer.Append(_PingPayloadFieldId, FieldValue.NewBytes(raw));
                    break;
                case 10:
                    frameContainer.Append(_PongPayloadFieldId, FieldValue.NewBytes(raw));
                    break;
            }
        }
        switch (message.Inflate)
        {
            case DecompressionStatus.Succeeded:
                frameContainer.Append(_DecompressedPayloadFieldId, FieldValue.NewBytes(message.Payload));
                break;
            case DecompressionStatus.LimitExceeded:
                frameContainer.Append(_DecompressedPayloadLimitFieldId, FieldValue.NewString(_DecompressLimitText()));
                break;
            case DecompressionStatus.Failed:
                frameContainer.Append(_DecompressedPayloadErrorFieldId, FieldValue.NewString("Decompression failed"));
                break;
        }
        if (message.Opcode == 1)
        {
            frameContainer.Append(_PayloadTextField, FieldValue.NewString(Encoding.UTF8.GetString(message.Payload
                .Span)));
        }
        return 0;
    }

    /// <summary>
    /// The text of the <c>websocket.payload.decompressed.limit</c> field: it names the setting and the effective bound
    /// (one array holds the result, so the bound cannot exceed <see cref="Array.MaxLength"/>).
    /// </summary>
    private string _DecompressLimitText()
    {
        ulong effectiveLimit = Math.Min(_MaxDecompressedBytes, (ulong)Array.MaxLength);
        return string.Create(
            CultureInfo.InvariantCulture,
            $"Decompressed payload is larger than {effectiveLimit} bytes (setting ws.max_decompressed_bytes); not decoded");
    }

    /// <summary>
    /// Parses a WebSocket close-frame payload.
    /// <para>Per RFC 6455 §5.5.1 the first two bytes are a big-endian unsigned status code;
    /// any remaining bytes are a UTF-8 reason string. A payload shorter than two bytes (including the valid empty
    /// close payload) produces no fields. The payload is the raw frame payload (never the decompressed one).</para>
    /// </summary>
    /// <param name="frameContainer">The frame node that receives the close fields.</param>
    /// <param name="payloadData">The close frame payload (unmasked).</param>
    private void _ParseClosePayload(in MutField frameContainer, ReadOnlyMemory<byte> payloadData)
    {
        ReadOnlySpan<byte> closeData = payloadData.Span;
        if (closeData.Length >= 2)
        {
            ushort statusCode = (ushort)((closeData[0] << 8) | closeData[1]);
            string statusText = WebSocketDisplayTables.GetCloseCodeDisplayText(statusCode);
            frameContainer.AppendWithCustomText(_CloseCodeFieldId,
                FieldValue.NewU64(statusCode), statusText);

            if (closeData.Length > 2)
            {
                string reason = System.Text.Encoding.UTF8.GetString(closeData[2..]);
                frameContainer.Append(_CloseReasonFieldId,
                    FieldValue.NewString(reason));
            }
        }
    }

    #endregion
}
