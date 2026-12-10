// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.CLI.Commands;

/// <summary>
/// <c>ni licenses [--summary | --json]</c>: prints the embedded open-source license inventory and third-party notices
/// of this CLI build to <see cref="CliIo.Out"/> without loading plugins. Stateless; thread-safe.
/// </summary>
internal static class LicensesCommand
{
    #region Public API

    /// <summary>Runs the licenses command.</summary>
    /// <param name="args">The arguments after the command name.</param>
    /// <param name="io">Output and error writers.</param>
    /// <param name="inventoryAssembly">Optional assembly carrying the embedded
    /// <see cref="LicenseInventory.ResourceName"/> resource; defaults to the entry assembly.</param>
    /// <returns>The exit code (0 ok, 1 usage error, 3 missing/unreadable inventory).</returns>
    internal static int Run(string[] args, CliIo io, Assembly? inventoryAssembly = null)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(io);
        return CliArgumentParsing.RunWithArgumentGuard(() => _RunCore(args, io, inventoryAssembly), io.Error);
    }

    #endregion

    #region Private Helpers

    /// <summary>Parses flags and emits the requested license output.</summary>
    /// <param name="args">The arguments after the command name.</param>
    /// <param name="io">Output and error writers.</param>
    /// <param name="inventoryAssembly">Optional assembly carrying the embedded resource.</param>
    /// <returns>The exit code.</returns>
    private static int _RunCore(string[] args, CliIo io, Assembly? inventoryAssembly)
    {
        bool summary = false;
        bool json = false;
        for (int index = 0; index < args.Length; index++)
        {
            string arg = args[index];
            if (CliArgumentParsing.IsHelpFlag(arg))
            {
                _PrintUsage(io.Error);
                return (int)ExitCode.Success;
            }

            if (string.Equals(arg, "--summary", StringComparison.OrdinalIgnoreCase))
            {
                summary = true;
                continue;
            }

            if (string.Equals(arg, "--json", StringComparison.OrdinalIgnoreCase))
            {
                json = true;
                continue;
            }

            if (arg.StartsWith('-'))
            {
                return _UsageError(Invariant($"Unknown option for licenses: {arg}"), io);
            }

            return _UsageError(Invariant($"'licenses' takes no positional arguments (unexpected '{arg}')."), io);
        }

        if (summary && json)
        {
            return _UsageError("Specify at most one of --summary or --json.", io);
        }

        Assembly? sourceAssembly = inventoryAssembly ?? Assembly.GetEntryAssembly();
        if (sourceAssembly is null)
        {
            io.Error.WriteLine("Error: no entry assembly is available to read the embedded license inventory.");
            return (int)ExitCode.RuntimeError;
        }

        if (!LicenseInventory.TryReadEmbedded(sourceAssembly, LicenseInventory.DefaultMaxInventoryBytes,
            out LicenseInventory? inventory, out string? problem))
        {
            io.Error.WriteLine("Error: " + problem);
            return (int)ExitCode.RuntimeError;
        }

        if (json)
        {
            using MemoryStream buffer = new();
            inventory.Write(buffer);
            io.Out.Write(Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length));
            return (int)ExitCode.Success;
        }

        if (summary)
        {
            _WriteSummary(inventory, io.Out);
            return (int)ExitCode.Success;
        }

        io.Out.Write(inventory.FormatNoticesText());
        return (int)ExitCode.Success;
    }

    /// <summary>Writes the hash, summary counts, and concise entry list to <paramref name="output"/>.</summary>
    /// <param name="inventory">The canonical inventory.</param>
    /// <param name="output">The output writer.</param>
    private static void _WriteSummary(LicenseInventory inventory, TextWriter output)
    {
        string hash = LicenseHash.Compute(inventory.Entries);
        output.WriteLine(Invariant($"Inventory hash: sha256 {hash}"));
        output.WriteLine(Invariant($"Entries: {inventory.Entries.Count}"));
        output.WriteLine("Licenses:");
        foreach (LicenseSummaryItem item in inventory.Summary())
        {
            output.WriteLine(Invariant($"  {item.License}: {item.Count}"));
        }

        output.WriteLine("Components:");
        foreach (LicenseEntry entry in inventory.Entries)
        {
            output.WriteLine(Invariant(
                $"  [{LicenseHash.KindName(entry.Kind)}] {entry.Name} {entry.Version} — {entry.License} — {entry.Holder}"));
        }
    }

    /// <summary>Reports wrong arguments with one error line and the usage.</summary>
    /// <param name="message">The error detail.</param>
    /// <param name="io">Output and error writers.</param>
    /// <returns><see cref="ExitCode.ArgumentError"/>.</returns>
    private static int _UsageError(string message, CliIo io)
    {
        io.Error.WriteLine("Error: " + message);
        _PrintUsage(io.Error);
        return (int)ExitCode.ArgumentError;
    }

    /// <summary>Prints usage information for the licenses command.</summary>
    /// <param name="error">The diagnostics writer.</param>
    private static void _PrintUsage(TextWriter error)
    {
        error.WriteLine("Usage: ni licenses [--summary | --json]");
        error.WriteLine();
        error.WriteLine("Print open-source licenses and third-party notices bundled with this CLI. Plugins are not loaded.");
        error.WriteLine();
        error.WriteLine("Options:");
        error.WriteLine("  --summary                     Print inventory hash, license counts, and component list");
        error.WriteLine("  --json                        Print the canonical NetworkInspector.Licenses.json document");
        error.WriteLine("  -h, --help                    Show this help message");
    }

    #endregion
}
