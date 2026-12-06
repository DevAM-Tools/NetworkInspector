// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core.Protocols;

/// <summary>
/// Packet protocol — the top-level entry point called by
/// <see cref="Packet.TryParse(PacketId, Stack, Frame, in ParseOptions, out Packet?, out ParseFailure)"/>.
/// <para>Responsibilities:</para>
/// <list type="number">
///   <item>Appends packet metadata fields (id, timestamp, frame source id) eagerly to the tree.</item>
///   <item>Dispatches to the frame protocol (auto-discovered by name "frame" at build time,
///         or overridden per-packet via <see cref="Packet.FirstProtocolOverride"/>).</item>
///   <item>After dispatch completes, appends <c>packet.unparsed_data</c> when the frame
///         protocol left a trailing tail, then <c>packet.info</c> as a lazy string value —
///         the summary is deferred until first access (filter, export, or <see cref="Packet.Info"/>)
///         and cached in-heap via <see cref="LazyString"/>.</item>
/// </list>
/// <para>Field tree structure:</para>
/// <code>
/// packet: Packet 1
/// ├── packet.id: 1
/// ├── packet.timestamp: 2024-01-15 10:30:00.123456789
/// ├── packet.frame_source_id: 0
/// ├── packet.unparsed_data: [trailing bytes]   ← only when the frame protocol left a tail
/// └── packet.info: "DNS Standard query ..."   ← lazily evaluated on first read
/// </code>
/// </summary>
internal sealed class PacketProtocol : IProtocol
{
    #region Configuration and state

    /// <summary>Machine-readable protocol name constant. Matches <see cref="Name"/>.</summary>
    internal const string ProtocolName = "packet";

    /// <summary>Index group for always-present packet fields.</summary>
    private const string _PacketIndexGroup = ProtocolName;

    /// <summary>Index group for leftover bytes the frame protocol did not consume.</summary>
    private const string _UnparsedIndexGroup = "packet.unparsed";

    /// <summary>The <c>packet</c> container field: parent of the packet metadata fields.</summary>
    private FieldId _PacketFieldId;

    /// <summary>The <c>packet.id</c> field: the id under which the stack counted this parse.</summary>
    private FieldId _IdFieldId;

    /// <summary>The <c>packet.timestamp</c> field: the capture time of the frame.</summary>
    private FieldId _TimestampFieldId;

    /// <summary>The <c>packet.frame_source_id</c> field: the capture interface or source that delivered the
    /// frame.</summary>
    private FieldId _FrameSourceIdFieldId;

    /// <summary>The <c>packet.info</c> field: the lazy summary line that sub-protocols fill through the packet info
    /// setters.</summary>
    private FieldId _InfoFieldId;

    /// <summary>The <c>packet.unparsed_data</c> field: the trailing bytes the frame protocol did not consume.</summary>
    private FieldId _UnparsedDataFieldId;

    /// <summary>Id of the index group that records presence of the always-present packet fields.</summary>
    private IndexGroupId _PacketGroupId;

    /// <summary>Index group recorded only when <c>packet.unparsed_data</c> is appended.</summary>
    private IndexGroupId _UnparsedGroupId;

    #endregion

    #region Registration

    /// <inheritdoc/>
    public string Name => ProtocolName;

    /// <inheritdoc/>
    public string UiName => "Packet";

    /// <inheritdoc/>
    public string? Description => "Top-level packet protocol with metadata fields and frame dispatch";

    /// <summary>
    /// Registers packet-level fields and the index group.
    /// Called during stack building from <see cref="StackBuilder"/>.
    /// </summary>
    /// <param name="builder">The builder that registers the fields and index groups.</param>
    /// <param name="protocolId">The id this protocol received; the owner of the registered fields.</param>
    /// <remarks>Runs once per stack build, before any parse; <see cref="Parse"/> reads the stored ids without further
    /// checks.</remarks>
    internal void RegisterWith(IStackBuilder builder, ProtocolId protocolId)
    {
        _PacketGroupId = builder.GetOrCreateIndexGroup(_PacketIndexGroup);
        _UnparsedGroupId = builder.GetOrCreateIndexGroup(_UnparsedIndexGroup);

        _PacketFieldId = builder.RegisterFieldInGroup(
            protocolId, "packet", "Packet", FieldType.None, _PacketIndexGroup,
            "Container for packet-level metadata");

        _IdFieldId = builder.RegisterFieldInGroup(
            protocolId, "packet.id", "Packet Id", FieldType.U64, _PacketIndexGroup,
            "Unique sequential packet identifier");

        _TimestampFieldId = builder.RegisterFieldInGroup(
            protocolId, "packet.timestamp", "Timestamp", FieldType.Timestamp, _PacketIndexGroup,
            "Capture timestamp");

        _FrameSourceIdFieldId = builder.RegisterFieldInGroup(
            protocolId, "packet.frame_source_id", "Frame Source", FieldType.U64, _PacketIndexGroup,
            "Frame source identifier");

        _InfoFieldId = builder.RegisterFieldInGroup(
            protocolId, "packet.info", "Info", FieldType.String, _PacketIndexGroup,
            "Packet summary/info line set by sub-protocols");

        _UnparsedDataFieldId = builder.RegisterFieldInGroup(
            protocolId, "packet.unparsed_data", "Unparsed Data", FieldType.Bytes, _UnparsedIndexGroup,
            "Trailing bytes the frame protocol did not consume");
    }

    #endregion

    #region Parse

    /// <inheritdoc/>
    public ParseResult Parse(in MutField parentField, ReadOnlyMemory<byte> data, in ParseContext context)
    {
        Packet packet = parentField.Packet;
        Stack stack = context
            .Stack!; // Invariant: the packet protocol is only called by Packet, which always passes its stack.

        // Record index group presence for cross-packet indexing (no-op when the parse has no index).
        context.RecordGroupPresence(_PacketGroupId);

        // A tree or a recording hook consumes the metadata fields. An index-only/side-effect-only Skip still runs
        // every dispatched protocol, records groups and maintains InfoLazy; constructing five transient values there
        // would do work that nobody observes.
        bool emitFields = packet.HasFieldConsumers;
        MutField packetContainer = default;
        if (emitFields)
        {
            packetContainer = parentField.Append(_PacketFieldId, FieldValue.None);
            packetContainer.Append(_IdFieldId, FieldValue.NewU64((ulong)packet.Id.Value));
            packetContainer.Append(_TimestampFieldId, FieldValue.NewTimestamp(packet.Timestamp));
            packetContainer.Append(_FrameSourceIdFieldId, FieldValue.NewU64((ulong)packet.FrameSourceId.Value));
        }

        // Dispatch to the first protocol after PacketProtocol:
        // - Per-packet override (set via ParseOptions.FirstProtocol) takes priority
        // - Falls back to the stack's auto-discovered frame protocol
        ProtocolId dispatchTarget = packet.FirstProtocolOverride.IsValid
            ? packet.FirstProtocolOverride
            : stack.FrameProtocolId;

        int frameConsumed = 0;
        bool frameSucceeded = false;
        if (dispatchTarget.IsValid)
        {
            // Capture main-dispatch errors and exceptions without aborting; post-parsers
            // must run regardless of the main dispatch outcome.
            try
            {
                ParseResult dispatchResult = parentField.CallProtocol(dispatchTarget, data, in context);
                if (dispatchResult.TryGetError(out ParseError dispatchError))
                {
                    // Record as a packet-level error and continue to post-parsers.
                    packet.SetError(dispatchError.ToString());
                }
                else if (dispatchResult.TryGetConsumed(out frameConsumed))
                {
                    frameSucceeded = true;
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) // Error policy: see Packet.MaterializeLazyField.
            {
                // Record main-dispatch exception as a packet error using the same
                // IncludeExceptionStackTrace policy as the outer parse guard (Packet.BuildCaughtExceptionText).
                // Already-appended fields stay in the tree and in the value cache (Ethernet
                // must survive a later UDP throw). Post-parsers still run.
                packet.RecordCaughtError(0, Packet.BuildCaughtExceptionText(ex, stack.IncludeExceptionStackTrace));
            }
        }

        // Run post-parsers after main dispatch, before packet.info is appended.
        // Post-parsers receive parentField (root) as their parent so their fields appear
        // as root-level siblings — identical to top-level protocol fields.
        // Errors and exceptions from individual post-parsers are recorded as packet-level
        // errors without suppressing the remaining post-parsers.
        ReadOnlySpan<PostParserInfo> postParsers = stack.PostParsers.Span;
        for (int i = 0; i < postParsers.Length; i++)
        {
            try
            {
                ParseResult postResult = parentField.CallProtocol(postParsers[i].ProtocolId, data, in context);
                if (postResult.TryGetError(out ParseError postError))
                {
                    packet.SetError(postError.ToString());
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) // Error policy: see Packet.MaterializeLazyField.
            {
                packet.RecordCaughtError(0, Packet.BuildCaughtExceptionText(ex, stack.IncludeExceptionStackTrace));
            }
        }

        // The tree can be at the regular field limit here: a dissector hit it and its error was recorded above. The two
        // trailing
        // fields of this protocol must then not throw. A throw would leave Parse and reach the outer guard of the
        // parse, which
        // treats it as an aborted parse and rolls back the index entry of a packet that was parsed. Rejected: reserving
        // two more
        // slots below the limit for every packet (it would lower the capacity of all packets for a rare case).
        // Residual: such a
        // packet has no packet.info field; Packet.Info falls back to InfoLazy.
        try
        {
            // Keep the bytes the frame protocol left over (only after a successful dispatch: after an error the
            // consumed
            // count is unknown, so no tail can be derived). The slice shares the frame memory, no copy.
            if (frameSucceeded && frameConsumed < data.Length)
            {
                context.RecordGroupPresence(_UnparsedGroupId);
                if (emitFields)
                {
                    packetContainer.Append(_UnparsedDataFieldId, FieldValue.NewBytes(data[frameConsumed..]));
                }
            }

            // After dispatch and post-parsers: append packet.info as a lazy string value.
            // Sub-protocols set Packet.InfoLazy (a LazyString) via SetPacketInfo during parsing.
            // The LazyString is stored boxed in the field value (a heap-resident reference), so its factory is not
            // evaluated here: the summary text is built only on first access via Packet.Info,
            // TryGetFieldValue("packet.info"), or any exporter that reads the field value, and packets whose info is
            // never
            // read never pay for the string. The boxed LazyString caches the result in-heap, so all copies of the
            // FieldValueData share one factory invocation.
            // The storage index is recorded so Packet.Info can read the field directly; in Skip mode this is a no-op
            // and
            // Info falls back to Packet.InfoLazy.
            if (emitFields && packet.WantsProducedField(_InfoFieldId))
            {
                MutField infoField = packetContainer.Append(_InfoFieldId, FieldValue.NewLazyString(packet.InfoLazy));
                packet.SetInfoFieldIndex(infoField.StorageIndex);
            }
        }
        catch (FieldAppendException ex)
        {
            // Uses the slot that the regular limit keeps free; when that slot is taken, the earlier limit error stands.
            packet.RecordCaughtError(0, Packet.BuildCaughtExceptionText(ex, stack.IncludeExceptionStackTrace));
        }

        // The packet protocol accounts for the whole buffer: the unconsumed tail (if any) is stored as
        // packet.unparsed_data
        // above and dispatch errors are stored as packet.error fields, so the full length is reported as consumed.
        return data.Length;
    }

    #endregion
}
