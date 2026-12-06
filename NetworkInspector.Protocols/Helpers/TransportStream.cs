// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Protocols.Helpers;

/// <summary>
/// What a transport layer (TCP or UDP) knows about its stream identity at parse time. Exactly one state holds per
/// layer,
/// and each state shows exactly one field (see <see cref="TransportStreamFields.Append"/>).
/// </summary>
internal enum TransportStreamState : byte
{
    /// <summary>The tracker assigned a stream index (first parse), or the recorded effect holds one (replay).</summary>
    Tracked = 0,

    /// <summary>The stream table was full when the first parse asked for a new index; the layer has no index.</summary>
    TableFull = 1,

    /// <summary>No enclosing IPv4/IPv6 layer was found, so no connection key exists and no index can be
    /// assigned.</summary>
    NoIpLayer = 2,

    /// <summary>
    /// A replay found no effect recorded for this layer, so the index the first parse assigned (if any) is unknown. The
    /// tracker is never asked on a replay: it has moved on and belongs to the ingest thread.
    /// </summary>
    NotRecorded = 3,
}

/// <summary>The stream identity of one transport layer: a state and, for <see cref="TransportStreamState.Tracked"/>,
/// its index.</summary>
/// <param name="State">What is known about the stream.</param>
/// <param name="Index">The 0-based stream index; meaningful only when <paramref name="State"/> is
/// <see cref="TransportStreamState.Tracked"/>.</param>
/// <seealso cref="TransportStreamFields"/>
internal readonly record struct TransportStream(TransportStreamState State, uint Index)
{
    #region States

    /// <summary>The layer has no index because the stream table was full.</summary>
    public static TransportStream TableFull => new(TransportStreamState.TableFull, 0);

    /// <summary>The layer has no index because no enclosing IP layer exists.</summary>
    public static TransportStream NoIpLayer => new(TransportStreamState.NoIpLayer, 0);

    /// <summary>The layer is a replay without a recorded effect; its index is unknown.</summary>
    public static TransportStream NotRecorded => new(TransportStreamState.NotRecorded, 0);

    /// <summary>Creates the identity of a tracked layer.</summary>
    /// <param name="index">The stream index the tracker assigned or the effect recorded.</param>
    /// <returns>A <see cref="TransportStreamState.Tracked"/> identity with <paramref name="index"/>.</returns>
    public static TransportStream Tracked(uint index) => new(TransportStreamState.Tracked, index);

    /// <summary>Whether the layer has a stream index and therefore per-connection state.</summary>
    public bool IsTracked => State == TransportStreamState.Tracked;

    #endregion
}

/// <summary>
/// The stream identity fields of one transport protocol and the one rule that shows them, so TCP and UDP present every
/// state
/// the same way: a known index as <c>{proto}.stream</c>, every other state as one named error field and never as a
/// guessed
/// index. Built once per stack in the protocol's start hook, after the field ids are registered; immutable afterwards.
/// </summary>
/// <param name="streamField">The <c>{proto}.stream</c> field.</param>
/// <param name="streamGroup">The index group of <paramref name="streamField"/>.</param>
/// <param name="tableFullField">The <c>{proto}.error.stream_limit</c> field.</param>
/// <param name="tableFullText">The hit text of the stream table limit; it names the setting of the protocol.</param>
/// <param name="noIpField">The <c>{proto}.error.no_ip</c> field.</param>
/// <param name="notRecordedField">The <c>{proto}.error.stream_unknown</c> field.</param>
/// <param name="errorGroup">The index group of the three error fields.</param>
/// <remarks>Thread safety: immutable; safe to share between parsing threads.</remarks>
/// <seealso cref="TransportStream"/>
internal sealed class TransportStreamFields(
    FieldId streamField,
    IndexGroupId streamGroup,
    FieldId tableFullField,
    string tableFullText,
    FieldId noIpField,
    FieldId notRecordedField,
    IndexGroupId errorGroup)
{
    #region Shown texts

    /// <summary>Text of the <c>{proto}.error.no_ip</c> field; the same for every transport.</summary>
    private const string _NoIpText = "No enclosing IPv4/IPv6 layer found for stream tracking";

    /// <summary>Text of the <c>{proto}.error.stream_unknown</c> field; the same for every transport.</summary>
    private const string _NotRecordedText =
        "Stream index unknown: this is a re-parse, and the first parse recorded no stream for this layer";

    #endregion

    #region Field output

    /// <summary>
    /// Appends the one field that shows <paramref name="stream"/> to <paramref name="parent"/> and records its index
    /// group.
    /// Parse only (it records presence); a lazy populator never calls it.
    /// </summary>
    /// <param name="parent">The field that receives the stream identity (a sibling of the protocol container).</param>
    /// <param name="context">The parse context that records the index group.</param>
    /// <param name="stream">The stream identity of the layer.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="stream"/> has an undefined state (a bug in the
    /// caller).</exception>
    public void Append(in MutField parent, in ParseContext context, TransportStream stream)
    {
        // Invariant: only a tracked layer shows {proto}.stream. Any other state shows a named error instead of an
        // index, so a
        // filter such as "tcp.stream == 0" never matches a layer whose stream is unknown.
        switch (stream.State)
        {
            case TransportStreamState.Tracked:
                parent.Append(streamField, FieldValue.NewU64(stream.Index));
                context.RecordGroupPresence(streamGroup);
                break;
            case TransportStreamState.TableFull:
                parent.Append(tableFullField, FieldValue.NewString(tableFullText));
                context.RecordGroupPresence(errorGroup);
                break;
            case TransportStreamState.NoIpLayer:
                parent.Append(noIpField, FieldValue.NewString(_NoIpText));
                context.RecordGroupPresence(errorGroup);
                break;
            case TransportStreamState.NotRecorded:
                parent.Append(notRecordedField, FieldValue.NewString(_NotRecordedText));
                context.RecordGroupPresence(errorGroup);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(stream), stream.State, "Undefined transport stream state.");
        }
    }

    #endregion
}
