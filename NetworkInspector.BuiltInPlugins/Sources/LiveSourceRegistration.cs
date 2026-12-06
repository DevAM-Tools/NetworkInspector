// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BuiltInPlugins;

/// <summary>
/// The <c>Live</c> source kind: captures live frames from a local operating-system interface via
/// <see cref="LiveSource"/>.
/// The registration returns the <see cref="LiveSource"/> itself (no wrapper type) and maps plugin/CLI options onto
/// <see cref="LiveSourceOptions"/>. Stateless; the factory may run concurrently.
/// </summary>
/// <remarks>
/// Sync: option names match <c>NetworkInspector.CLI/README.md</c> § Inputs and
/// <c>NetworkInspector.Sources.Live/README.md</c> § Options Reference.
/// </remarks>
internal static class LiveSourceRegistration
{
    #region Constants

    /// <summary>Kind name of the registration.</summary>
    internal const string Kind = "Live";

    /// <summary>Option name: required interface selector (device name, Windows GUID without braces, unique UI name, or
    /// <c>"any"</c>).</summary>
    internal const string InterfaceOption = "interface";

    /// <summary>Option name: optional kernel BPF capture filter expression.</summary>
    internal const string FilterOption = "filter";

    /// <summary>Option name: whether promiscuous capture mode is requested.</summary>
    internal const string PromiscuousOption = "promiscuous";

    /// <summary>Option name: whether packets are delivered immediately instead of buffered until read
    /// timeout.</summary>
    internal const string ImmediateOption = "immediate";

    /// <summary>Option name: native packet buffer read timeout in milliseconds (1 to 60,000).</summary>
    internal const string ReadTimeoutMsOption = "readTimeoutMs";

    /// <summary>Option name: maximum number of frames to capture before stopping cleanly (0 = unlimited).</summary>
    internal const string CountOption = "count";

    /// <summary>Option name: optional maximum wall-clock duration (for example <c>5s</c>, <c>500ms</c>).</summary>
    internal const string DurationOption = "duration";

    /// <summary>Largest non-zero slab size accepted by <see cref="LiveSourceOptions.FrameSlabSize"/> (16
    /// MiB).</summary>
    private const long _MaxFrameSlabBytes = 16L * 1024 * 1024;

    /// <summary>Largest duration representable as positive <see cref="TimeSpan"/> milliseconds (365 days).</summary>
    private const long _MaxDurationMs = 365L * 24 * 60 * 60 * 1_000;

    #endregion

    #region Internal API

    /// <summary>
    /// Creates the registration that <see cref="LiveSourcePlugin"/> adds with <see cref="IPluginBuilder.AddSource"/>.
    /// Tests may pass an in-memory <paramref name="opener"/> delegate so no real host capture interface is opened.
    /// </summary>
    /// <param name="opener">Optional opener override used exclusively by automated tests.</param>
    /// <returns>The registration record.</returns>
    internal static SourceRegistration Create(
        Func<string, LiveSourceOptions, (IFrameSource? Source, LiveCaptureError? Error)>? opener = null) => new(
        Kind: Kind,
        UiName: "Live interface",
        Description: "Captures live network frames from a local operating-system interface via Npcap or libpcap.",
        FileExtensions: [],
        AllowsMultipleFiles: false,
        RegisterOptions: _RegisterOptions,
        Create: (SourceRequest request, [NotNullWhen(true)] out IFrameSource? source, [NotNullWhen(
            false)] out PluginError? error) =>
            _TryCreate(request, opener, out source, out error));

    #endregion

    #region Private helpers

    /// <summary>Registers all <c>Live</c> source options and <see cref="LiveLimits.All"/> limit overrides.</summary>
    private static void _RegisterOptions(SettingsRegistrar options)
    {
        options.RegisterStringSetting(InterfaceOption, "Interface", "", "",
            description: "Required capture interface selector: OS device name, Windows GUID without braces, unique UI name, or 'any' (see 'ni interfaces list').");
        options.RegisterStringSetting(FilterOption, "Capture filter", "", "",
            description: "Optional kernel BPF capture filter expression (for example 'udp and port 53').");
        options.RegisterBoolSetting(PromiscuousOption, "Promiscuous mode", "", true,
            description: "When true, enables promiscuous mode on the capture interface if supported.");
        options.RegisterBoolSetting(ImmediateOption, "Immediate mode", "", true,
            description: "When true, delivers packets immediately instead of waiting for readTimeoutMs.");
        options.RegisterI64Setting(ReadTimeoutMsOption, "Read timeout (ms)", "", 10, min: 1, max: 60_000,
            description: "Native packet buffer read timeout in milliseconds (1 to 60000).");
        options.RegisterI64Setting(CountOption, "Frames", "", 0, min: 0, max: ArrayIndexIdRange.MaxCount,
            description: "Maximum number of frames to capture before stopping cleanly; 0 captures until stopped.");
        options.RegisterStringSetting(DurationOption, "Duration", "", "",
            description: "Optional maximum capture duration (for example 5s, 500ms, 2min); empty captures until stopped.");
        FileSourceOptions.RegisterUiName(options);
        FileSourceOptions.RegisterErrorTolerance(options);
        options.RegisterI64Setting(
            FileSourceOptions.FrameSlabOption,
            "Frame slab size",
            "",
            LiveSourceOptions.DefaultFrameSlabSize,
            min: 0,
            max: _MaxFrameSlabBytes,
            description: "Size in bytes of shared uninitialized frame buffers; 0 allocates one array per frame, otherwise 1024 to 16777216.");
        foreach (LimitDefinition definition in LiveLimits.All)
        {
            options.RegisterLimitOption(definition);
        }
    }

    /// <summary>Validates request options and opens a <see cref="LiveSource"/> (or invokes the test opener).</summary>
    private static bool _TryCreate(
        SourceRequest request,
        Func<string, LiveSourceOptions, (IFrameSource? Source, LiveCaptureError? Error)>? opener,
        [NotNullWhen(true)] out IFrameSource? source,
        [NotNullWhen(false)] out PluginError? error)
    {
        ArgumentNullException.ThrowIfNull(request);

        source = null;
        if (request.Paths.Count != 0)
        {
            error = new PluginError(PluginErrorCode.InvalidOption, "The Live source reads no files.", FileSourceOptions.PathsOption);
            return false;
        }

        ReadOnlySettingsManagerView values = request.Options;
        string selector = OptionValues.GetString(values, InterfaceOption).Trim();
        if (selector.Length == 0)
        {
            error = new PluginError(
                PluginErrorCode.InvalidOption,
                "The Live source requires 'interface' (run 'ni interfaces list' to see selectors, e.g., live:interface=any or live:interface=eth0).",
                InterfaceOption);
            return false;
        }

        if (!FileSourceOptions.TryGetFrameSlab(values, out int slabBytes, out error))
        {
            return false;
        }

        if (!_TryParseDuration(OptionValues.GetString(values, DurationOption), out TimeSpan? maxDuration, out error))
        {
            return false;
        }

        string rawFilter = OptionValues.GetString(values, FilterOption);
        LiveSourceOptions liveOptions = new()
        {
            UiName = FileSourceOptions.GetUiName(values),
            CaptureFilter = string.IsNullOrWhiteSpace(rawFilter)
                ? null
                : rawFilter,
            Promiscuous = OptionValues.GetBool(values, PromiscuousOption),
            ImmediateMode = OptionValues.GetBool(values, ImmediateOption),
            ReadTimeout = TimeSpan.FromMilliseconds(OptionValues.GetI64(values, ReadTimeoutMsOption)),
            MaxFrames = OptionValues.GetI64(values, CountOption),
            MaxDuration = maxDuration,
            FrameSlabSize = slabBytes,
            ErrorTolerance = FileSourceOptions.GetErrorTolerance(values),
            LiveLimits = definition => FileSourceOptions.GetLiveLimit(request, definition),
        };

        if (opener is not null)
        {
            (IFrameSource? testSource, LiveCaptureError? testError) = opener(selector, liveOptions);
            if (testSource is not null)
            {
                source = testSource;
                error = null;
                return true;
            }

            error = _MapError(testError ?? new LiveCaptureError(LiveCaptureErrorCode.ActivationFailed, "Live capture opener returned no source."));
            return false;
        }

        if (LiveSource.TryOpen(selector, out LiveSource? opened, out LiveCaptureError? liveError, liveOptions))
        {
            source = opened;
            error = null;
            return true;
        }

        error = _MapError(liveError!.Value);
        return false;
    }

    /// <summary>Parses an optional duration option using <see cref="LimitUnits.Duration"/> (base unit:
    /// milliseconds).</summary>
    private static bool _TryParseDuration(string raw, out TimeSpan? duration, [NotNullWhen(
        false)] out PluginError? error)
    {
        duration = null;
        error = null;
        ReadOnlySpan<char> trimmed = raw.AsSpan().Trim();
        if (trimmed.IsEmpty)
        {
            return true;
        }

        if (trimmed.Equals("off", StringComparison.OrdinalIgnoreCase))
        {
            error = new PluginError(
                PluginErrorCode.InvalidOption,
                "Duration must be a positive time span such as '5s' or '500ms' (omit duration for unlimited capture).",
                DurationOption);
            return false;
        }

        if (!LimitUnits.Duration.TryParse(trimmed, _MaxDurationMs, out long ms, out string? problem) || ms <= 0)
        {
            string message = problem is null
                ? "Duration must be strictly positive (for example '5s' or '500ms')."
                : Invariant($"Invalid duration '{raw}': {problem}");
            error = new PluginError(PluginErrorCode.InvalidOption, message, DurationOption);
            return false;
        }

        duration = TimeSpan.FromMilliseconds(ms);
        return true;
    }

    /// <summary>Maps a <see cref="LiveCaptureError"/> to the matching <see cref="PluginError"/> code and option
    /// name.</summary>
    private static PluginError _MapError(LiveCaptureError error) => error.Code switch
    {
        LiveCaptureErrorCode.InvalidOption => new PluginError(PluginErrorCode.InvalidOption, error.Message,
            InterfaceOption),
        LiveCaptureErrorCode.InvalidFilter => new PluginError(PluginErrorCode.InvalidOption, error.Message,
            FilterOption),
        LiveCaptureErrorCode.InterfaceNotFound => new PluginError(PluginErrorCode.FileNotFound, error.Message,
            InterfaceOption),
        LiveCaptureErrorCode.PermissionDenied or LiveCaptureErrorCode.DriverNotInstalled =>
            new PluginError(PluginErrorCode.FileUnreadable, error.Message, InterfaceOption),
        _ => new PluginError(PluginErrorCode.Failed, error.Message),
    };

    #endregion
}
