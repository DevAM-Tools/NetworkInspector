// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// <see cref="ISequenceState"/> for <see cref="StatefulFrameSequence{TStack,TTrailer,TInterceptor}"/>:
/// a reference to the <see cref="SessionState"/> owned by the session's pooled
/// internals plus the version that detects a disposed or re-rented session.
/// </summary>
/// <remarks>
/// Thread safety: not thread-safe; lives on the stack of the thread that drives the
/// sequence, like the owning <see cref="Session{TStack,TTrailer,TInterceptor}"/>.
/// </remarks>
internal ref struct SessionSequenceState : ISequenceState
{
    #region Session binding

    /// <summary>Session-owned state; mutated by the write walk.</summary>
    private readonly ref SessionState _State;

    /// <summary>Live version counter of the owning pooled internals.</summary>
    private readonly ref readonly uint _Version;

    /// <summary>Version captured when the sequence was created.</summary>
    private readonly uint _OpenVersion;

    /// <summary>Counters captured by <see cref="BeginPacket"/> for <see cref="RollbackPacket"/>.</summary>
    private SessionState _Snapshot;

    /// <summary>Binds the state of the session that is creating the sequence.</summary>
    /// <param name="state">The session's state inside its pooled internals; the sequence mutates it in place.</param>
    /// <param name="version">The live version counter of those internals; its current value is captured.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal SessionSequenceState(ref SessionState state, ref readonly uint version)
    {
        _State = ref state;
        _Version = ref version;
        _OpenVersion = version;
        _Snapshot = default;
    }

    #endregion

    #region Liveness, rollback and header walks

    /// <inheritdoc />
    /// <remarks>
    /// <see cref="Session{TStack,TTrailer,TInterceptor}.Dispose"/> advances the version with
    /// <see cref="Interlocked.Increment(ref uint)"/>, possibly on another thread than the one
    /// driving this sequence; the read is <see cref="Volatile.Read(ref readonly uint)"/> so the
    /// check never works from a value the JIT cached in a register.
    /// </remarks>
    public readonly bool IsSessionLive
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Volatile.Read(in _Version) == _OpenVersion;
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void BeginPacket(int payloadLength)
    {
        // The write walk adds the header sizes to this (CurrentDataLength) for the TCP layers.
        _State.CurrentPayloadLength = payloadLength;
        _Snapshot = _State;
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly void RollbackPacket() => _State = _Snapshot;

    /// <inheritdoc />
    /// <remarks>
    /// Publishes the frame's data length (headers plus payload) first, so every stateful layer
    /// learns how many bytes follow its own header (<see cref="SessionState.CurrentInnerBytes"/>).
    /// The engine checked before the walk that this sum fits an <see cref="int"/>.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly int WriteHeaders<TStack, TInterceptor>(
        in TStack values,
        scoped Span<byte> dst,
        scoped Span<int> offsets,
        scoped ref TInterceptor interceptor)
        where TStack : struct, IStackNode
        where TInterceptor : struct, IFrameInterceptor
    {
        _State.CurrentDataLength = checked(values.TotalHeaderSize + _State.CurrentPayloadLength);
        return values.WriteHeaders(dst, 0, offsets, ref interceptor, ref _State);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The segment's own data length replaces the packet's, so a stateful outer layer that
    /// depends on the carried size sees the segment it writes.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly void RewriteOuterHeaders<TStack>(
        in TStack values,
        scoped Span<byte> frame,
        scoped ReadOnlySpan<int> offsets,
        int targetDepth,
        int dataLength)
        where TStack : struct, IStackNode
    {
        _State.CurrentDataLength = dataLength;
        values.WriteOuterHeaders(frame, offsets, ref _State, targetDepth);
    }

    #endregion
}
