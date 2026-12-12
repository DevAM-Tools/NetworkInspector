// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BuiltInPlugins;

/// <summary>
/// The <c>PCAPNG</c> frame exporter. The registration returns the Core <see cref="PcapngExporter"/> itself. Stateless;
/// the
/// factory may run concurrently.
/// </summary>
internal static class PcapngExporterRegistration
{
    #region Constants

    /// <summary>Format name of the registration.</summary>
    internal const string Format = "PCAPNG";

    /// <summary>Option name: maximum stored bytes per packet.</summary>
    private const string _SnapLengthOption = "snapLength";

    /// <summary>Option name: timestamp resolution.</summary>
    private const string _ResolutionOption = "timestampResolution";

    /// <summary>Option name: comment of the section header.</summary>
    private const string _CommentOption = "comment";

    /// <summary>Exponent of nanosecond resolution (10^-9), the exporter default.</summary>
    private const byte _NanosecondExponent = 9;

    /// <summary>Exponent of microsecond resolution (10^-6).</summary>
    private const byte _MicrosecondExponent = 6;

    #endregion

    #region Internal API

    /// <summary>Creates the registration the exporters plugin adds with
    /// <see cref="IPluginBuilder.AddFrameExporter"/>.</summary>
    /// <returns>The registration record.</returns>
    internal static ExporterRegistration<IFrameListener> Create() => new(
        Format: Format,
        UiName: "PCAPNG",
        Description: "Writes frames as a PCAP Next Generation capture file.",
        FileExtension: ".pcapng",
        RegisterOptions: _RegisterOptions,
        Creation: ExporterCreation.ForStreams<IFrameListener>(_TryCreate));

    #endregion

    #region Private Helpers

    /// <summary>Registers the options with the defaults of the Core exporter builder.</summary>
    private static void _RegisterOptions(SettingsRegistrar options)
    {
        options.RegisterLimitOption(ExporterLimits.PcapngSnapLength);
        options.RegisterU64Setting(_SnapLengthOption, "Snap length", "", 0, min: 0,
            max: (ulong)ExporterLimits.PcapngSnapLength.Maximum,
            description: "Maximum bytes stored per packet; 0 uses export.pcapngSnapLength (default 128 MiB, or off). A longer frame is cut and reported once.");
        options.RegisterEnumSetting(_ResolutionOption, "Timestamp resolution", "", 0,
            EnumSettingMetadata.FromPairs([("nanoseconds", 0), ("microseconds", 1)]),
            description: "Resolution of the written timestamps: nanoseconds or microseconds.");
        options.RegisterStringSetting(_CommentOption, "Comment", "", "",
            description: "Comment stored in the section header; empty stores none.");
    }

    /// <summary>Creates the Core PCAPNG exporter.</summary>
    private static bool _TryCreate(StreamExportRequest request, [NotNullWhen(true)] out IFrameListener? listener,
        [NotNullWhen(false)] out PluginError? error)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Read the options; the bounds of the settings make the snap length cast safe.
        ReadOnlySettingsManagerView values = request.Options;
        uint snapLength = (uint)OptionValues.GetU64(values, _SnapLengthOption);
        byte resolution = OptionValues.GetEnumName(values, _ResolutionOption) == "microseconds"
            ? _MicrosecondExponent
            : _NanosecondExponent;
        string comment = OptionValues.GetString(values, _CommentOption);

        // The Core builder refuses a comment above the 16-bit option length of the format; checking here lets the error
        // name
        // the option (the shared build step cannot tell which option was at fault).
        if (System.Text.Encoding.UTF8.GetByteCount(comment) > ushort.MaxValue)
        {
            listener = null;
            error = new PluginError(PluginErrorCode.InvalidOption,
                "The comment must be at most 65535 UTF-8 bytes (the 16-bit option length of PCAPNG).", _CommentOption);
            return false;
        }

        return ExporterBuild.TryBuildOnTarget<IFrameListener>(
            () =>
            {
                bool hasExplicitSnap = snapLength != 0;
                ExporterLimits limits = new(
                    pcapngSnapLength: hasExplicitSnap
                        ? null
                        : values.GetLiveLimit(ExporterLimits.PcapngSnapLength.LocalName));
                PcapngExporter.Builder builder = PcapngExporter.CreateBuilder()
                    .ToTarget(request.Target)
                    .WithTimestampResolution(resolution)
                    .WithLimits(limits)
                    .WithCancellationToken(request.CancellationToken);

                if (hasExplicitSnap)
                {
                    builder.WithSnapLength(LimitValue.Of(snapLength));
                }

                if (comment.Length != 0)
                {
                    builder.WithComment(comment);
                }

                return builder.Build();
            },
            out listener, out error);
    }

    #endregion
}
