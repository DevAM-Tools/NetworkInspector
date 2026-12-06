// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Construction-time configuration for a
/// <see cref="TcpConnection{TCarrierOld,TCarrierTail}"/>.  Every constructor
/// parameter has a safe default; callers override only what their scenario needs.
/// </summary>
/// <remarks>
/// <para>
/// <c>default(TcpConnectionOptions)</c>, <c>new TcpConnectionOptions()</c> and an omitted
/// <c>options</c> argument of <see cref="TcpConnection.Open{TOld,TTail}"/> all carry the
/// documented defaults.  Invariant: each defaulted number is stored as
/// <c>value XOR default</c>, so the all-zero bit pattern of a zero-initialized struct reads
/// back as the default, while every explicit value (including 0) reads back unchanged.
/// </para>
/// <para>Thread safety: immutable; safe for concurrent use.</para>
/// </remarks>
/// <param name="ClientIsn">Initial Send Sequence number used by the client (SEQ of the SYN). Default
/// <c>1000</c>.</param>
/// <param name="ServerIsn">Initial Send Sequence number used by the server (SEQ of the SYN+ACK). Default
/// <c>9000</c>.</param>
/// <param name="Mss">
/// Maximum Segment Size used to split application-data Writes into TCP segments; 1 to 65,515 (checked by
/// <see cref="TcpConnection.Open{TOld,TTail}"/>). Default <c>1460</c> bytes.
/// </param>
/// <param name="WindowSize">Default window size advertised in every emitted segment. Default <c>65535</c>; 0 is allowed
/// and emits a zero window.</param>
/// <param name="ClientSynOptions">Options written only on the client SYN. Empty keeps a 20-byte header.</param>
/// <param name="ServerSynOptions">Options written only on the server SYN-ACK. Empty keeps a 20-byte header.</param>
public readonly record struct TcpConnectionOptions(
    uint ClientIsn = TcpConnectionOptions._DefaultClientIsn,
    uint ServerIsn = TcpConnectionOptions._DefaultServerIsn,
    ushort Mss = TcpConnectionOptions._DefaultMss,
    ushort WindowSize = TcpConnectionOptions._DefaultWindowSize,
    TcpOptions ClientSynOptions = default,
    TcpOptions ServerSynOptions = default)
{
    #region Defaults and XOR-encoded storage

    /// <summary>Default client Initial Send Sequence number.</summary>
    private const uint _DefaultClientIsn = 1000;

    /// <summary>Default server Initial Send Sequence number.</summary>
    private const uint _DefaultServerIsn = 9000;

    /// <summary>
    /// Default Maximum Segment Size in bytes (Ethernet MTU 1500 minus 40 bytes of IPv4 and TCP header).
    /// </summary>
    private const ushort _DefaultMss = 1460;

    /// <summary>Default advertised window size in bytes (largest value without window scaling).</summary>
    private const ushort _DefaultWindowSize = 65535;

    /// <summary><see cref="ClientIsn"/> XOR <see cref="_DefaultClientIsn"/>; 0 in a zero-initialized struct.</summary>
    private readonly uint _ClientIsnXor = ClientIsn ^ _DefaultClientIsn;

    /// <summary><see cref="ServerIsn"/> XOR <see cref="_DefaultServerIsn"/>; 0 in a zero-initialized struct.</summary>
    private readonly uint _ServerIsnXor = ServerIsn ^ _DefaultServerIsn;

    /// <summary><see cref="Mss"/> XOR <see cref="_DefaultMss"/>; 0 in a zero-initialized struct.</summary>
    private readonly ushort _MssXor = (ushort)(Mss ^ _DefaultMss);

    /// <summary>
    /// <see cref="WindowSize"/> XOR <see cref="_DefaultWindowSize"/>; 0 in a zero-initialized struct.
    /// </summary>
    private readonly ushort _WindowSizeXor = (ushort)(WindowSize ^ _DefaultWindowSize);

    #endregion

    #region Defaulted values

    /// <summary>Initial Send Sequence number used by the client (SEQ of the SYN); <c>1000</c> unless set.</summary>
    public uint ClientIsn
    {
        get => _ClientIsnXor ^ _DefaultClientIsn;
        init => _ClientIsnXor = value ^ _DefaultClientIsn;
    }

    /// <summary>Initial Send Sequence number used by the server (SEQ of the SYN+ACK); <c>9000</c> unless set.</summary>
    public uint ServerIsn
    {
        get => _ServerIsnXor ^ _DefaultServerIsn;
        init => _ServerIsnXor = value ^ _DefaultServerIsn;
    }

    /// <summary>
    /// Maximum Segment Size in bytes used to split application-data writes; <c>1460</c> unless set.
    /// <see cref="TcpConnection.Open{TOld,TTail}"/> rejects 0 and values above 65,515 (IPv6 Payload Length minus
    /// the 20-byte TCP header); over an IPv4 carrier a segment above 65,495 bytes fails when it is built.
    /// </summary>
    public ushort Mss
    {
        get => (ushort)(_MssXor ^ _DefaultMss);
        init => _MssXor = (ushort)(value ^ _DefaultMss);
    }

    /// <summary>
    /// Window size in bytes advertised in every emitted segment; <c>65535</c> unless set, 0 emits a zero window.
    /// </summary>
    public ushort WindowSize
    {
        get => (ushort)(_WindowSizeXor ^ _DefaultWindowSize);
        init => _WindowSizeXor = (ushort)(value ^ _DefaultWindowSize);
    }

    #endregion
}
