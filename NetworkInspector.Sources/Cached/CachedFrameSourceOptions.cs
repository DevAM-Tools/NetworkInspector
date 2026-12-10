// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Cached;

/// <summary>
/// Configuration options for <see cref="CachedFrameSource"/>. Immutable after initialization and safe to share across
/// sources and threads.
/// </summary>
/// <remarks>
/// When <see cref="EnableDiskSpill"/> is <see langword="false"/> (the default), <see cref="CachedFrameSource"/> runs
/// its
/// zero-copy chunked in-memory store bounded by <see cref="CoreLimits.MaxCachedPayload"/>
/// (<c>frames.maxCachedPayload</c>).
/// When <see cref="EnableDiskSpill"/> is <see langword="true"/>, <see cref="MemoryBudget"/> (<c>cache.memoryBudget</c>)
/// bounds resident RAM before cold blocks spill sequentially to disk up to <see cref="MaxSpillSize"/>
/// (<c>cache.maxSpillSize</c>).
/// </remarks>
/// <seealso cref="CachedFrameSource"/>
/// <seealso cref="SourcesLimits.Cache"/>
public sealed class CachedFrameSourceOptions
{
    #region Constants

    /// <summary>
    /// Default spill block size in bytes (64 KiB). Stays below the .NET Large Object Heap threshold (~85,000 bytes)
    /// while amortizing positional disk syscalls across hundreds of frames. Internal tuning value.
    /// </summary>
    public const int DefaultSpillBlockSize = 65_536;

    /// <summary>Minimum configurable <see cref="SpillBlockSize"/> in bytes (16 KiB). Tuning lower bound.</summary>
    public const int MinSpillBlockSize = 16_384;

    /// <summary>Maximum configurable <see cref="SpillBlockSize"/> in bytes (4 MiB). Tuning upper bound.</summary>
    public const int MaxSpillBlockSize = 4 * 1024 * 1024;

    #endregion

    #region Configuration and state

    /// <summary>Live holder for <see cref="CachedFrameSource.MemoryBudgetLimit"/>, or <see langword="null"/> when
    /// unbound.</summary>
    private readonly Limit? _LiveMemoryBudget;

    /// <summary>Live holder for <see cref="CachedFrameSource.MaxSpillSizeLimit"/>, or <see langword="null"/> when
    /// unbound.</summary>
    private readonly Limit? _LiveMaxSpillSize;

    /// <summary>Backing value of <see cref="MemoryBudget"/>; validated by its <c>init</c> accessor.</summary>
    private readonly LimitValue _MemoryBudget = CachedFrameSource.MemoryBudgetLimit.DefaultValue;

    /// <summary>Backing value of <see cref="MaxSpillSize"/>; validated by its <c>init</c> accessor.</summary>
    private readonly LimitValue _MaxSpillSize = CachedFrameSource.MaxSpillSizeLimit.DefaultValue;

    /// <summary>Backing value of <see cref="SpillBlockSize"/>; validated by its <c>init</c> accessor.</summary>
    private readonly int _SpillBlockSize = DefaultSpillBlockSize;

    /// <summary>Normalized backing value of <see cref="SpillDirectory"/>; validated by its <c>init</c>
    /// accessor.</summary>
    private readonly string? _SpillDirectory;

    /// <summary>True when the caller explicitly initialized <see cref="MemoryBudget"/> (takes precedence over profile
    /// live limits).</summary>
    private readonly bool _HasExplicitMemoryBudget;

    /// <summary>True when the caller explicitly initialized <see cref="MaxSpillSize"/> (takes precedence over profile
    /// live limits).</summary>
    private readonly bool _HasExplicitMaxSpillSize;

    /// <summary>Creates options with default RAM-only settings.</summary>
    public CachedFrameSourceOptions()
    {
    }

    /// <summary>Internal constructor used by <see cref="BindForSession"/> to merge explicit overrides with live session
    /// limits.</summary>
    /// <param name="allowRandomAccessInner">Whether wrapping an inner random-access source is permitted.</param>
    /// <param name="enableDiskSpill">Whether disk spill is active.</param>
    /// <param name="spillDirectory">Already validated spill directory path, or <see langword="null"/>.</param>
    /// <param name="spillBlockSize">Already validated block size in bytes.</param>
    /// <param name="memoryBudget">Already validated memory budget.</param>
    /// <param name="hasExplicitMemoryBudget">Whether <paramref name="memoryBudget"/> was explicitly set by the
    /// caller.</param>
    /// <param name="maxSpillSize">Already validated disk spill ceiling.</param>
    /// <param name="hasExplicitMaxSpillSize">Whether <paramref name="maxSpillSize"/> was explicitly set by the
    /// caller.</param>
    /// <param name="liveMemoryBudget">Optional live holder for <c>cache.memoryBudget</c>.</param>
    /// <param name="liveMaxSpillSize">Optional live holder for <c>cache.maxSpillSize</c>.</param>
    private CachedFrameSourceOptions(
        bool allowRandomAccessInner,
        bool enableDiskSpill,
        string? spillDirectory,
        int spillBlockSize,
        LimitValue memoryBudget,
        bool hasExplicitMemoryBudget,
        LimitValue maxSpillSize,
        bool hasExplicitMaxSpillSize,
        Limit? liveMemoryBudget,
        Limit? liveMaxSpillSize)
    {
        AllowRandomAccessInner = allowRandomAccessInner;
        EnableDiskSpill = enableDiskSpill;
        _SpillDirectory = spillDirectory;
        _SpillBlockSize = spillBlockSize;
        _MemoryBudget = memoryBudget;
        _HasExplicitMemoryBudget = hasExplicitMemoryBudget;
        _MaxSpillSize = maxSpillSize;
        _HasExplicitMaxSpillSize = hasExplicitMaxSpillSize;
        _LiveMemoryBudget = liveMemoryBudget;
        _LiveMaxSpillSize = liveMaxSpillSize;
    }

    #endregion

    #region Properties

    /// <summary>
    /// Binds unset <c>cache.*</c> limits to live holders from a settings manager. An explicit
    /// <see cref="MemoryBudget"/>
    /// or <see cref="MaxSpillSize"/> on this options instance takes precedence over the live holder.
    /// </summary>
    /// <exception cref="ArgumentNullException">Assigned <see langword="null"/>.</exception>
    public Func<LimitDefinition, Limit?> LiveLimits
    {
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _LiveMemoryBudget = value(CachedFrameSource.MemoryBudgetLimit);
            _LiveMaxSpillSize = value(CachedFrameSource.MaxSpillSizeLimit);
        }
    }

    /// <summary>
    /// When <see langword="true"/>, allows wrapping an inner source that already implements
    /// <see cref="IRandomAccessFrameSource"/>. Default <see langword="false"/>.
    /// </summary>
    public bool AllowRandomAccessInner { get; init; }

    /// <summary>
    /// When <see langword="true"/>, enables the tiered RAM-first + disk-spilling backend bounded by
    /// <see cref="MemoryBudget"/> and <see cref="MaxSpillSize"/>. Default <see langword="false"/> (pure in-memory
    /// store).
    /// </summary>
    public bool EnableDiskSpill { get; init; }

    /// <summary>
    /// Optional directory where temporary spill files are created lazily once <see cref="MemoryBudget"/> is exceeded.
    /// <see langword="null"/> uses <c>Path.Combine(Path.GetTempPath(), "NetworkInspector.Spill")</c>.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// The path is empty/whitespace, contains invalid or control characters, cannot be normalized, or refers to an
    /// existing regular file.
    /// </exception>
    public string? SpillDirectory
    {
        get => _SpillDirectory;
        init => _SpillDirectory = value is null
            ? null
            : _ValidateAndNormalizeDirectory(value, nameof(SpillDirectory));
    }

    /// <summary>
    /// Target size in bytes of each sequential spill block in disk-spill mode (default 64 KiB, range 16 KiB to 4 MiB).
    /// Frames larger than a single block are written in dedicated single-frame blocks.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value lies outside <see cref="MinSpillBlockSize"/> to
    /// <see cref="MaxSpillBlockSize"/>.</exception>
    public int SpillBlockSize
    {
        get => _SpillBlockSize;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, MinSpillBlockSize);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, MaxSpillBlockSize);
            _SpillBlockSize = value;
        }
    }

    /// <summary>
    /// Maximum resident working-set memory in bytes in disk-spill mode (limit
    /// <see cref="CachedFrameSource.MemoryBudgetLimit"/>,
    /// <c>cache.memoryBudget</c>, default 256 MiB, range 1 MiB to 64 GiB, <see cref="LimitValue.Off"/> allowed).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value lies outside the range of
    /// <see cref="CachedFrameSource.MemoryBudgetLimit"/>.</exception>
    public LimitValue MemoryBudget
    {
        get => _HasExplicitMemoryBudget
            ? _MemoryBudget
            : _LiveMemoryBudget?.Value
                ?? _MemoryBudget;
        init
        {
            _MemoryBudget = LimitOptionValue.Check(CachedFrameSource.MemoryBudgetLimit, value, nameof(MemoryBudget));
            _HasExplicitMemoryBudget = true;
        }
    }

    /// <summary>
    /// Maximum temporary spill file size in bytes in disk-spill mode (limit
    /// <see cref="CachedFrameSource.MaxSpillSizeLimit"/>,
    /// <c>cache.maxSpillSize</c>, default 64 GiB, range 16 MiB to 16 TiB, <see cref="LimitValue.Off"/> allowed).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value lies outside the range of
    /// <see cref="CachedFrameSource.MaxSpillSizeLimit"/>.</exception>
    public LimitValue MaxSpillSize
    {
        get => _HasExplicitMaxSpillSize
            ? _MaxSpillSize
            : _LiveMaxSpillSize?.Value
                ?? _MaxSpillSize;
        init
        {
            _MaxSpillSize = LimitOptionValue.Check(CachedFrameSource.MaxSpillSizeLimit, value, nameof(MaxSpillSize));
            _HasExplicitMaxSpillSize = true;
        }
    }

    #endregion

    #region Session binding

    /// <summary>
    /// Merges optional caller-supplied cache options with session-level flags and live profile limit holders so
    /// explicit
    /// per-source limit overrides stay intact while unset limits track the session stack's settings.
    /// </summary>
    /// <param name="baseOptions">Optional base options supplied by the caller.</param>
    /// <param name="allowRandomAccessInner">Whether wrapping an inner random-access source is allowed.</param>
    /// <param name="enableDiskSpill">Session-level opt-in flag; combined via logical OR with
    /// <paramref name="baseOptions"/>.</param>
    /// <param name="spillDirectory">Optional session-level spill directory override.</param>
    /// <param name="liveLimits">Resolver returning live limit holders from the session stack's settings.</param>
    /// <returns>A validated <see cref="CachedFrameSourceOptions"/> instance ready for
    /// <see cref="CachedFrameSource"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="liveLimits"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="spillDirectory"/> is invalid or points to an existing
    /// regular file.</exception>
    public static CachedFrameSourceOptions BindForSession(
        CachedFrameSourceOptions? baseOptions,
        bool allowRandomAccessInner,
        bool enableDiskSpill,
        string? spillDirectory,
        Func<LimitDefinition, Limit?> liveLimits)
    {
        ArgumentNullException.ThrowIfNull(liveLimits);

        string? resolvedDirectory = spillDirectory is not null
            ? _ValidateAndNormalizeDirectory(spillDirectory, nameof(spillDirectory))
            : baseOptions?._SpillDirectory;

        bool resolvedEnableDiskSpill = enableDiskSpill || (baseOptions?.EnableDiskSpill ?? false);
        int resolvedBlockSize = baseOptions?._SpillBlockSize ?? DefaultSpillBlockSize;

        LimitValue resolvedMemoryBudget = baseOptions is not null
            ? baseOptions._MemoryBudget
            : CachedFrameSource.MemoryBudgetLimit.DefaultValue;
        bool hasExplicitMemoryBudget = baseOptions?._HasExplicitMemoryBudget ?? false;

        LimitValue resolvedMaxSpillSize = baseOptions is not null
            ? baseOptions._MaxSpillSize
            : CachedFrameSource.MaxSpillSizeLimit.DefaultValue;
        bool hasExplicitMaxSpillSize = baseOptions?._HasExplicitMaxSpillSize ?? false;

        Limit? liveMemory = baseOptions?._LiveMemoryBudget
            ?? liveLimits(CachedFrameSource.MemoryBudgetLimit);
        Limit? liveMaxSpill = baseOptions?._LiveMaxSpillSize
            ?? liveLimits(CachedFrameSource.MaxSpillSizeLimit);

        return new CachedFrameSourceOptions(
            allowRandomAccessInner,
            resolvedEnableDiskSpill,
            resolvedDirectory,
            resolvedBlockSize,
            resolvedMemoryBudget,
            hasExplicitMemoryBudget,
            resolvedMaxSpillSize,
            hasExplicitMaxSpillSize,
            liveMemory,
            liveMaxSpill);
    }

    #endregion

    #region Path validation

    /// <summary>Validates and normalizes a caller-supplied spill directory path at the trust boundary.</summary>
    /// <param name="path">Non-null caller path.</param>
    /// <param name="parameterName">Name of the option parameter for error reporting.</param>
    /// <returns>The normalized full path.</returns>
    /// <exception cref="ArgumentException">The path is invalid, contains control characters, or names an existing
    /// regular file.</exception>
    private static string _ValidateAndNormalizeDirectory(string path, string parameterName)
    {
        // Security: Threat = path injection, null-byte truncation, or clobbering an existing regular file when opening
        // temporary spill storage. Mitigation = reject blank/control characters, normalize with Path.GetFullPath, and
        // refuse paths that already name a regular file. Rejected alternative = rejecting symlinks along ancestors
        // (breaks
        // macOS /var -> /private/var temporary directories). Residual risk = a TOCTOU race between validation and
        // directory creation is still handled fail-closed by FileSpillStorage.EnsureOpen.
        ArgumentException.ThrowIfNullOrWhiteSpace(path, parameterName);

        char[] invalidChars = Path.GetInvalidPathChars();
        for (int i = 0; i < path.Length; i++)
        {
            char c = path[i];
            if (char.IsControl(c) || Array.IndexOf(invalidChars, c) >= 0)
            {
                throw new ArgumentException(
                    "Spill directory path contains invalid or control characters.",
                    parameterName);
            }
        }

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new ArgumentException(
                Invariant($"Spill directory path '{path}' is not valid: {ex.Message}"),
                parameterName,
                ex);
        }

        if (File.Exists(fullPath))
        {
            throw new ArgumentException(
                Invariant($"Spill directory path '{fullPath}' refers to an existing file."),
                parameterName);
        }

        DirectoryInfo dirInfo = new(fullPath);
        if (dirInfo.Exists && dirInfo.LinkTarget is not null)
        {
            throw new ArgumentException(
                Invariant($"Spill directory path '{fullPath}' must not be a symbolic link or junction."),
                parameterName);
        }

        return fullPath;
    }

    #endregion
}
