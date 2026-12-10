// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing.Build;

/// <summary>Public CLI entry point for invoking the offline license collector in-process or from build
/// targets.</summary>
/// <remarks>Architecture: docs/architecture.md § Licensing.Build. Decision:
/// docs/decisions/license-build-tool.md.</remarks>
public static class LicenseBuildCli
{
    /// <summary>Parses command-line arguments and runs the license collection, writing diagnostics to
    /// <paramref name="errors"/>.</summary>
    /// <param name="args">The command-line arguments (<c>collect ...</c>).</param>
    /// <param name="errors">Destination for usage errors and MSBuild-formatted diagnostics.</param>
    /// <returns>0 when the inventory was written, 1 on inventory errors (NILIC001–NILIC004), 2 on usage
    /// errors.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="args"/> or <paramref name="errors"/> is
    /// <see langword="null"/>.</exception>
    public static int Run(string[] args, TextWriter errors)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(errors);
        if (!CollectOptions.TryParse(args, out CollectOptions? options, out string? usage))
        {
            errors.WriteLine(usage);
            return 2;
        }

        return LicenseCollector.Run(options, errors);
    }
}

/// <summary>Process entry point of the license build tool.</summary>
internal static class Program
{
    /// <summary>Configures UTF-8 console encodings and delegates to <see cref="LicenseBuildCli.Run"/>.</summary>
    /// <param name="args">The command line.</param>
    /// <returns>0 written, 1 inventory errors, 2 usage.</returns>
    internal static int Main(string[] args)
    {
        Console.InputEncoding = Encoding.UTF8;
        Console.OutputEncoding = Encoding.UTF8;
        return LicenseBuildCli.Run(args, Console.Error);
    }
}
