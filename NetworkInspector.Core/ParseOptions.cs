// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core;

/// <summary>
/// One observer and the fields it receives for a single parse.
/// </summary>
/// <remarks>
/// <para>
/// The default watch is <see cref="FieldWatch.None"/>, which accepts nothing.
/// A null <see cref="Observer"/> makes <c>Packet.TryParse</c> throw <see cref="ArgumentException"/> before the packet
/// is
/// created or mutated; it is a caller bug and not a <see cref="ParseFailure"/> code.
/// </para>
/// <para><b>Thread-safety:</b> a readonly struct. The observer it points at is not thread-safe.</para>
/// </remarks>
public readonly struct ParseObserver
{
    /// <summary>The observer called for this parse. Null makes <c>Packet.TryParse</c> throw before the parse
    /// starts.</summary>
    public IFieldObserver? Observer { get; init; }

    /// <summary>Which fields <see cref="Observer"/> receives. Default is <see cref="FieldWatch.None"/>.</summary>
    public FieldWatch Watch { get; init; }

    /// <summary>
    /// Fields whose custom text and gated custom representation the dissectors build in a parse without field tree.
    /// Default
    /// <see cref="FieldWatch.None"/>: nothing is built for this observer. A tree parse builds texts anyway.
    /// <para>
    /// <b>Why separate from <see cref="Watch"/>:</b> building text costs formatting work, and many observers (filters)
    /// need
    /// values only. An exporter that writes display texts sets this to exactly the fields it exports, so a tree-free
    /// parse
    /// formats the texts of those fields and of nothing else.
    /// </para>
    /// </summary>
    public FieldWatch DisplayText { get; init; }
}

/// <summary>
/// Choices for one parse that are not the frame, the packet id, or the recycle packet.
/// </summary>
/// <remarks>
/// <para>
/// A readonly struct passed <c>in</c>, so the parse does not allocate an options object and does
/// not copy this value when the caller passes it by reference. <c>with</c> copies the struct and
/// does not copy the observer memory or a watch bitset.
/// </para>
/// <para>
/// The default value keeps a field tree because <see cref="FieldTreeMode.Build"/> is 0.
/// A null <see cref="FirstProtocol"/> means the stack's packet protocol.
/// <see cref="ProtocolId"/> default is a real protocol id and is not the absent sentinel.
/// A null <see cref="Index"/> does not record presence. A null <see cref="Cache"/> does not record
/// values. An empty <see cref="Observers"/> memory does not call a watch.
/// </para>
/// <para>
/// The primary constructor creates parse choices; omitted arguments match a build parse with no cache, index, or watch.
/// </para>
/// <para><b>Thread-safety:</b> a readonly struct. The cache, index, and observers it references have their own
/// contracts.</para>
/// </remarks>
/// <param name="fieldTree">Whether the parse writes the field tree. Default builds it.</param>
/// <param name="cache">Value cache the parse fills, or null to record nothing.</param>
/// <param name="recordOnReplay">Whether a replay of an already first-parsed id also writes
/// <paramref name="cache"/>.</param>
/// <param name="index">Packet index the parse fills, or null to record no presence.</param>
/// <param name="firstProtocol">Protocol dispatched after the packet protocol, or null for the stack default.</param>
/// <param name="observers">Observers called during the parse; empty means no watch calls. The caller keeps the memory
/// alive.</param>
public readonly struct ParseOptions(
    FieldTreeMode fieldTree = FieldTreeMode.Build,
    ValueCache? cache = null,
    bool recordOnReplay = false,
    PacketIndex? index = null,
    ProtocolId? firstProtocol = null,
    ReadOnlyMemory<ParseObserver> observers = default)
{
    /// <summary>Whether this parse writes the field tree. Default is <see cref="FieldTreeMode.Build"/>.</summary>
    public FieldTreeMode FieldTree { get; init; } = fieldTree;

    /// <summary>Value cache filled by this parse, or null to record nothing.</summary>
    public ValueCache? Cache { get; init; } = cache;

    /// <summary>
    /// When true, a replay of an already first-parsed id still writes <see cref="Cache"/>. By default a replay does not
    /// write the cache; the session pull-fill path sets this to fill a cache from replayed packets.
    /// </summary>
    public bool RecordOnReplay { get; init; } = recordOnReplay;

    /// <summary>Packet index filled by this parse, or null to record no presence.</summary>
    public PacketIndex? Index { get; init; } = index;

    /// <summary>Protocol dispatched after the packet protocol, or null for the stack default.</summary>
    public ProtocolId? FirstProtocol { get; init; } = firstProtocol;

    /// <summary>
    /// Observers for this parse. The caller keeps the memory alive for the call and may reuse it.
    /// Empty means no watch calls.
    /// </summary>
    public ReadOnlyMemory<ParseObserver> Observers { get; init; } = observers;
}
