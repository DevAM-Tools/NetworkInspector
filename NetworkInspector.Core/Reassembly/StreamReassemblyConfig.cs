// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core.Reassembly;

/// <summary>
/// Configuration for stream reassembly.
/// <para>
/// <b>Limits:</b> a size that the registering code does not assign reads as the default of its limit
/// (<see cref="CoreLimits.MaxStreamPduSize"/>, <see cref="CoreLimits.MaxStreamBufferSize"/>,
/// <see cref="CoreLimits.MaxStreamRebases"/>), and <see cref="WithLimits"/> replaces such an unassigned size by the
/// live value
/// of the setting. A protocol can supply its own default or deployment limit. An explicitly applied global value
/// also constrains that protocol, including when the explicit value equals the global default.
/// </para>
/// <para>
/// <b>Thread-safety:</b> Configuration is exposed through <c>get; init;</c> properties — all
/// fields are populated during initialization and are immutable thereafter. Instances are
/// therefore safe to share across any number of threads after construction.
/// </para>
/// </summary>
public sealed class StreamReassemblyConfig
{
    /// <summary>Backing store of <see cref="MaxPduSize"/>; <see langword="null"/> until an initializer assigns a
    /// positive value.</summary>
    private readonly int? _MaxPduSize;

    /// <summary>Backing store of <see cref="MaxBufferSize"/>; <see langword="null"/> until an initializer assigns a
    /// positive value.</summary>
    private readonly int? _MaxBufferSize;

    /// <summary>Backing store of <see cref="MaxRebases"/>; <see langword="null"/> until an initializer assigns a
    /// positive value.</summary>
    private readonly int? _MaxRebases;

    /// <summary>
    /// Maximum complete message size in bytes. The registration may supply a local ceiling, a protocol setting or a
    /// wire-format maximum. The generic fallback is 64 KiB. When the operator explicitly applies
    /// <c>reassembly.maxStreamPduSize</c>, it also caps the registered policy. The stream buffer rejects an oversized
    /// message before copying it out and records the reason on the triggering packet.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The assigned value is zero or negative.</exception>
    public int MaxPduSize
    {
        get
        {
            if (_MaxPduSize is int configured)
            {
                return configured;
            }
            if (ProtocolPduLimit is { } limit)
            {
                return CoreLimitSet.IntCeiling(limit);
            }
            return WirePduMaximum
                ?? (int)CoreLimits.MaxStreamPduSize.Default;
        }
        init
        {
            // A zero or negative limit would make every PDU "too large" and the stream would fail on its first segment,
            // so a
            // mistaken configuration is rejected where it is written and not discovered later as a stream error.
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            _MaxPduSize = value;
        }
    }

    /// <summary>
    /// Maximum retained payload bytes per stream direction, including the contiguous prefix and segments held behind
    /// holes. The generic fallback is 1 MiB. An explicitly applied <c>reassembly.maxStreamBufferSize</c> caps every
    /// protocol. A direction discards buffered data on an admission refusal and records the setting that imposed it.
    /// <see cref="WithLimits"/> also constrains the complete message size to this budget.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The assigned value is zero or negative.</exception>
    public int MaxBufferSize
    {
        get
        {
            if (_MaxBufferSize is int configured)
            {
                return configured;
            }
            if (ProtocolBufferLimit is { } limit)
            {
                return CoreLimitSet.IntCeiling(limit);
            }
            return _DerivedBufferSize(_Sample(ProtocolPduLimit)?.Size)
                ?? (int)CoreLimits.MaxStreamBufferSize.Default;
        }
        init
        {
            // Same reason as MaxPduSize: with zero or less every append would be refused.
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            _MaxBufferSize = value;
        }
    }

    /// <summary>
    /// The most times one direction rebuilds its buffer because a segment starts before the first byte seen.
    /// Unassigned: the
    /// default of <see cref="CoreLimits.MaxStreamRebases"/> (64). Threat and posture: see that limit; a user changes
    /// the
    /// unassigned default with the setting <c>reassembly.maxStreamRebases</c>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The assigned value is zero or negative.</exception>
    public int MaxRebases
    {
        get => _MaxRebases
            ?? (int)CoreLimits.MaxStreamRebases.Default;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            _MaxRebases = value;
        }
    }

    /// <summary>Optional live deployment policy for the size of one message. Sampled once per stream
    /// direction.</summary>
    public Limit? ProtocolPduLimit { get; init; }

    /// <summary>Optional live deployment policy for retained bytes. Sampled once per stream direction.</summary>
    public Limit? ProtocolBufferLimit { get; init; }

    /// <summary>Optional retention headroom above the protocol's local PDU setting. A segment can end one PDU and start
    /// a second.</summary>
    /// <remarks>Used when the registration derives its buffer from the message setting. An explicit global buffer
    /// ceiling still applies.</remarks>
    public int BufferHeadroomAboveProtocolPdu
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            field = value;
        }
    }

    /// <summary>Wire-format maximum including framing, for detectors whose encoded length has a fixed width.</summary>
    public int? WirePduMaximum
    {
        get;
        init
        {
            if (value is int maximum)
            {
                ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximum);
            }
            field = value;
        }
    }

    /// <summary>Whether a resolved message maximum is imposed by the wire format itself.</summary>
    public bool PduLimitedByWireFormat { get; private init; }

    /// <summary>Setting responsible for the effective per-message policy, used for a stable diagnostic on
    /// refusal.</summary>
    public LimitDefinition PduLimitDefinition { get; init; } = CoreLimits.MaxStreamPduSize;

    /// <summary>Setting responsible for admission of retained payload in one direction.</summary>
    public LimitDefinition BufferLimitDefinition { get; init; } = CoreLimits.MaxStreamBufferSize;

    /// <summary>PDU boundary detector; <see langword="null"/> puts the stream in its error state at the first
    /// segment.</summary>
    public IPduBoundaryDetector? BoundaryDetector
    {
        get; init;
    }

    /// <summary>Optional resynchronization heuristic; <see langword="null"/> means the stream does not
    /// resynchronize.</summary>
    public IResyncHeuristic? ResyncHeuristic
    {
        get; init;
    }

    /// <summary>
    /// When <see langword="true"/>, segment data is copied into a separate buffer.
    /// Required for live-capture sources where the underlying packet buffer may be recycled.
    /// File-based sources can leave this <see langword="false"/> for zero-copy operation.
    /// The flag only affects segments that are held back behind a hole (those keep a reference to the caller's memory
    /// when it is false); bytes that extend the in-order prefix are always copied into the contiguous array.
    /// </summary>
    public bool CopySegments
    {
        get; init;
    }

    /// <summary>
    /// Resolves the independent message and memory budgets when a stream opens. An unassigned generic limit
    /// supplies a fallback; an explicitly applied one caps even a protocol's own policy. The effective message size
    /// also fits the wire format and the direction's buffer. Diagnostics retain the setting that imposed the bound.
    /// </summary>
    /// <param name="limits">The limits of the stack (<see cref="Stack.Limits"/>).</param>
    /// <returns>A new configuration; this instance is not changed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="limits"/> is <see langword="null"/>.</exception>
    /// <remarks>The configuration and any size-sensitive resynchronization heuristic are resolved at stream creation,
    /// once per direction.</remarks>
    public StreamReassemblyConfig WithLimits(CoreLimitSet limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        // The same sampled message size drives its policy and any derived buffer headroom, even during a concurrent
        // settings change.
        (int Size, LimitDefinition Definition)? localPdu = _Sample(ProtocolPduLimit);
        (int pdu, LimitDefinition pduDefinition) = _Resolve(_MaxPduSize ?? WirePduMaximum, localPdu,
            limits.MaxStreamPduSize, limits.StreamPduSetting, PduLimitDefinition);
        int? derivedBuffer = _DerivedBufferSize(localPdu?.Size);
        (int buffer, LimitDefinition bufferDefinition) = _Resolve(_MaxBufferSize ?? derivedBuffer, _Sample(
            ProtocolBufferLimit),
            limits.MaxStreamBufferSize, limits.StreamBufferSetting, BufferLimitDefinition);
        (int rebases, _) = _Resolve(_MaxRebases, null, limits.MaxStreamRebases, limits.StreamRebaseSetting, CoreLimits
            .MaxStreamRebases);

        bool wireBound = WirePduMaximum is int wire && wire <= pdu && wire <= buffer;
        int effectivePdu = Math.Min(Math.Min(pdu, buffer), WirePduMaximum ?? int.MaxValue);
        return new StreamReassemblyConfig
        {
            BoundaryDetector = BoundaryDetector,
            ResyncHeuristic = ResyncHeuristic?.WithMaximumPdu(effectivePdu),
            CopySegments = CopySegments,
            MaxPduSize = effectivePdu,
            WirePduMaximum = WirePduMaximum,
            MaxBufferSize = buffer,
            MaxRebases = rebases,
            PduLimitDefinition = buffer < pdu ? bufferDefinition : pduDefinition,
            BufferLimitDefinition = bufferDefinition,
            BufferHeadroomAboveProtocolPdu = derivedBuffer == buffer && bufferDefinition == localPdu?.Definition
                ? BufferHeadroomAboveProtocolPdu
                : 0,
            PduLimitedByWireFormat = wireBound,
        };
    }

    /// <summary>Computes the retained-byte budget where a protocol defines it as one local message plus framing
    /// headroom.</summary>
    private int? _DerivedBufferSize(int? messageSize)
    {
        if (BufferHeadroomAboveProtocolPdu == 0 || messageSize is not int size)
        {
            return null;
        }
        return (int)Math.Min((long)size + BufferHeadroomAboveProtocolPdu, int.MaxValue);
    }

    /// <summary>Reads a protocol setting once when the direction opens.</summary>
    private static (int Size, LimitDefinition Definition)? _Sample(Limit? policy) =>
        policy is null
            ? null
            : (CoreLimitSet.IntCeiling(policy), policy.Definition);

    /// <summary>Resolves one independent budget, preserving the source and amount of the tightest ceiling.</summary>
    private static (int Size, LimitDefinition Definition) _Resolve(
        int? local, (int Size, LimitDefinition Definition)? policy, Limit generic, ReadOnlySettingView? setting,
            LimitDefinition definition)
    {
        if (local is null && policy is null)
        {
            return (CoreLimitSet.IntCeiling(generic), generic.Definition);
        }

        int size = local ?? int.MaxValue;
        if (policy is { } budget && budget.Size <= size)
        {
            size = budget.Size;
            definition = budget.Definition;
        }
        if (setting?.GetLimitOverride() is { } global && global.Ceiling <= size)
        {
            return ((int)global.Ceiling, generic.Definition);
        }

        return (size, definition);
    }
}
