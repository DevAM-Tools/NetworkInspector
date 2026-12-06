// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core.Interfaces;

/// <summary>
/// Read-only access to the protocol stack registry.
/// <para>
/// Provides O(1) access to protocol, field, dispatch table, and setting metadata
/// by strongly-typed identifiers. Implemented by both <see cref="StackBuilder"/>
/// (during registration) and <see cref="Stack"/> (after freezing).
/// </para>
/// <para>
/// <b>Thread-safety:</b> depends on the implementation. <see cref="Stack"/> is immutable after
/// <see cref="StackBuilder.Build"/> and all members of this interface may be called from any thread;
/// <see cref="StackBuilder"/> is a single-threaded registration object and must not be read while another thread
/// registers.
/// </para>
/// </summary>
public interface IStack
{
    #region Build Diagnostics

    /// <summary>
    /// Non-fatal diagnostics produced during <see cref="StackBuilder.Build"/>.
    /// The list combines two kinds of entries:
    /// <list type="bullet">
    ///   <item><description>
    ///     <see cref="BuildCallbackWarning"/> — a <c>When*Registered</c> deferred callback that
    ///     never fired because the referenced entity was never registered.
    ///   </description></item>
    ///   <item><description>
    ///     <see cref="BuildStartupError"/> — an exception thrown by a protocol's
    ///     <see cref="IProtocol.OnStart(Stack)"/> hook.
    ///   </description></item>
    /// </list>
    /// Callers should inspect this after <see cref="StackBuilder.Build"/> and decide whether
    /// the stack is safe to use.
    /// <para>
    /// <see cref="StackBuilder"/> returns an empty memory because <see cref="StackBuilder.Build"/>
    /// has not been called yet.
    /// </para>
    /// </summary>
    ReadOnlyMemory<BuildDiagnostic> BuildDiagnostics
    {
        get;
    }

    /// <summary>
    /// The shared frame interface registry managing capture-interface registrations.
    /// </summary>
    FrameInterfaceRegistry FrameInterfaceRegistry { get; }

    /// <summary>
    /// When <see langword="true"/>, parser exception error messages include the full exception
    /// stack trace. Defaults to <see langword="false"/> to keep error messages concise in production.
    /// </summary>
    bool IncludeExceptionStackTrace { get; }

    #endregion

    #region Protocol Access

    /// <summary>Gets protocol info by ID. Returns <c>null</c> if the ID is out of range.</summary>
    /// <param name="id">The protocol id.</param>
    /// <returns>The protocol metadata, or <see langword="null"/> when <paramref name="id"/> is out of range.</returns>
    ProtocolInfo? GetProtocol(ProtocolId id);

    /// <summary>
    /// Looks up a protocol ID by name. Returns <c>null</c> if not found.
    /// A null <paramref name="name"/> throws <see cref="ArgumentNullException"/>; a name that is
    /// not registered returns <see langword="null"/>.
    /// </summary>
    /// <param name="name">The registered protocol name (exact, case-sensitive).</param>
    /// <returns>The protocol id, or <see langword="null"/> when no protocol has that name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    ProtocolId? GetProtocolId(string name);

    /// <summary>All registered protocols.</summary>
    ReadOnlyMemory<ProtocolInfo> Protocols
    {
        get;
    }

    /// <summary>Number of registered protocols.</summary>
    int ProtocolCount
    {
        get;
    }

    #endregion

    #region Field Access

    /// <summary>Gets field info by ID. Returns <c>null</c> if the ID is out of range.</summary>
    /// <param name="id">The field id.</param>
    /// <returns>The field metadata, or <see langword="null"/> when <paramref name="id"/> is out of range.</returns>
    FieldInfo? GetField(FieldId id);

    /// <summary>
    /// Looks up a canonical field ID by name. Returns <c>null</c> if not found.
    /// A null <paramref name="name"/> throws <see cref="ArgumentNullException"/>; a name that is
    /// not registered returns <see langword="null"/>.
    /// <para>
    /// Field alias names (e.g., <c>"eth.addr"</c>, <c>"ip.addr"</c>, <c>"udp.port"</c>) are
    /// <b>never</b> resolved by this method by design; the canonical field namespace and the
    /// alias namespace are independent. Use <see cref="GetFieldAliasGroupId(string)"/> to
    /// resolve alias names. This separation keeps indexing and per-packet
    /// field-lookup paths on canonical fields only and never accidentally observes an alias
    /// fallback.
    /// </para>
    /// </summary>
    /// <param name="name">The canonical field name (exact, case-sensitive); an alias name is not found.</param>
    /// <returns>The field id, or <see langword="null"/> when no canonical field has that name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    FieldId? GetFieldId(string name);

    /// <summary>All registered fields.</summary>
    ReadOnlyMemory<FieldInfo> Fields
    {
        get;
    }

    /// <summary>Number of registered fields.</summary>
    int FieldCount
    {
        get;
    }

    /// <summary>
    /// Gets the index group assigned to a field. Returns <see cref="IndexGroupId.Invalid"/> if the field has no group
    /// or the ID is out of range, so callers that need to tell the two apart must check the field ID first.
    /// </summary>
    /// <param name="fieldId">The field id.</param>
    /// <returns>The index group id, or <see cref="IndexGroupId.Invalid"/> when the field has no group or the id is out
    /// of range.</returns>
    IndexGroupId GetFieldIndexGroup(FieldId fieldId);

    #endregion

    #region Field Alias Group Access

    /// <summary>
    /// Gets field alias group info by ID. Returns <c>null</c> if the ID is out of range.
    /// <para>
    /// Alias groups expose any-match semantics for protocol fields (e.g., <c>"eth.addr"</c>
    /// resolves to <c>{ eth.dst, eth.src }</c>) as metadata only; canonical lookup via
    /// <see cref="GetFieldId(string)"/> is unaffected and never resolves alias names.
    /// </para>
    /// </summary>
    /// <param name="id">The alias group id.</param>
    /// <returns>The alias group metadata, or <see langword="null"/> when <paramref name="id"/> is out of
    /// range.</returns>
    FieldAliasGroupInfo? GetFieldAliasGroup(FieldAliasGroupId id);

    /// <summary>
    /// Looks up a field alias group ID by name. Returns <c>null</c> if not found.
    /// A null <paramref name="name"/> throws <see cref="ArgumentNullException"/>; a name that is
    /// not registered returns <see langword="null"/>.
    /// </summary>
    /// <param name="name">The alias name (exact, case-sensitive).</param>
    /// <returns>The alias group id, or <see langword="null"/> when no alias group has that name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    FieldAliasGroupId? GetFieldAliasGroupId(string name);

    /// <summary>All registered field alias groups.</summary>
    ReadOnlyMemory<FieldAliasGroupInfo> FieldAliasGroups
    {
        get;
    }

    /// <summary>Number of registered field alias groups.</summary>
    int FieldAliasGroupCount
    {
        get;
    }

    #endregion

    #region Index Group Access

    /// <summary>Gets index group info by ID. Returns <c>null</c> if the ID is out of range.</summary>
    /// <param name="id">The index group id.</param>
    /// <returns>The index group metadata, or <see langword="null"/> when <paramref name="id"/> is out of
    /// range.</returns>
    IndexGroupInfo? GetIndexGroup(IndexGroupId id);

    /// <summary>
    /// Looks up an index group ID by name. Returns <c>null</c> if not found.
    /// A null <paramref name="name"/> throws <see cref="ArgumentNullException"/>; a name that is
    /// not registered returns <see langword="null"/>.
    /// </summary>
    /// <param name="name">The index group name (exact, case-sensitive).</param>
    /// <returns>The index group id, or <see langword="null"/> when no group has that name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    IndexGroupId? GetIndexGroupId(string name);

    /// <summary>All registered index groups.</summary>
    ReadOnlyMemory<IndexGroupInfo> IndexGroups
    {
        get;
    }

    /// <summary>Number of registered index groups.</summary>
    int IndexGroupCount
    {
        get;
    }

    #endregion

    #region Protocol Table Access

    /// <summary>Gets protocol table info by ID. Returns <c>null</c> if the ID is out of range.</summary>
    /// <param name="id">The protocol table id.</param>
    /// <returns>The table metadata, or <see langword="null"/> when <paramref name="id"/> is out of range.</returns>
    ProtocolTableInfo? GetProtocolTableInfo(ProtocolTableId id);

    /// <summary>
    /// Looks up a protocol table ID by name. Returns <c>null</c> if not found.
    /// A null <paramref name="name"/> throws <see cref="ArgumentNullException"/>; a name that is
    /// not registered returns <see langword="null"/>.
    /// </summary>
    /// <param name="name">The protocol table name (exact, case-sensitive).</param>
    /// <returns>The table id, or <see langword="null"/> when no table has that name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    ProtocolTableId? GetProtocolTableId(string name);

    /// <summary>All registered protocol tables.</summary>
    ReadOnlyMemory<ProtocolTableInfo> ProtocolTableInfos
    {
        get;
    }

    /// <summary>Number of registered protocol tables.</summary>
    int ProtocolTableCount
    {
        get;
    }

    #endregion

    #region Post-Parser Access

    /// <summary>
    /// All registered post-parsers, sorted in the order they will be executed at runtime.
    /// <para>
    /// Sort key: <see cref="PostParserInfo.Priority"/> ascending (lower values first),
    /// then <see cref="PostParserInfo.Id"/> ascending (registration order) as a stable
    /// tie-breaker. The builder keeps the list in this order and <see cref="StackBuilder.Build"/> sorts it
    /// once more, so the final order never depends on how the list was filled; no sorting occurs in the parse hot path.
    /// </para>
    /// <para>
    /// Execution lifecycle: post-parsers run after the main protocol dispatch on every packet,
    /// before <c>packet.info</c> is appended and before the packet is sealed. Each post-parser
    /// receives the packet root field as its parent, identical to how <see cref="PacketProtocol"/>
    /// calls top-level sub-protocols.
    /// </para>
    /// <para>
    /// Error policy: a <see cref="ParseResult"/> error or exception from any post-parser is
    /// recorded as a packet-level error; the remaining post-parsers always continue executing.
    /// </para>
    /// </summary>
    ReadOnlyMemory<PostParserInfo> PostParsers
    {
        get;
    }

    /// <summary>Number of registered post-parsers.</summary>
    int PostParserCount
    {
        get;
    }

    #endregion

    #region Heuristic Table Access

    /// <summary>Gets heuristic table info by ID. Returns <c>null</c> if the ID is out of range.</summary>
    /// <param name="id">The heuristic table id.</param>
    /// <returns>The table metadata, or <see langword="null"/> when <paramref name="id"/> is out of range.</returns>
    HeuristicProtocolTableInfo? GetHeuristicProtocolTableInfo(HeuristicProtocolTableId id);

    /// <summary>
    /// Looks up a heuristic table ID by name. Returns <c>null</c> if not found.
    /// A null <paramref name="name"/> throws <see cref="ArgumentNullException"/>; a name that is
    /// not registered returns <see langword="null"/>.
    /// </summary>
    /// <param name="name">The heuristic table name (exact, case-sensitive).</param>
    /// <returns>The table id, or <see langword="null"/> when no heuristic table has that name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    HeuristicProtocolTableId? GetHeuristicProtocolTableId(string name);

    /// <summary>All registered heuristic protocol tables.</summary>
    ReadOnlyMemory<HeuristicProtocolTableInfo> HeuristicProtocolTableInfos
    {
        get;
    }

    /// <summary>Number of registered heuristic protocol tables.</summary>
    int HeuristicProtocolTableCount
    {
        get;
    }

    #endregion

    #region Settings Access

    /// <summary>
    /// Zero-allocation read-only view of the settings manager.
    /// Keep the compile-time type as <see cref="ReadOnlySettingsManagerView"/> or pass it to a
    /// generic <c>where TSettings : IReadOnlySettingsManager</c> API. Assigning this value to
    /// <see cref="IReadOnlySettingsManager"/> boxes.
    /// </summary>
    ReadOnlySettingsManagerView Settings
    {
        get;
    }

    #endregion

    #region Stream Reassembly

    /// <summary>
    /// Gets the stream reassembly configuration for a protocol, if any.
    /// Returns <c>null</c> if the protocol has no reassembly config registered.
    /// </summary>
    /// <param name="protocolId">The protocol to query.</param>
    /// <returns>The configuration, or <see langword="null"/> when the protocol registered none.</returns>
    StreamReassemblyConfig? GetStreamReassemblyConfig(ProtocolId protocolId);

    #endregion

    #region Dispatch Helpers

    /// <summary>
    /// Returns all <see cref="ProtocolId"/> values registered for <paramref name="key"/> in
    /// the specified u64-keyed dispatch table, or an empty span if the table does not exist,
    /// is not u64-keyed, or has no entry for that key.
    /// <para>
    /// Intended for per-packet "identify without dispatching" use cases — for example to check
    /// which protocols own a port before deciding whether stream reassembly applies.
    /// For hot-path dispatch, build delegate caches once in <see cref="IProtocol.OnStart"/> using
    /// the table-entry iterators (<see cref="Stack.GetU64TableEntries"/> etc.).
    /// </para>
    /// </summary>
    /// <param name="tableId">The u64-keyed dispatch table.</param>
    /// <param name="key">The key to look up.</param>
    /// <returns>The protocols registered for the key in registration order; empty when there are none. A view into the
    /// stack's data.</returns>
    ReadOnlySpan<ProtocolId> GetProtocolsFromU64ProtocolTable(ProtocolTableId tableId, ulong key);

    /// <summary>
    /// Returns all <see cref="ProtocolId"/> values registered for <paramref name="key"/> in
    /// the specified string-keyed dispatch table, or an empty span if the table does not exist,
    /// is not string-keyed, or has no entry for that key.
    /// <para>
    /// Intended for per-packet "identify without dispatching" use cases.
    /// For hot-path dispatch, build delegate caches once in <see cref="IProtocol.OnStart"/> using
    /// the table-entry iterators (<see cref="Stack.GetStringTableEntries"/> etc.).
    /// </para>
    /// </summary>
    /// <param name="tableId">The string-keyed dispatch table.</param>
    /// <param name="key">The key to look up.</param>
    /// <returns>The protocols registered for the key in registration order; empty when there are none. A view into the
    /// stack's data.</returns>
    ReadOnlySpan<ProtocolId> GetProtocolsFromStringProtocolTable(ProtocolTableId tableId, string key);

    /// <summary>
    /// Returns all <see cref="ProtocolId"/> values registered for <paramref name="key"/> in
    /// the specified bytes-keyed dispatch table, or an empty span if the table does not exist,
    /// is not bytes-keyed, or has no entry for that key.
    /// <para>
    /// Intended for per-packet "identify without dispatching" use cases.
    /// For hot-path dispatch, build delegate caches once in <see cref="IProtocol.OnStart"/> using
    /// the table-entry iterators (<see cref="Stack.GetBytesTableEntries"/> etc.).
    /// </para>
    /// </summary>
    /// <param name="tableId">The bytes-keyed dispatch table.</param>
    /// <param name="key">The key to look up.</param>
    /// <returns>The protocols registered for the key in registration order; empty when there are none. A view into the
    /// stack's data.</returns>
    ReadOnlySpan<ProtocolId> GetProtocolsFromBytesProtocolTable(ProtocolTableId tableId, BytesKey key);

    /// <summary>
    /// Returns all <see cref="ProtocolId"/> values registered for <paramref name="key"/> in
    /// the specified bool-keyed dispatch table, or an empty span if the table does not exist,
    /// is not bool-keyed, or has no entry for that key.
    /// <para>
    /// Intended for per-packet "identify without dispatching" use cases.
    /// For hot-path dispatch, build delegate caches once in <see cref="IProtocol.OnStart"/> using
    /// the table-entry iterators (<see cref="Stack.GetBoolTableEntries"/> etc.).
    /// </para>
    /// </summary>
    /// <param name="tableId">The bool-keyed dispatch table.</param>
    /// <param name="key">The key to look up.</param>
    /// <returns>The protocols registered for the key in registration order; empty when there are none. A view into the
    /// stack's data.</returns>
    ReadOnlySpan<ProtocolId> GetProtocolsFromBoolProtocolTable(ProtocolTableId tableId, bool key);

    /// <summary>
    /// Returns all <see cref="ProtocolId"/> values registered in the specified Any-keyed
    /// dispatch table, or an empty span if the table does not exist or is not Any-keyed.
    /// <para>
    /// Intended for per-packet "identify without dispatching" use cases.
    /// For hot-path dispatch, build delegate caches once in <see cref="IProtocol.OnStart"/> using
    /// <see cref="Stack.GetAnyTableProtocolIds"/>.
    /// </para>
    /// </summary>
    /// <param name="tableId">The Any-keyed dispatch table.</param>
    /// <returns>The protocols registered in the table in registration order; empty when there are none. A view into the
    /// stack's data.</returns>
    ReadOnlySpan<ProtocolId> GetProtocolsFromAnyProtocolTable(ProtocolTableId tableId);

    /// <summary>
    /// Runs all registered heuristic parsers in the given heuristic dispatch table against
    /// <paramref name="data"/> and returns the <see cref="ProtocolId"/> of the first match,
    /// or reports no match when the table does not exist or no parser matches.
    /// <para>
    /// Intended for per-packet use in protocols that need to cache the detected protocol ID
    /// on connection state before dispatching.
    /// </para>
    /// </summary>
    /// <param name="tableId">The heuristic table; an unknown id finds nothing.</param>
    /// <param name="data">The bytes to test.</param>
    /// <param name="protocolId">The matching protocol on success; <see cref="ProtocolId.Invalid"/> otherwise.</param>
    /// <returns><see langword="true"/> when a parser matched; <see langword="false"/> when the table does not exist or
    /// nothing matched.</returns>
    bool TryMatchHeuristic(HeuristicProtocolTableId tableId, ReadOnlyMemory<byte> data, out ProtocolId protocolId);

    /// <summary>
    /// Resolves a <see cref="ProtocolId"/> to its concrete <see cref="ParseDelegate"/>.
    /// The returned delegate targets <see cref="IProtocol.Parse"/>. Prefer
    /// <see cref="MutField.CallProtocol"/> so invalid ids return <see cref="ParseError"/>
    /// instead of skipping the invoke.
    /// <para>
    /// <b>Do not call per packet.</b> The returned delegate is stable for the lifetime of
    /// the stack.
    /// </para>
    /// </summary>
    /// <param name="id">The protocol id.</param>
    /// <returns>The delegate, or <see langword="null"/> when the id is invalid or the protocol has no parse
    /// delegate.</returns>
    ParseDelegate? ResolveParseDelegate(ProtocolId id);

    #endregion

    #region Table Entry Iterators

    /// <summary>
    /// Iterates all registered u64 key → protocol-ID entries in the given dispatch table.
    /// Returns <see langword="null"/> if the table does not exist or is not a u64-keyed table.
    /// <para>
    /// Intended for one-time use in <see cref="IProtocol.OnStart"/> to build pre-computed
    /// dispatch caches. Each returned <see cref="ReadOnlyMemory{T}"/> contains the ordered list
    /// of <see cref="ProtocolId"/> values registered for that key (usually one entry).
    /// </para>
    /// </summary>
    /// <param name="tableId">The u64-keyed dispatch table.</param>
    /// <returns>The entries, or <see langword="null"/> when the table does not exist or is not u64-keyed.</returns>
    IEnumerable<KeyValuePair<ulong, ReadOnlyMemory<ProtocolId>>>? GetU64TableEntries(ProtocolTableId tableId);

    /// <summary>
    /// Iterates all registered string key → protocol-ID entries in the given dispatch table.
    /// Returns <see langword="null"/> if the table does not exist or is not a string-keyed table.
    /// <para>
    /// Intended for one-time use in <see cref="IProtocol.OnStart"/> to build pre-computed
    /// dispatch caches.
    /// </para>
    /// </summary>
    /// <param name="tableId">The string-keyed dispatch table.</param>
    /// <returns>The entries, or <see langword="null"/> when the table does not exist or is not string-keyed.</returns>
    IEnumerable<KeyValuePair<string, ReadOnlyMemory<ProtocolId>>>? GetStringTableEntries(ProtocolTableId tableId);

    /// <summary>
    /// Iterates all registered bytes key → protocol-ID entries in the given dispatch table.
    /// Returns <see langword="null"/> if the table does not exist or is not a bytes-keyed table.
    /// <para>
    /// Intended for one-time use in <see cref="IProtocol.OnStart"/> to build pre-computed
    /// dispatch caches.
    /// </para>
    /// </summary>
    /// <param name="tableId">The bytes-keyed dispatch table.</param>
    /// <returns>The entries, or <see langword="null"/> when the table does not exist or is not bytes-keyed.</returns>
    IEnumerable<KeyValuePair<BytesKey, ReadOnlyMemory<ProtocolId>>>? GetBytesTableEntries(ProtocolTableId tableId);

    /// <summary>
    /// Iterates the bool keys (<c>false</c>, <c>true</c>) of the given dispatch table,
    /// returning only keys with at least one registered protocol.
    /// Returns <see langword="null"/> if the table does not exist or is not a bool-keyed table.
    /// <para>
    /// Intended for one-time use in <see cref="IProtocol.OnStart"/> to build pre-computed
    /// dispatch caches.
    /// </para>
    /// </summary>
    /// <param name="tableId">The bool-keyed dispatch table.</param>
    /// <returns>The entries, or <see langword="null"/> when the table does not exist or is not bool-keyed.</returns>
    IEnumerable<KeyValuePair<bool, ReadOnlyMemory<ProtocolId>>>? GetBoolTableEntries(ProtocolTableId tableId);

    /// <summary>
    /// Returns all protocol IDs registered in the given Any-keyed dispatch table.
    /// Returns <see langword="null"/> if the table does not exist or is not an Any-keyed table.
    /// <para>
    /// Intended for one-time use in <see cref="IProtocol.OnStart"/> to build pre-computed
    /// dispatch caches.
    /// </para>
    /// </summary>
    /// <param name="tableId">The Any-keyed dispatch table.</param>
    /// <returns>The protocol ids in registration order, or <see langword="null"/> when the table does not exist or is
    /// not Any-keyed.</returns>
    ReadOnlyMemory<ProtocolId>? GetAnyTableProtocolIds(ProtocolTableId tableId);

    #endregion
}
