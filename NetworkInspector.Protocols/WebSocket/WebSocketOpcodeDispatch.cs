// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Protocols;

public sealed partial class WebSocketProtocol
{
    #region Eager opcode-based payload dispatch (_DispatchWebSocketPayloads + helpers)

    /// <summary>Resolved WebSocket message payload and decompression status carried from Parse to dispatch or lazy
    /// expansion.</summary>
    /// <param name="Opcode">Data opcode of the message (1 = text, 2 = binary, or 0 for none/error).</param>
    /// <param name="Payload">Unmasked, reassembled, and optionally decompressed payload bytes.</param>
    /// <param name="Inflate">Decompression status when permessage-deflate ran, or <see langword="null"/>.</param>
    /// <param name="Derived"><see langword="true"/> when <paramref name="Payload"/> was freshly allocated (unmasked,
    /// joined, or inflated).</param>
    private readonly record struct FrameMessage(byte Opcode, ReadOnlyMemory<byte> Payload, DecompressionStatus? Inflate,
        bool Derived);

    /// <summary>Exceptional frame state that cannot be reconstructed from the wire slice or a recorded
    /// fragment.</summary>
    /// <param name="Message">Resolved message payload and status.</param>
    /// <param name="Replay">Optional fragment/history replay input kept when binding was refused.</param>
    /// <param name="Deferred"><see langword="true"/> when decompression/reassembly was deferred to lazy expansion after
    /// a limit refusal.</param>
    private sealed record FrameState(FrameMessage Message, MessageReplay? Replay, bool Deferred);

    /// <summary>Cached lazy populator delegate bound once during protocol startup.</summary>
    private LazyPopulator _FramePopulator = null!; // Invariant: assigned in startup before any Parse call.

    private sealed class Direction
    {
        internal System.IO.MemoryStream? Pending;
        internal byte Opcode;
        internal bool Compressed;
        internal bool Takeover;
        internal byte[] History = [];
    }

    private readonly Dictionary<(uint Stream, bool Forward), Direction> _Directions = [];
    // Replay keeps the completed fragment bytes or the previous 32 KiB window. Expanded payloads stay packet-local.
    private readonly record struct MessageReplay(byte Opcode, bool Compressed, bool Fragmented,
        ReadOnlyMemory<byte> Joined, ReadOnlyMemory<byte> History);
    private readonly EffectStore<MessageReplay> _Messages = new();

    internal static void Negotiate(Stack stack, uint stream, bool serverForward, string extensions)
    {
        if (!_Instances.TryGetValue(stack, out WebSocketProtocol? ws))
        {
            return;
        }
        foreach (string extension in extensions.Split(','))
        {
            string[] tokens = extension.Split(';', StringSplitOptions.TrimEntries);
            if (!tokens[0].Equals("permessage-deflate", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            ws._Directions[(stream, serverForward)] = new() { Takeover = !tokens.Contains("server_no_context_takeover", StringComparer
                .OrdinalIgnoreCase) };
            ws._Directions[(stream, !serverForward)] = new() { Takeover = !tokens.Contains("client_no_context_takeover", StringComparer
                .OrdinalIgnoreCase) };
            break;
        }
    }

    private ParseResult _DispatchWebSocketPayloads(in MutField container, ReadOnlyMemory<byte> wsData,
        in ParseContext context)
    {
        PacketId packetId = container.Packet.Id;
        bool tracked = TcpProtocol.TryGetCurrentStream(packetId, out uint stream, out bool forward, out bool replay);
        Direction? direction = null;
        if (tracked && !replay)
        {
            _Directions.TryGetValue((stream, forward), out direction);
        }

        ParseResult firstError = 0;
        bool failed = false;
        int offset = 0;
        int start = 0;
        while (_TryReadFrameHeader(wsData.Span, ref offset, out FrameHeader header))
        {
            int size = _ClampPayloadLength(header.PayloadLength, wsData.Length - offset);
            ReadOnlyMemory<byte> wire = wsData.Slice(offset, size);
            if (header.Masked)
            {
                context.RecordGroupPresence(_WebsocketMasking_keyGroupId);
            }
            if (header.IsCompressed)
            {
                context.RecordGroupPresence(_WebsocketPmcGroupId);
            }
            if (!wire.IsEmpty)
            {
                _RecordFrameGroups(header.Opcode, size, in context);
            }
            // Perf: control frames (Close/Ping/Pong, opcode > 2) never reassemble, inflate, or sub-dispatch; skip eager
            // unmasking.
            ReadOnlyMemory<byte> raw = header.Masked && header.Opcode <= 2 && !wire.IsEmpty
                ? _UnmaskPayload(wire.Span, header.MaskingKey)
                : wire;
            if (!replay && !header.Fin && header.Opcode is 1 or 2 && direction is null)
            {
                direction = new();
                if (tracked)
                {
                    _Directions[(stream, forward)] = direction;
                }
            }

            FrameMessage message = default;
            ulong key = 0;
            ReadOnlyMemory<byte> frameWire = wsData.Slice(start, offset + size - start);
            bool keyed = tracked && container.TryGetEffectLayerKey(frameWire, out key);
            MessageReplay? record = null;
            if (replay && keyed && _Messages.TryGet(packetId.Value, key, out MessageReplay saved))
            {
                record = saved;
                ReadOnlyMemory<byte> replayInput = saved.Fragmented
                    ? saved.Joined
                    : raw;
                message = saved.Opcode == 0
                    ? new FrameMessage(0, default, DecompressionStatus.LimitExceeded, false)
                    : _FinishMessage(saved.Opcode, replayInput, saved.Compressed,
                        saved.Fragmented || header.Masked, saved.History, null);
            }
            else
            {
                message = _ResolveMessage(direction, header, raw, (ulong)size == header.PayloadLength, out record);
                if (!replay && keyed && record is { } effect)
                {
                    _Messages.Record(packetId.Value, key, effect);
                }
            }
            if (message.Inflate.HasValue)
            {
                context.RecordGroupPresence(_WebsocketPayloadDecompressedGroupId);
            }
            if (message.Opcode == 1)
            {
                context.RecordGroupPresence(_WebsocketPayloadTextGroupId);
            }
            bool dispatchable = !failed && message.Opcode is 1 or 2;
            ReadOnlyMemory<byte> dispatchBytes = message.Payload;
            if (dispatchable && message.Derived && !dispatchBytes.IsEmpty
                && !DerivedBytesLimit.TryBind(in container, message.Payload, _MaxDerivedBytesPerPacket,
                    out dispatchBytes, out DerivedBytesFailure refusal))
            {
                string refusalMessage = refusal == DerivedBytesFailure.TotalExceeded
                    ? _DerivedBytesLimitText()
                    : _BoundBufferLimitMessage;
                firstError = ParseError.Custom(ProtocolName, refusalMessage);
                failed = true;
                dispatchable = false;
            }
            if (container.HasFieldConsumers)
            {
                // On refusal keep the wire slice and immutable reassembly inputs. A closed tree must not pin an
                // expansion that the per-packet limit declined. Opening a field can materialize its bounded value.
                FrameState? state = null;
                if (failed && (message.Derived || header.Masked))
                {
                    state = new(new FrameMessage(message.Opcode, default, message.Inflate, true), record, true);
                }
                else if (message.Inflate.HasValue
                    || (!keyed && record.HasValue)
                    || (!container.HasFieldTree && header.Masked && header.Fin && header.Opcode is 1 or 2 && container
                        .WantsFieldContents(_FrameFieldId)))
                {
                    state = new(message, null, false);
                }
                string finText = header.Fin
                    ? " [FIN]"
                    : "";
                container.AppendLazyWithCustomText(_FrameFieldId, FieldValue.None, WebSocketDisplayTables
                    .GetOpcodeDisplayText(header.Opcode),
                    finText, ", Length: ", header.PayloadLength,
                    _FramePopulator, FieldValue.NewBytes(frameWire), state);
            }
            if (dispatchable && !dispatchBytes.IsEmpty)
            {
                ParseResult dispatch = message.Opcode == 1
                    ? _DispatchTextPayload(in container, dispatchBytes, in context)
                    : _DispatchBinaryPayload(in container, dispatchBytes, in context);
                if (dispatch.TryPropagateError(out ParseResult error))
                {
                    firstError = error;
                    failed = true;
                }
            }
            offset += size;
            start = offset;
        }
        return firstError;
    }

    private FrameMessage _ResolveMessage(Direction? direction, FrameHeader header, ReadOnlyMemory<byte> raw,
        bool complete, out MessageReplay? replay)
    {
        replay = null;
        byte opcode = header.Opcode;
        bool compressed = header.IsCompressed;
        bool derived = header.Masked;
        if (opcode == 8 && direction is not null)
        {
            direction.Pending = null;
            direction.History = [];
        }
        if (opcode > 2)
        {
            return default;
        }
        if (direction is not null && opcode != 0)
        {
            direction.Pending = null;
            if (!header.Fin && complete)
            {
                direction.Pending = new();
                direction.Opcode = opcode;
                direction.Compressed = compressed;
            }
        }
        if (opcode == 0 || !header.Fin)
        {
            if (direction?.Pending is not { } pending)
            {
                return default;
            }
            if (!complete || (ulong)pending.Length + (uint)raw.Length > Math.Min(_MaxDecompressedBytes, (ulong)Array
                .MaxLength))
            {
                direction.Pending = null;
                replay = default(MessageReplay);
                return new(0, default, DecompressionStatus.LimitExceeded, false);
            }
            pending.Write(raw.Span);
            if (!header.Fin)
            {
                return default;
            }
            raw = pending.ToArray();
            direction.Pending = null;
            opcode = direction.Opcode;
            compressed = direction.Compressed;
            derived = true;
        }
        if (raw.IsEmpty)
        {
            return default;
        }
        ReadOnlyMemory<byte> history = direction?.History
            ?? Array.Empty<byte>();
        if (header.Opcode == 0 || compressed && direction?.Takeover == true)
        {
            ReadOnlyMemory<byte> joined = header.Opcode == 0
                ? raw
                : default;
            replay = new(opcode, compressed, header.Opcode == 0, joined, history);
        }
        return _FinishMessage(opcode, raw, compressed, derived, history, direction);
    }

    private FrameMessage _FinishMessage(
        byte opcode, ReadOnlyMemory<byte> raw, bool compressed, bool derived, ReadOnlyMemory<byte> history,
            Direction? direction)
    {
        if (!compressed)
        {
            return new(opcode, raw, null, derived);
        }
        DecompressionStatus status = _DecompressPermessageDeflate(raw, out ReadOnlyMemory<byte> decoded, history);
        if (status != DecompressionStatus.Succeeded)
        {
            return new(opcode, raw, status, derived);
        }
        if (direction?.Takeover == true)
        {
            int keep = Math.Min(history.Length, 32768 - Math.Min(decoded.Length, 32768));
            direction.History = [.. history.Span[(history.Length - keep)..], .. decoded.Span[Math.Max(0, decoded.Length
                - 32768)..]];
        }
        return new(opcode, decoded, status, true);
    }

    private void _RecordFrameGroups(byte opcode, int size, in ParseContext context)
    {
        context.RecordGroupPresence(_WebsocketPayloadGroupId);
        switch (opcode)
        {
            case 0:
                context.RecordGroupPresence(_WebsocketContinuationGroupId);
                break;
            case 8 when size >= 2:
                context.RecordGroupPresence(_WebsocketCloseGroupId);
                break;
            case 9:
                context.RecordGroupPresence(_WebsocketPingGroupId);
                break;
            case 10:
                context.RecordGroupPresence(_WebsocketPongGroupId);
                break;
        }
    }

    /// <summary>Expands one frame using its original bytes, published replay data and any accepted decoded
    /// payload.</summary>
    private ParseResult _PopulateFrameLazy(in LazyContext context)
    {
        if (!context.Input.Data.TryGetAsBytes(out ReadOnlyMemory<byte> input))
        {
            return ParseError.InvalidData(ProtocolName, "A WebSocket frame requires its wire bytes");
        }
        int offset = 0;
        if (!_TryReadFrameHeader(input.Span, ref offset, out FrameHeader header))
        {
            return ParseError.InvalidData(ProtocolName, "Invalid WebSocket frame header");
        }
        MutField frame = context.Container;
        ReadOnlyMemory<byte> wire = input[offset..];
        if (context.Shared is FrameState { Deferred: false } ready)
        {
            ReadOnlyMemory<byte> unmasked = header.Fin && header.Opcode is 1 or 2 && !ready.Message.Payload.IsEmpty
                && !ready.Message.Inflate.HasValue
                ? ready.Message.Payload
                : header.Masked
                    ? _UnmaskPayload(wire.Span, header.MaskingKey)
                    : wire;
            return _PopulateFrame(in frame, header, unmasked, ready.Message);
        }

        ReadOnlyMemory<byte> raw = header.Masked
            ? _UnmaskPayload(wire.Span, header.MaskingKey)
            : wire;
        FrameMessage message;
        if (context.Shared is FrameState state)
        {
            message = state.Message;
            if (state.Deferred)
            {
                ReadOnlyMemory<byte> body = state.Replay is { Fragmented: true } joined
                    ? joined.Joined
                    : raw;
                ReadOnlyMemory<byte> replayHistory = state.Replay?.History
                    ?? default;
                message = message.Inflate == DecompressionStatus.Succeeded
                    ? _FinishMessage(message.Opcode, body, true, true, replayHistory, null)
                    : new FrameMessage(message.Opcode, body, message.Inflate, true);
            }
        }
        else if (header.Opcode == 0 && frame.TryGetEffectLayerKey(input, out ulong key)
            && _Messages.TryGet(frame.Packet.Id.Value, key, out MessageReplay saved) && saved.Fragmented)
        {
            message = new FrameMessage(saved.Opcode, saved.Joined, null, true);
        }
        else
        {
            message = header.Fin && header.Opcode is 1 or 2 && !raw.IsEmpty
                ? new FrameMessage(header.Opcode, raw, null, header.Masked)
                : default;
        }
        return _PopulateFrame(in frame, header, raw, message);
    }

    /// <summary>
    /// The text of the parse error for a packet whose unmasked or inflated payloads would pass
    /// <c>ws.max_derived_bytes_per_packet</c> in total: it names the setting, the limit, and that the limit is the
    /// total per
    /// packet. Sync: <c>DerivedBytesLimit.Text</c> (the wording shared with HTTP and SOME/IP-TP).
    /// </summary>
    /// <returns>The error text; allocates one string, on the error path only.</returns>
    private string _DerivedBytesLimitText() => DerivedBytesLimit.Text(
        "Unmasked or decompressed WebSocket payloads", _MaxDerivedBytesPerPacket, "ws.max_derived_bytes_per_packet");

    /// <summary>
    /// Dispatches a text-frame payload (opcode 1): first the <c>ws.port</c> table (port-based
    /// sub-protocol override), then a fallback to the registered <c>text</c> protocol.
    /// The override lookup uses the fixed key 0 (there is no port to key on inside an upgraded connection), so a
    /// protocol
    /// registered at key 0 takes every text and binary payload. Returns 0 when the override consumed the payload.
    /// </summary>
    private ParseResult _DispatchTextPayload(in MutField container, ReadOnlyMemory<byte> payloadData,
        in ParseContext context)
    {
        ParseResult portResult = container.TryCallNextProtocolU64(_PortTableId, 0, payloadData, in context);
        if (portResult.TryPropagateError(out ParseResult error))
        {
            return error;
        }
        if (portResult.TryGetConsumed(out int consumed) && consumed > 0)
        {
            return 0;
        }

        if (_TextProtocolId.IsValid)
        {
            return container.CallProtocol(_TextProtocolId, payloadData, in context);
        }

        return 0;
    }

    /// <summary>
    /// Dispatches a binary-frame payload (opcode 2): first the <c>ws.port</c> table (port-based
    /// sub-protocol override), then a fallback to the registered <c>data</c> protocol.
    /// </summary>
    private ParseResult _DispatchBinaryPayload(in MutField container, ReadOnlyMemory<byte> payloadData,
        in ParseContext context)
    {
        ParseResult portResult = container.TryCallNextProtocolU64(_PortTableId, 0, payloadData, in context);
        if (portResult.TryPropagateError(out ParseResult error))
        {
            return error;
        }
        if (portResult.TryGetConsumed(out int consumed) && consumed > 0)
        {
            return 0;
        }

        if (_DataProtocolId.IsValid)
        {
            return container.CallProtocol(_DataProtocolId, payloadData, in context);
        }

        return 0;
    }

    /// <summary>
    /// Unmasks a WebSocket payload into a fresh buffer using the 4-byte cyclic XOR mask
    /// (RFC 6455 §5.3). <c>GC.AllocateUninitializedArray</c> avoids zeroing since every byte is written
    /// (the runtime still zeroes small arrays; the saving applies to large payloads).
    /// A new buffer is required because the packet memory is the captured frame and must not be modified.
    /// The result is owned by the caller and never aliases <paramref name="maskedPayload"/>.
    /// </summary>
    /// <param name="maskedPayload">The masked payload bytes.</param>
    /// <param name="maskingKey">The masking key as read big-endian from the frame header (byte 0 in the high
    /// bits).</param>
    /// <returns>A new buffer of the same length with the mask removed.</returns>
    private static ReadOnlyMemory<byte> _UnmaskPayload(ReadOnlySpan<byte> maskedPayload, uint maskingKey)
    {
        byte[] unmasked = GC.AllocateUninitializedArray<byte>(maskedPayload.Length);

        // Split the key into its four bytes once; byte i of the payload is XORed with key byte (i mod 4), per RFC 6455
        // §5.3.
        byte m0 = (byte)(maskingKey >> 24);
        byte m1 = (byte)(maskingKey >> 16);
        byte m2 = (byte)(maskingKey >> 8);
        byte m3 = (byte)maskingKey;

        for (int i = 0; i < maskedPayload.Length; i++)
        {
            unmasked[i] = (byte)(maskedPayload[i] ^ (i & 3) switch
            {
                0 => m0,
                1 => m1,
                2 => m2,
                _ => m3
            });
        }

        return unmasked;
    }

    #endregion
}
