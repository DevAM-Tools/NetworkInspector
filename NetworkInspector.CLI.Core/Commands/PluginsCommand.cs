// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.CLI.Commands;

/// <summary>
/// <c>ni plugins list [--json]</c>: the plugins of this run (built-in and from <c>plugins.paths</c>) with their state,
/// path,
/// license, load time, and what they contribute, preceded by the pre-scan summary. Text goes to the output writer as
/// lines;
/// <c>--json</c> writes one indented JSON document. The plugins are really loaded and started (the command opens the
/// same session as
/// <c>convert</c> and <c>export</c>), so the state column shows what a run would get, including plugins that failed to
/// start.
/// The list is the result of the command and goes to the output writer; load problems go to the error writer through
/// the session.
/// Stateless; thread-safe.
/// </summary>
internal static class PluginsCommand
{
    #region Public API

    /// <summary>Runs the plugins command.</summary>
    /// <param name="args">The arguments after the command name.</param>
    /// <param name="io">Output and error writers.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>The exit code.</returns>
    internal static Task<int> RunAsync(string[] args, CliIo io, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(io);
        return CliArgumentParsing.RunWithArgumentGuardAsync(() => _RunCoreAsync(args, io, cancellationToken), io.Error);
    }

    #endregion

    #region Private Helpers

    /// <summary>Parses the arguments and runs the sub-command.</summary>
    /// <param name="args">The arguments after the command name.</param>
    /// <param name="io">Output and error writers.</param>
    /// <param name="cancellationToken">Cancels the plugin load and start.</param>
    /// <returns>The exit code.</returns>
    /// <exception cref="ArgumentException">An option is unknown; the caller maps it to exit code 1.</exception>
    private static async Task<int> _RunCoreAsync(string[] args, CliIo io, CancellationToken cancellationToken)
    {
        // "list" is the only sub-command. No sub-command is a usage error; a help flag in place of it is a success.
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
            io.Error.WriteLine(Invariant($"Unknown plugins command: '{args[0]}'"));
            _PrintUsage(io.Error);
            return (int)ExitCode.ArgumentError;
        }

        // Options after "list": the settings options, --json, or help. Anything else is refused with exit code 1 (an
        // unknown
        // option is never ignored).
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

            throw new ArgumentException(Invariant($"Unknown option '{args[i]}' for 'plugins list'."));
        }

        // Open the session (settings, plugin load, plugin start) under two-stage stop handling and print the report it
        // holds.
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

            await using (session.ConfigureAwait(false))
            {
                stop.SetStep("listing plugins");
                try
                {
                    if (json)
                    {
                        io.Out.WriteLine(_ToJson(session.Report));
                    }
                    else
                    {
                        _WriteText(session.Report, io.Out);
                    }
                }
                finally
                {
                    stop.SetStep("stopping plugins");
                }
            }

            return (int)ExitCode.Success;
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Writes the summary line and one line per plugin: the columns are separated by two spaces and every free text
    /// goes through
    /// <see cref="Cell"/> so that a plugin line stays one line. Numbers use the invariant culture.
    /// </summary>
    /// <param name="report">The load report of the session.</param>
    /// <param name="output">The output writer.</param>
    private static void _WriteText(PluginLoadReport report, TextWriter output)
    {
        PrescanSummary prescan = report.Summary;
        output.WriteLine(
            Invariant($"Pre-scan: {prescan.CandidateFiles} candidate files, {prescan.InspectedFiles} inspected, {prescan.CachedFiles} from cache, ") +
            Invariant($"{prescan.PluginAssemblies} plugin assemblies, {prescan.InspectionTime.TotalMilliseconds:0.0} ms"));
        foreach (PluginRecord record in report.Plugins)
        {
            PluginIdentity identity = record.Identity;
            string kinds = string.Join(',', identity.Kinds);
            output.WriteLine(
                Invariant(
                    $"{Cell(identity.Name)}  {Cell(identity.Version)}  "
                    + $"{Cell(identity.RequiresHost)}  {Cell(kinds)}  {record.State}  "
                    + $"{Cell(record.Reason)}  {Cell(identity.Path)}  {Cell(_License(record))}  "
                    + $"load {record.LoadTime.TotalMilliseconds:0.0} ms  {Cell(_Counts(record))}"));
        }
    }

    /// <summary>
    /// Writes the report as one indented JSON document. Every value is written through the JSON writer, which escapes
    /// control
    /// characters and quotes, so text that a plugin controls (name, reason, descriptions) cannot break the document.
    /// Durations are
    /// rounded to 0.1 ms like in the text form.
    /// </summary>
    /// <param name="report">The load report of the session.</param>
    /// <returns>The JSON text.</returns>
    private static string _ToJson(PluginLoadReport report)
    {
        using MemoryStream stream = new();
        using (Utf8JsonWriter writer = new(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteStartObject("prescan");
            writer.WriteNumber("candidateFiles", report.Summary.CandidateFiles);
            writer.WriteNumber("inspectedFiles", report.Summary.InspectedFiles);
            writer.WriteNumber("cachedFiles", report.Summary.CachedFiles);
            writer.WriteNumber("pluginAssemblies", report.Summary.PluginAssemblies);
            writer.WriteNumber("inspectionMs", Math.Round(report.Summary.InspectionTime.TotalMilliseconds, 1));
            writer.WriteEndObject();
            writer.WriteStartArray("plugins");
            foreach (PluginRecord record in report.Plugins)
            {
                _WriteRecord(writer, record);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>Writes one plugin object: identity, state, dependencies, and the contributions grouped by kind (empty
    /// kinds are left out).</summary>
    /// <param name="writer">The JSON writer positioned inside the <c>plugins</c> array.</param>
    /// <param name="record">The plugin record.</param>
    private static void _WriteRecord(Utf8JsonWriter writer, PluginRecord record)
    {
        PluginIdentity identity = record.Identity;
        writer.WriteStartObject();
        writer.WriteString("name", identity.Name);
        writer.WriteString("uiName", identity.UiName);
        writer.WriteString("description", identity.Description);
        writer.WriteString("version", identity.Version);
        writer.WriteString("requiresHost", identity.RequiresHost);
        writer.WriteStartArray("kinds");
        foreach (string kind in identity.Kinds)
        {
            writer.WriteStringValue(kind);
        }

        writer.WriteEndArray();
        writer.WriteString("entryType", identity.EntryType);
        writer.WriteString("state", record.State.ToString());
        writer.WriteString("reason", record.Reason);
        writer.WriteString("path", identity.Path);
        writer.WriteBoolean("builtIn", identity.BuiltIn);
        writer.WriteString("license", _License(record));
        writer.WriteNumber("loadMs", Math.Round(record.LoadTime.TotalMilliseconds, 1));
        writer.WriteStartArray("dependencies");
        foreach (LicenseEntry dependency in record.Licenses?.Entries ?? [])
        {
            if (dependency.Kind != LicenseEntryKind.PluginDependency)
            {
                continue;
            }

            writer.WriteStartObject();
            writer.WriteString("name", dependency.Name);
            writer.WriteString("version", dependency.Version);
            writer.WriteString("license", dependency.License);
            writer.WriteString("holder", dependency.Holder);
            writer.WriteString("link", dependency.Link);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteStartObject("contributions");
        foreach (ContributionKind kind in _KindsInOrder(record))
        {
            writer.WriteStartArray(kind.Name);
            foreach (ContributionEntry entry in record.Contributions)
            {
                if (entry.Kind != kind)
                {
                    continue;
                }

                writer.WriteStartObject();
                writer.WriteString("name", entry.Name);
                writer.WriteString("description", entry.Description);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }

        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    /// <summary>The plugin's own license: the first inventory entry of kind
    /// <see cref="LicenseEntryKind.Plugin"/>.</summary>
    /// <param name="record">The plugin record.</param>
    /// <returns>The license name; <c>not stated</c> without an inventory or without an own entry.</returns>
    private static string _License(PluginRecord record)
    {
        foreach (LicenseEntry entry in record.Licenses?.Entries ?? [])
        {
            if (entry.Kind == LicenseEntryKind.Plugin)
            {
                return entry.License;
            }
        }

        return "not stated";
    }

    /// <summary>The contribution counts: <c>&lt;Kind&gt; &lt;n&gt;</c> joined by <c>, </c>, in the order of
    /// <see cref="_KindsInOrder"/>.</summary>
    /// <param name="record">The plugin record.</param>
    /// <returns>The counts; empty without contributions.</returns>
    private static string _Counts(PluginRecord record) =>
        string.Join(", ", _KindsInOrder(record).Select(kind =>
            Invariant($"{kind.Name} {record.Contributions.Count(entry => entry.Kind == kind)}")));

    /// <summary>
    /// The kinds a record holds: the Network Inspector kinds in their print order first (the words and order of earlier
    /// releases),
    /// then any other kind name in ordinal order.
    /// </summary>
    /// <param name="record">The plugin record.</param>
    /// <returns>Each kind with at least one entry, once.</returns>
    private static List<ContributionKind> _KindsInOrder(PluginRecord record)
    {
        List<ContributionKind> kinds = [];
        foreach (ContributionKind kind in NetworkInspectorContributionKinds.All)
        {
            if (record.Contributions.Any(entry => entry.Kind == kind))
            {
                kinds.Add(kind);
            }
        }

        List<ContributionKind> others = [.. record.Contributions.Select(static entry => entry.Kind)
            .Where(static kind => !NetworkInspectorContributionKinds.All.Contains(kind)).Distinct()];
        others.Sort(static (left, right) => string.CompareOrdinal(left.Name, right.Name));
        kinds.AddRange(others);
        return kinds;
    }

    /// <summary>
    /// The text of one column of a plugin line: a dash for an empty or missing text, so the columns never collapse, and
    /// no
    /// control characters, because the reason of a failed plugin can be a multi-line exception message and the row must
    /// stay
    /// one line (the JSON form escapes them itself). Internal so that the tests can pin the exact cleaning.
    /// </summary>
    /// <param name="text">The text of the column; may be <see langword="null"/>.</param>
    /// <returns>A dash, or the text with control characters replaced by spaces.</returns>
    internal static string Cell(string? text) =>
        string.IsNullOrEmpty(text)
            ? "-"
            : CliLogFile.SingleLine(text);

    /// <summary>Prints usage information for the plugins command.</summary>
    private static void _PrintUsage(TextWriter error)
    {
        error.WriteLine("Usage: ni plugins list [--json] [options]");
        error.WriteLine();
        error.WriteLine("List the plugins of this run: built-in plugins and those found through the setting plugins.paths.");
        error.WriteLine();
        error.WriteLine("Options:");
        error.WriteLine("  --json                Write one JSON document instead of text lines");
        error.WriteLine("  --profile <name>      Settings profile (must exist; 'default' is created on first use)");
        error.WriteLine("  --settings-path <dir> Base directory for settings storage");
        error.WriteLine("  --set <key>=<value>   Override one setting for this run only, e.g. --set settings.maxFileSize=1GiB (repeatable;");
        error.WriteLine("                        a limit takes a number with a unit, or off; see ni settings describe --limits)");
        error.WriteLine("  -h, --help            Show this help message");
        error.WriteLine();
        error.WriteLine("Each line: name, version, tier, state, reason, path, license, load time, and what the plugin contributes.");
        error.WriteLine("Plugin folders are set with: ni settings set plugins.paths <folder> --scope application");
    }

    #endregion
}
