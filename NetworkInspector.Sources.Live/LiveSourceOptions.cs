// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Live;

/// <summary>
/// Immutable configuration options for <see cref="LiveSource"/>. Safe to share across threads and calls once
/// initialized.
/// </summary>
/// <remarks>
/// Trust-boundary limits (<see cref="SnapLength"/>, <see cref="KernelBufferSize"/>, <see cref="MaxFilterLength"/>, and
/// <see cref="MaxInterfaces"/>) default to the catalog values in <see cref="Live.LiveLimits"/> and may be bound to live
/// holders from a settings manager via <see cref="LiveLimits"/>; explicit property values take precedence over live
/// holders.
/// </remarks>
/// <seealso cref="Live.LiveLimits"/>
public sealed class LiveSourceOptions
{
    #region Constants

    /// <summary>
    /// Default frame slab size in bytes (64 KiB). Frames up to 16 KiB bump-allocate inside shared uninitialized slabs
    /// with zero per-frame array allocations; 0 disables slabbing. Internal tuning constant.
    /// </summary>
    public const int DefaultFrameSlabSize = 65_536;

    /// <summary>Minimum configurable <see cref="ReadTimeout"/> in milliseconds (1 ms). Tuning lower bound.</summary>
    internal const int MinReadTimeoutMs = 1;

    /// <summary>Maximum configurable <see cref="ReadTimeout"/> in milliseconds (60 seconds). Tuning upper
    /// bound.</summary>
    internal const int MaxReadTimeoutMs = 60_000;

    /// <summary>Default packet buffer read timeout (10 ms) so stop and cancellation checks stay responsive on idle
    /// links.</summary>
    public static TimeSpan DefaultReadTimeout => TimeSpan.FromMilliseconds(10);

    #endregion

    #region Backing fields

    /// <summary>Live holder for <see cref="LiveLimits.SnapLength"/>, or <see langword="null"/> when unbound.</summary>
    private readonly Limit? _LiveSnapLength;

    /// <summary>Live holder for <see cref="LiveLimits.KernelBufferSize"/>, or <see langword="null"/> when
    /// unbound.</summary>
    private readonly Limit? _LiveKernelBufferSize;

    /// <summary>Live holder for <see cref="LiveLimits.MaxFilterLength"/>, or <see langword="null"/> when
    /// unbound.</summary>
    private readonly Limit? _LiveMaxFilterLength;

    /// <summary>Live holder for <see cref="LiveLimits.MaxInterfaces"/>, or <see langword="null"/> when
    /// unbound.</summary>
    private readonly Limit? _LiveMaxInterfaces;

    /// <summary>Validated backing value for <see cref="ReadTimeout"/>.</summary>
    private readonly TimeSpan _ReadTimeout = DefaultReadTimeout;

    /// <summary>Validated backing value for <see cref="MaxFrames"/>.</summary>
    private readonly long _MaxFrames;

    /// <summary>Validated backing value for <see cref="MaxDuration"/>.</summary>
    private readonly TimeSpan? _MaxDuration;

    /// <summary>Validated backing value for <see cref="FrameSlabSize"/>.</summary>
    private readonly int _FrameSlabSize = DefaultFrameSlabSize;

    /// <summary>Validated backing value for <see cref="SnapLength"/>.</summary>
    private readonly LimitValue _SnapLength = Live.LiveLimits.SnapLength.DefaultValue;

    /// <summary>Validated backing value for <see cref="KernelBufferSize"/>.</summary>
    private readonly LimitValue _KernelBufferSize = Live.LiveLimits.KernelBufferSize.DefaultValue;

    /// <summary>Validated backing value for <see cref="MaxFilterLength"/>.</summary>
    private readonly LimitValue _MaxFilterLength = Live.LiveLimits.MaxFilterLength.DefaultValue;

    /// <summary>Validated backing value for <see cref="MaxInterfaces"/>.</summary>
    private readonly LimitValue _MaxInterfaces = Live.LiveLimits.MaxInterfaces.DefaultValue;

    /// <summary>Tracks whether <see cref="SnapLength"/> was set explicitly by the caller.</summary>
    private readonly bool _HasExplicitSnapLength;

    /// <summary>Tracks whether <see cref="KernelBufferSize"/> was set explicitly by the caller.</summary>
    private readonly bool _HasExplicitKernelBufferSize;

    /// <summary>Tracks whether <see cref="MaxFilterLength"/> was set explicitly by the caller.</summary>
    private readonly bool _HasExplicitMaxFilterLength;

    /// <summary>Tracks whether <see cref="MaxInterfaces"/> was set explicitly by the caller.</summary>
    private readonly bool _HasExplicitMaxInterfaces;

    #endregion

    #region Properties

    /// <summary>
    /// Binds unset <c>live.*</c> limits to live holders from a settings manager. Explicit property values set on this
    /// instance always take precedence over the live holder.
    /// </summary>
    /// <exception cref="ArgumentNullException">Assigned <see langword="null"/>.</exception>
    public Func<LimitDefinition, Limit?> LiveLimits
    {
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _LiveSnapLength = value(Live.LiveLimits.SnapLength);
            _LiveKernelBufferSize = value(Live.LiveLimits.KernelBufferSize);
            _LiveMaxFilterLength = value(Live.LiveLimits.MaxFilterLength);
            _LiveMaxInterfaces = value(Live.LiveLimits.MaxInterfaces);
        }
    }

    /// <summary>Optional display name override for the opened <see cref="LiveSource"/>; defaults to the interface's
    /// sanitized <c>UiName</c>.</summary>
    public string? UiName { get; init; }

    /// <summary>
    /// Optional kernel BPF capture filter expression (for example <c>"udp and port 53"</c>); <see langword="null"/> or
    /// blank captures all traffic.
    /// </summary>
    public string? CaptureFilter { get; init; }

    /// <summary>When <see langword="true"/> (default), enables promiscuous mode on the capture interface when supported
    /// by the driver.</summary>
    public bool Promiscuous { get; init; } = true;

    /// <summary>When <see langword="true"/> (default), delivers packets immediately instead of buffering until
    /// <see cref="ReadTimeout"/> expires.</summary>
    public bool ImmediateMode { get; init; } = true;

    /// <summary>
    /// Native packet buffer read timeout (default 10 ms, range 1 ms to 60 s). Bounds how often idle capture polls
    /// <see cref="MaxDuration"/>, cancellation, and kernel drop counters.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The timeout is shorter than 1 ms or longer than 60 s.</exception>
    public TimeSpan ReadTimeout
    {
        get => _ReadTimeout;
        init
        {
            double ms = value.TotalMilliseconds;
            if (ms < MinReadTimeoutMs || ms > MaxReadTimeoutMs)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(ReadTimeout),
                    value,
                    Invariant($"ReadTimeout must be between {MinReadTimeoutMs} ms and {MaxReadTimeoutMs} ms."));
            }

            _ReadTimeout = value;
        }
    }

    /// <summary>Maximum number of frames to return before <see cref="LiveSource.NextFrame"/> ends cleanly; <c>0</c>
    /// (default) means unlimited.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or exceeds
    /// <see cref="ArrayIndexIdRange.MaxCount"/>.</exception>
    public long MaxFrames
    {
        get => _MaxFrames;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, ArrayIndexIdRange.MaxCount);
            _MaxFrames = value;
        }
    }

    /// <summary>
    /// Optional maximum wall-clock capture duration starting at <see cref="LiveSource.Start"/>; <see langword="null"/>
    /// (default) means unlimited.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Assigned a non-null duration that is zero or negative.</exception>
    public TimeSpan? MaxDuration
    {
        get => _MaxDuration;
        init
        {
            if (value.HasValue && value.Value <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(MaxDuration), value, "MaxDuration must be strictly positive when set.");
            }

            _MaxDuration = value;
        }
    }

    /// <summary>
    /// Size in bytes of shared uninitialized frame payload slabs (default 64 KiB; 0 disables slabs and allocates one
    /// array per frame;
    /// valid non-zero range 1 KiB to 16 MiB).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative, between 1 and 1,023, or above 16
    /// MiB.</exception>
    public int FrameSlabSize
    {
        get => _FrameSlabSize;
        init => _FrameSlabSize = FrameSlabAllocator.ValidateOption(value, nameof(FrameSlabSize));
    }

    /// <summary>
    /// Behavior when a captured packet header is malformed or exceeds <see cref="SnapLength"/> (default
    /// <see cref="ErrorToleranceMode.Tolerant"/>).
    /// </summary>
    public ErrorToleranceMode ErrorTolerance { get; init; } = ErrorToleranceMode.Tolerant;

    /// <summary>
    /// Maximum captured bytes copied per packet (<c>live.snapLength</c>, default 256 KiB, range 64 B to 16 MiB,
    /// <see cref="LimitValue.Off"/> allowed).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value lies outside the range of
    /// <see cref="Live.LiveLimits.SnapLength"/>.</exception>
    public LimitValue SnapLength
    {
        get => _HasExplicitSnapLength
            ? _SnapLength
            : _LiveSnapLength?.Value
                ?? _SnapLength;
        init
        {
            _SnapLength = LimitOptionValue.Check(Live.LiveLimits.SnapLength, value, nameof(SnapLength));
            _HasExplicitSnapLength = true;
        }
    }

    /// <summary>
    /// OS kernel capture ring-buffer size (<c>live.kernelBufferSize</c>, default 64 MiB, range 1 MiB to 2 GiB - 1,
    /// <see cref="LimitValue.Off"/> allowed).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value lies outside the range of
    /// <see cref="Live.LiveLimits.KernelBufferSize"/>.</exception>
    public LimitValue KernelBufferSize
    {
        get => _HasExplicitKernelBufferSize
            ? _KernelBufferSize
            : _LiveKernelBufferSize?.Value
                ?? _KernelBufferSize;
        init
        {
            _KernelBufferSize = LimitOptionValue.Check(Live.LiveLimits.KernelBufferSize, value, nameof(
                KernelBufferSize));
            _HasExplicitKernelBufferSize = true;
        }
    }

    /// <summary>
    /// Maximum UTF-8 byte length of <see cref="CaptureFilter"/> (<c>live.maxFilterLength</c>, default 8 KiB, range 64 B
    /// to 1 MiB,
    /// <see cref="LimitValue.Off"/> allowed).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value lies outside the range of
    /// <see cref="Live.LiveLimits.MaxFilterLength"/>.</exception>
    public LimitValue MaxFilterLength
    {
        get => _HasExplicitMaxFilterLength
            ? _MaxFilterLength
            : _LiveMaxFilterLength?.Value
                ?? _MaxFilterLength;
        init
        {
            _MaxFilterLength = LimitOptionValue.Check(Live.LiveLimits.MaxFilterLength, value, nameof(MaxFilterLength));
            _HasExplicitMaxFilterLength = true;
        }
    }

    /// <summary>
    /// Maximum number of host capture interfaces enumerated (<c>live.maxInterfaces</c>, default 4,096, range 1 to
    /// 65,536,
    /// <see cref="LimitValue.Off"/> allowed).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value lies outside the range of
    /// <see cref="Live.LiveLimits.MaxInterfaces"/>.</exception>
    public LimitValue MaxInterfaces
    {
        get => _HasExplicitMaxInterfaces
            ? _MaxInterfaces
            : _LiveMaxInterfaces?.Value
                ?? _MaxInterfaces;
        init
        {
            _MaxInterfaces = LimitOptionValue.Check(Live.LiveLimits.MaxInterfaces, value, nameof(MaxInterfaces));
            _HasExplicitMaxInterfaces = true;
        }
    }

    #endregion
}
