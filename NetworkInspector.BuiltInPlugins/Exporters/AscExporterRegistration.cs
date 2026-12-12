// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BuiltInPlugins;

/// <summary>
/// The <c>ASC</c> frame exporter. The registration returns the Core <see cref="AscExporter"/> itself. Stateless; the
/// factory may run concurrently.
/// </summary>
internal static class AscExporterRegistration
{
    #region Constants

    /// <summary>Format name of the registration.</summary>
    internal const string Format = "ASC";

    /// <summary>Option name: fraction digits of the line timestamps.</summary>
    private const string _DecimalsOption = "timestampDecimals";

    #endregion

    #region Internal API

    /// <summary>Creates the registration the exporters plugin adds with
    /// <see cref="IPluginBuilder.AddFrameExporter"/>.</summary>
    /// <returns>The registration record.</returns>
    internal static ExporterRegistration<IFrameListener> Create() => new(
        Format: Format,
        UiName: "Vector ASC",
        Description: "Writes CAN and CAN FD frames as a Vector CANalyzer ASCII log.",
        FileExtension: ".asc",
        RegisterOptions: _RegisterOptions,
        Creation: ExporterCreation.ForStreams<IFrameListener>(_TryCreate));

    #endregion

    #region Private Helpers

    /// <summary>Registers the options with the range of the Core exporter builder.</summary>
    private static void _RegisterOptions(SettingsRegistrar options)
    {
        // The default is the minimum (6 digits), the precision CANoe writes; 9 digits keep a nanosecond round trip.
        options.RegisterI64Setting(_DecimalsOption, "Timestamp decimals", "", AscExporter.MinTimestampDecimals,
            min: AscExporter.MinTimestampDecimals, max: AscExporter.MaxTimestampDecimals,
            description: "Fraction digits of the line timestamps: 6 (microseconds, what CANoe writes) to 9 (nanoseconds).");
        options.RegisterStringSetting(FileSourceOptions.TimeZoneOption, "Timestamp time zone", "", "UTC",
            description: "Time zone of the written absolute header timestamps: UTC, Local, or a system time zone id.");
    }

    /// <summary>Creates the Core ASC exporter.</summary>
    private static bool _TryCreate(StreamExportRequest request, [NotNullWhen(true)] out IFrameListener? listener,
        [NotNullWhen(false)] out PluginError? error)
    {
        ArgumentNullException.ThrowIfNull(request);

        listener = null;
        ReadOnlySettingsManagerView values = request.Options;
        if (!FileSourceOptions.TryGetTimeZone(values, out TimeZoneInfo? zone, out error))
        {
            return false;
        }

        // The bounds of the setting equal the builder range, so the cast is safe.
        int decimals = (int)OptionValues.GetI64(values, _DecimalsOption);
        return ExporterBuild.TryBuildOnTarget<IFrameListener>(
            () => AscExporter.CreateBuilder()
                .ToTarget(request.Target)
                .WithTimestampDecimals(decimals)
                .WithTimestampTimeZone(zone)
                .WithCancellationToken(request.CancellationToken)
                .Build(),
            out listener, out error);
    }

    #endregion
}
