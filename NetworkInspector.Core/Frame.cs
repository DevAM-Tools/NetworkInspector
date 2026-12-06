// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core;

/// <summary>
/// Represents a single captured network frame with metadata and raw data.
/// Comparable by <see cref="FrameId"/>.
/// <para>
/// Frames are created exclusively via the <see cref="Create"/> factory method, which
/// validates that a valid <see cref="FrameInterfaceId"/> is registered in the
/// <see cref="FrameInterfaceRegistry"/>. The registry reference is mandatory and enables
/// <see cref="Packet"/> to validate at construction time that the frame and the protocol
/// stack share the same registry (a single reference-equality check on the hot path).
/// </para>
/// <para>
/// <b>Default value:</b> <c>default(Frame)</c> is the <see cref="Invalid"/> sentinel.
/// Reading <see cref="Registry"/>, <see cref="Length"/>, <see cref="IsEmpty"/>,
/// <see cref="Data"/>, <see cref="LinkType"/>, <see cref="InterfaceId"/>, <see cref="Id"/>,
/// <see cref="Timestamp"/> or <see cref="HasInterface"/> on a default-initialised frame
/// throws <see cref="InvalidOperationException"/>. Use <see cref="IsValid"/> to test for
/// the sentinel before access.
/// </para>
/// <para>
/// <b>Equality contract:</b> <see cref="Equals(Frame)"/>, <see cref="operator=="/>, ordering,
/// and <see cref="GetHashCode"/> compare <see cref="IsValid"/> then <see cref="FrameId"/> —
/// not <see cref="Data"/>, <see cref="Timestamp"/>, <see cref="LinkType"/>, or
/// <see cref="InterfaceId"/>. Two valid frames with the same ID are equal even when their
/// payloads differ. <c>default(Frame)</c> / <see cref="Invalid"/> is not equal to a created
/// frame with <see cref="FrameId"/> 0. Two sentinels are equal to each other.
/// This matches capture pipelines where <see cref="FrameId"/> is the unique key among valid
/// frames. Use explicit field comparison when payload identity matters.
/// </para>
/// <para>
/// <b>Thread-safety:</b> <see cref="Frame"/> is an immutable value type — every field is
/// <see langword="readonly"/> and the wrapped <see cref="ReadOnlyMemory{T}"/> guarantees
/// read-only access to the payload. Instances are safe to share across any number of threads
/// without synchronization, provided the underlying byte memory is not mutated externally
/// after the frame is published.
/// </para>
/// </summary>
public readonly struct Frame : IComparable<Frame>, IEquatable<Frame>
{
    #region Configuration and state

    /// <summary>The unique frame identifier; read through <see cref="Id"/> and compared by
    /// <see cref="Equals(Frame)"/>.</summary>
    private readonly FrameId _Id;

    /// <summary>The capture timestamp; read through <see cref="Timestamp"/>.</summary>
    private readonly Timestamp _Timestamp;

    /// <summary>
    /// Zero-copy view of the captured bytes: the frame neither copies nor owns them. A source may hand out slices of a
    /// larger shared buffer (for example a frame slab), so keeping a Frame alive can keep that whole buffer alive.
    /// </summary>
    private readonly ReadOnlyMemory<byte> _Data;

    /// <summary>The link-layer header type of <see cref="_Data"/>; read through <see cref="LinkType"/>.</summary>
    private readonly LinkType _LinkType;

    /// <summary>The interface that captured the frame, or the invalid id when the source has none.</summary>
    private readonly FrameInterfaceId _InterfaceId;

    /// <summary>
    /// The mandatory registry doubles as the validity marker: Create rejects null, so a non-null registry means
    /// "created
    /// through Create" and null means default(Frame). This avoids a separate flag field and lets IsValid be one null
    /// test.
    /// </summary>
    private readonly FrameInterfaceRegistry _Registry;

    /// <summary>Creates a frame from already validated parts; the public way in is <see cref="Create"/>.</summary>
    /// <param name="id">Unique frame identifier.</param>
    /// <param name="timestamp">Capture timestamp.</param>
    /// <param name="data">Raw frame data, stored without a copy.</param>
    /// <param name="linkType">Link-layer header type of <paramref name="data"/>.</param>
    /// <param name="interfaceId">Capturing interface, or the invalid id.</param>
    /// <param name="registry">The non-null registry that owns <paramref name="interfaceId"/>; also marks the frame
    /// valid.</param>
    private Frame(
        FrameId id,
        Timestamp timestamp,
        ReadOnlyMemory<byte> data,
        LinkType linkType,
        FrameInterfaceId interfaceId,
        FrameInterfaceRegistry registry)
    {
        _Id = id;
        _Timestamp = timestamp;
        _Data = data;
        _LinkType = linkType;
        _InterfaceId = interfaceId;
        _Registry = registry;
    }

    #endregion

    #region Creation

    /// <summary>
    /// Creates a new frame, validating that a valid interface ID is registered.
    /// </summary>
    /// <param name="id">Unique frame identifier.</param>
    /// <param name="timestamp">Capture timestamp.</param>
    /// <param name="data">Raw frame data (zero-copy view).</param>
    /// <param name="linkType">Link-layer header type.</param>
    /// <param name="interfaceId">
    /// Interface that captured this frame. When <see cref="FrameInterfaceId.IsValid"/> is
    /// <see langword="true"/>, the ID must be registered in <paramref name="registry"/>.
    /// <see cref="FrameInterfaceId.Invalid"/> is allowed without registry validation.
    /// </param>
    /// <param name="registry">
    /// The <see cref="FrameInterfaceRegistry"/> that owns <paramref name="interfaceId"/>.
    /// Must not be <see langword="null"/>.
    /// </param>
    /// <returns>
    /// A <see cref="ParseResult{T}"/> containing the new frame on success,
    /// or a <see cref="ParseError"/> if <paramref name="interfaceId"/> is valid but not
    /// registered.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="registry"/> is <see langword="null"/> (a caller
    /// bug).</exception>
    /// <remarks>
    /// <paramref name="id"/>, <paramref name="timestamp"/>, <paramref name="data"/> and <paramref name="linkType"/> are
    /// stored
    /// as given and not validated here (<paramref name="id"/> may even be <see cref="FrameId.Invalid"/>). An
    /// unregistered
    /// interface is an expected failure and is therefore returned as a <see cref="ParseError"/>, not thrown.
    /// </remarks>
    public static ParseResult<Frame> Create(
        FrameId id,
        Timestamp timestamp,
        ReadOnlyMemory<byte> data,
        LinkType linkType,
        FrameInterfaceId interfaceId,
        FrameInterfaceRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        // Validate: a valid interface ID must exist in the registry. FrameInterfaceId.Invalid is accepted without a
        // lookup
        // (a frame may come from a source that has no interface concept).
        if (interfaceId.IsValid && registry.Get(interfaceId) is null)
        {
            return ParseError.Custom("frame",
                Invariant($"Interface ID {interfaceId} is not registered in the FrameInterfaceRegistry"));
        }

        return new Frame(id, timestamp, data, linkType, interfaceId, registry);
    }

    #endregion

    #region Frame data access

    /// <summary>
    /// Whether this frame is a valid, non-default instance produced via <see cref="Create"/>.
    /// Returns <see langword="false"/> for <c>default(Frame)</c> / <see cref="Invalid"/>.
    /// </summary>
    public bool IsValid
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _Registry is not null;
    }

    /// <summary>The default-initialised frame sentinel. <see cref="IsValid"/> is <see langword="false"/>.</summary>
    public static Frame Invalid => default;

    /// <summary>Unique frame identifier.</summary>
    /// <exception cref="InvalidOperationException">The frame is the default sentinel.</exception>
    public FrameId Id
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            _ThrowIfInvalid();
            return _Id;
        }
    }

    /// <summary>Capture timestamp.</summary>
    /// <exception cref="InvalidOperationException">The frame is the default sentinel.</exception>
    public Timestamp Timestamp
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            _ThrowIfInvalid();
            return _Timestamp;
        }
    }

    /// <summary>
    /// Raw frame data (zero-copy view). The bytes are shared with the capture source and must not be mutated; the view
    /// may be
    /// a slice of a larger buffer, so a held frame can keep that buffer alive.
    /// </summary>
    /// <exception cref="InvalidOperationException">The frame is the default sentinel.</exception>
    public ReadOnlyMemory<byte> Data
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            _ThrowIfInvalid();
            return _Data;
        }
    }

    /// <summary>Link-layer header type.</summary>
    /// <exception cref="InvalidOperationException">The frame is the default sentinel.</exception>
    public LinkType LinkType
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            _ThrowIfInvalid();
            return _LinkType;
        }
    }

    /// <summary>Interface that captured this frame.</summary>
    /// <exception cref="InvalidOperationException">The frame is the default sentinel.</exception>
    public FrameInterfaceId InterfaceId
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            _ThrowIfInvalid();
            return _InterfaceId;
        }
    }

    /// <summary>Whether the frame has a valid interface assignment.</summary>
    /// <exception cref="InvalidOperationException">The frame is the default sentinel.</exception>
    public bool HasInterface
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            _ThrowIfInvalid();
            return _InterfaceId.IsValid;
        }
    }

    /// <summary>
    /// The <see cref="FrameInterfaceRegistry"/> that owns <see cref="InterfaceId"/>.
    /// Always non-null for frames created via <see cref="Create"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">The frame is the default sentinel.</exception>
    public FrameInterfaceRegistry Registry
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            _ThrowIfInvalid();
            return _Registry;
        }
    }

    /// <summary>Whether the frame data is empty.</summary>
    /// <exception cref="InvalidOperationException">The frame is the default sentinel.</exception>
    public bool IsEmpty
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            _ThrowIfInvalid();
            return _Data.IsEmpty;
        }
    }

    /// <summary>Length of the frame data in bytes.</summary>
    /// <exception cref="InvalidOperationException">The frame is the default sentinel.</exception>
    public int Length
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            _ThrowIfInvalid();
            return _Data.Length;
        }
    }

    /// <summary>
    /// Guards every property read: a default frame has no meaningful data, so reading it fails loudly instead of
    /// returning
    /// zeros.
    /// </summary>
    /// <exception cref="InvalidOperationException">The frame is the default sentinel.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void _ThrowIfInvalid()
    {
        // Only a null test is inlined into each getter; the throw itself lives in a NoInlining helper to keep getters
        // small.
        if (_Registry is null)
        {
            _ThrowDefault();
        }
    }

    /// <summary>Throw helper for <see cref="_ThrowIfInvalid"/>, kept out of line so the getters stay
    /// inlineable.</summary>
    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void _ThrowDefault() =>
        throw new InvalidOperationException("Frame is the default sentinel; create frames via Frame.Create.");

    #endregion

    #region Comparison

    /// <summary>
    /// Compares frames by <see cref="IsValid"/> then <see cref="FrameId"/> (payload and metadata are ignored).
    /// Sentinels sort before valid frames (<see langword="false"/> sorts before <see langword="true"/>).
    /// Comparison reads the stored id directly, so it works on the sentinel without throwing.
    /// </summary>
    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int CompareTo(Frame other)
    {
        int valid = IsValid.CompareTo(other.IsValid);
        if (valid != 0)
        {
            return valid;
        }

        return _Id.CompareTo(other._Id);
    }

    /// <summary>Whether <paramref name="left"/> sorts before <paramref name="right"/> (sentinel first, then by frame
    /// id).</summary>
    /// <param name="left">The first frame.</param>
    /// <param name="right">The second frame.</param>
    /// <returns><see langword="true"/> when <see cref="CompareTo(Frame)"/> of the two is negative.</returns>
    public static bool operator <(Frame left, Frame right) => left.CompareTo(right) < 0;

    /// <summary>Whether <paramref name="left"/> sorts after <paramref name="right"/> (sentinel first, then by frame
    /// id).</summary>
    /// <param name="left">The first frame.</param>
    /// <param name="right">The second frame.</param>
    /// <returns><see langword="true"/> when <see cref="CompareTo(Frame)"/> of the two is positive.</returns>
    public static bool operator >(Frame left, Frame right) => left.CompareTo(right) > 0;

    /// <summary>Whether <paramref name="left"/> sorts before or equal to <paramref name="right"/>.</summary>
    /// <param name="left">The first frame.</param>
    /// <param name="right">The second frame.</param>
    /// <returns><see langword="true"/> when <see cref="CompareTo(Frame)"/> of the two is zero or negative.</returns>
    public static bool operator <=(Frame left, Frame right) => left.CompareTo(right) <= 0;

    /// <summary>Whether <paramref name="left"/> sorts after or equal to <paramref name="right"/>.</summary>
    /// <param name="left">The first frame.</param>
    /// <param name="right">The second frame.</param>
    /// <returns><see langword="true"/> when <see cref="CompareTo(Frame)"/> of the two is zero or positive.</returns>
    public static bool operator >=(Frame left, Frame right) => left.CompareTo(right) >= 0;

    /// <summary>Whether two frames have the same validity and frame id; payload and metadata are ignored.</summary>
    /// <param name="left">The first frame.</param>
    /// <param name="right">The second frame.</param>
    /// <returns><see langword="true"/> when <see cref="Equals(Frame)"/> holds.</returns>
    public static bool operator ==(Frame left, Frame right) => left.Equals(right);

    /// <summary>Whether two frames differ in validity or frame id; payload and metadata are ignored.</summary>
    /// <param name="left">The first frame.</param>
    /// <param name="right">The second frame.</param>
    /// <returns><see langword="true"/> when <see cref="Equals(Frame)"/> does not hold.</returns>
    public static bool operator !=(Frame left, Frame right) => !left.Equals(right);

    /// <summary>Compares by <see cref="IsValid"/> then <see cref="FrameId"/> (payload and metadata are
    /// ignored).</summary>
    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(Frame other) => IsValid == other.IsValid && _Id == other._Id;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is Frame other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(IsValid, _Id);

    #endregion
}
