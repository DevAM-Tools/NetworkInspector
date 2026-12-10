// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Protocols;

public sealed partial class UdpProtocol
{
    #region Effect types

    /// <summary>
    /// Immutable UDP stream assignment recorded during the first parse of a packet so that every
    /// later parse of the same packet id can replay it without touching the stream tracker.
    /// </summary>
    /// <remarks>
    /// A full stream table (<c>udp.max_tracked_streams</c>) is recorded as <see cref="LimitReached"/>, whose index is
    /// <see cref="uint.MaxValue"/>: the tracker caps its entries at <see cref="int.MaxValue"/>, so that value is never
    /// a real
    /// stream index.
    /// </remarks>
    public readonly record struct StreamEffect(uint StreamIndex)
    {
        /// <summary>The effect of a datagram that got no stream index because the stream table was full.</summary>
        public static StreamEffect LimitReached => new(uint.MaxValue);

        /// <summary>Whether this effect records a full stream table instead of a stream index.</summary>
        public bool IsLimitReached => StreamIndex == uint.MaxValue;
    }

    #endregion

    #region Effect store (protocol-owned, keyed by (PacketId, LayerKey))

    /// <summary>
    /// Stream indices recorded during first parses. Sparse: only packets where UDP actually ran get
    /// an entry. Layer key is <see cref="MutField.TryGetEffectLayerKey"/> at the parse call.
    /// <para>
    /// <b>Thread-safety:</b> single ordered first-parse writer; lock-free readers once the entry is
    /// published. Lifetime is bound to this protocol instance and therefore to its
    /// <see cref="Stack"/> — a stack swap creates fresh protocol instances with empty stores.
    /// </para>
    /// </summary>
    private readonly EffectStore<StreamEffect> _Effects = new();

    /// <summary>
    /// First parse versus replay for this protocol (<see cref="IngestGate"/>). Only the ordered first-parse path, which
    /// the
    /// session serializes under its parse lock, enters a scope; the outermost scope raises the watermark after the
    /// effect
    /// slots of that packet were written, so a reader that observes the raised watermark also observes the effects
    /// (release/acquire). The protocol can be entered again while the same packet is still parsed (nested layers, for
    /// example
    /// tunnels); only the outermost scope raises the watermark, otherwise a further layer of the same packet would look
    /// like a
    /// replay and find no recorded effect.
    /// </summary>
    private readonly IngestGate _Gate = new();

    #endregion

    #region Effect store access

    /// <summary>Records the stream effect of one UDP layer during its first parse.</summary>
    private void _RecordStreamEffect(PacketId id, ulong layerKey, StreamEffect effect) =>
        _Effects.Record(id.Value, layerKey, effect);

    /// <summary>
    /// Reads the stream effect recorded for the given layer.
    /// Returns <see langword="false"/> when no first parse recorded an effect for it, which makes
    /// the caller degrade to a stateless path instead of touching the tracker.
    /// </summary>
    private bool _TryGetStreamEffect(PacketId id, ulong layerKey, out StreamEffect effect) =>
        _Effects.TryGet(id.Value, layerKey, out effect);

    #endregion
}
