// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.CLI.Commands;

/// <summary>
/// <c>ni interfaces list [--json]</c>: enumerates local network capture interfaces and prints each adapter's shell-safe
/// <c>Selector</c>, display name, operational status, loopback flag, MAC address, assigned IPs, and description.
/// Text goes to <see cref="CliIo.Out"/> as single sanitized lines; <c>--json</c> writes one indented JSON document.
/// Stateless; thread-safe.
/// </summary>
internal static class InterfacesCommand
{
    #region Public API

    /// <summary>Runs the <c>interfaces</c> command.</summary>
    /// <param name="args">Arguments after <c>interfaces</c>.</param>
    /// <param name="io">Output and error writers, plus optional test probe.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>The CLI exit code (<c>0</c> success, <c>1</c> argument error, <c>2</c> driver/permission/limit
    /// error).</returns>
    internal static Task<int> RunAsync(string[] args, CliIo io, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(io);
        return CliArgumentParsing.RunWithArgumentGuardAsync(() => _RunCoreAsync(args, io, cancellationToken), io.Error);
    }

    #endregion

    #region Private helpers

    /// <summary>Parses arguments, opens settings session so <c>live.maxInterfaces</c> applies, and prints discovered
    /// interfaces.</summary>
    private static async Task<int> _RunCoreAsync(string[] args, CliIo io, CancellationToken cancellationToken)
    {
        if (args.Length == 0)
        {
            _PrintUsage(io.Error);
            return (int)ExitCode.ArgumentError;
        }

        if (CliArgumentParsing.IsHelpFlag(args[0]))
        {
            _PrintUsage(io.Error);
            return (int)ExitCode.Success;
        }

        if (!string.Equals(args[0], "list", StringComparison.OrdinalIgnoreCase))
        {
            io.Error.WriteLine(Invariant($"Unknown interfaces command: '{args[0]}'"));
            _PrintUsage(io.Error);
            return (int)ExitCode.ArgumentError;
        }

        bool json = false;
        CliSettingsOptionsBuilder settings = new();
        for (int i = 1; i < args.Length; i++)
        {
            if (CliArgumentParsing.ParseSettingsOption(args, ref i, settings))
            {
                continue;
            }

            if (CliArgumentParsing.IsHelpFlag(args[i]))
            {
                _PrintUsage(io.Error);
                return (int)ExitCode.Success;
            }

            if (string.Equals(args[i], "--json", StringComparison.OrdinalIgnoreCase))
            {
                json = true;
                continue;
            }

            throw new ArgumentException(Invariant($"Unknown option '{args[i]}' for 'interfaces list'."));
        }

        CliSettingsOptions builtSettings = settings.Build();
        return await CliCommandSupport.RunWithStopAsync(io, async stop =>
        {
            stop.SetStep("starting plugins");
            (CliPluginSession? session, int openExit) = await CliPluginSession.OpenAsync(builtSettings, io, stop
                .InputStopToken)
                .ConfigureAwait(false);
            if (session is null)
            {
                return openExit;
            }

            IReadOnlyList<LiveInterfaceInfo>? interfaces;
            LiveCaptureError? error;
            bool ok;

            await using (session.ConfigureAwait(false))
            {
                stop.SetStep("listing interfaces");
                try
                {
                    LiveSourceOptions options = new()
                    {
                        LiveLimits = definition => session.ProfileSettings.ReadOnly.GetLiveLimit(definition.Key),
                    };

                    ok = io.InterfaceProbe is { } probe
                        ? probe(options, out interfaces, out error)
                        : LiveSource.TryListInterfaces(out interfaces, out error, options);
                }
                finally
                {
                    stop.SetStep("stopping plugins");
                }
            }

            if (!ok)
            {
                string reason = error?.Message
                    ?? "Unable to enumerate capture interfaces.";
                if (json)
                {
                    io.Out.WriteLine(_ToJson(available: false, unavailableReason: reason, interfaces: []));
                }

                io.Error.WriteLine("Error: " + CliLogFile.SingleLine(reason));
                return (int)ExitCode.SourceOpenError;
            }

            if (json)
            {
                io.Out.WriteLine(_ToJson(available: true, unavailableReason: null, interfaces: interfaces!));
            }
            else
            {
                _WriteText(interfaces!, io.Out);
            }

            return (int)ExitCode.Success;
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Writes the header count line followed by one sanitized single-line row per capture interface.</summary>
    private static void _WriteText(IReadOnlyList<LiveInterfaceInfo> interfaces, TextWriter output)
    {
        output.WriteLine(Invariant($"Interfaces: {interfaces.Count}"));
        for (int i = 0; i < interfaces.Count; i++)
        {
            LiveInterfaceInfo item = interfaces[i];
            string status = item.IsUp
                ? "Up"
                : "Down";
            string loopback = item.IsLoopback
                ? "Loopback"
                : "-";
            string mac = item.MacAddress.HasValue
                ? Invariant($"{item.MacAddress.Value}")
                : "-";
            string addresses = item.Addresses.Count > 0
                ? string.Join(",", item.Addresses)
                : "-";

            output.WriteLine(
                Invariant(
                    $"{PluginsCommand.Cell(item.Selector)}  {PluginsCommand.Cell(item.UiName)}  "
                    + $"{status}  {loopback}  {PluginsCommand.Cell(mac)}  "
                    + $"{PluginsCommand.Cell(addresses)}  {PluginsCommand.Cell(item.Description)}"));
        }
    }

    /// <summary>Serializes the interface discovery result as deterministic indented camelCase JSON.</summary>
    private static string _ToJson(bool available, string? unavailableReason,
        IReadOnlyList<LiveInterfaceInfo> interfaces)
    {
        using MemoryStream stream = new();
        using (Utf8JsonWriter writer = new(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteBoolean("available", available);
            if (unavailableReason is null)
            {
                writer.WriteNull("unavailableReason");
            }
            else
            {
                writer.WriteString("unavailableReason", unavailableReason);
            }

            writer.WriteStartArray("interfaces");
            for (int i = 0; i < interfaces.Count; i++)
            {
                LiveInterfaceInfo item = interfaces[i];
                writer.WriteStartObject();
                writer.WriteString("selector", item.Selector);
                writer.WriteString("deviceName", item.DeviceName);
                writer.WriteString("uiName", item.UiName);
                if (item.Description is null)
                {
                    writer.WriteNull("description");
                }
                else
                {
                    writer.WriteString("description", item.Description);
                }

                if (item.MacAddress.HasValue)
                {
                    writer.WriteString("macAddress", Invariant($"{item.MacAddress.Value}"));
                }
                else
                {
                    writer.WriteNull("macAddress");
                }

                writer.WriteStartArray("addresses");
                for (int j = 0; j < item.Addresses.Count; j++)
                {
                    writer.WriteStringValue(item.Addresses[j]);
                }

                writer.WriteEndArray();
                writer.WriteBoolean("isLoopback", item.IsLoopback);
                writer.WriteBoolean("isUp", item.IsUp);
                if (item.SpeedBitsPerSecond.HasValue)
                {
                    writer.WriteNumber("speedBitsPerSecond", item.SpeedBitsPerSecond.Value);
                }
                else
                {
                    writer.WriteNull("speedBitsPerSecond");
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>Prints usage information for the <c>interfaces</c> command.</summary>
    private static void _PrintUsage(TextWriter error)
    {
        error.WriteLine("Usage: ni interfaces list [--json] [options]");
        error.WriteLine();
        error.WriteLine("List local network capture interfaces and their CLI-ready selectors.");
        error.WriteLine();
        error.WriteLine("Options:");
        error.WriteLine("  --json                Write one JSON document instead of text lines");
        error.WriteLine("  --profile <name>      Settings profile (must exist; 'default' is created on first use)");
        error.WriteLine("  --settings-path <dir> Base directory for settings storage");
        error.WriteLine("  --set <key>=<value>   Override one setting for this run only, e.g. --set live.maxInterfaces=64");
        error.WriteLine("  -h, --help            Show this help message");
        error.WriteLine();
        error.WriteLine("Paste the selector column into: ni convert live:interface=<selector>,duration=5s -o capture.pcapng");
    }

    #endregion
}
