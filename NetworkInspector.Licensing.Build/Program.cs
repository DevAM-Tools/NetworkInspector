// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing.Build;

/// <summary>Entry of the license tool that the build targets run. Not a public command; the targets are the
/// contract.</summary>
/// <remarks>Architecture: docs/architecture.md § Licensing.Build. Decision:
/// docs/decisions/license-build-tool.md.</remarks>
internal static class Program
{
    /// <summary>Parses the command line and runs the collection.</summary>
    /// <param name="args">The command line; see <see cref="CollectOptions.TryParse"/>.</param>
    /// <returns>0 written, 1 inventory errors (NILIC001–NILIC004 on standard error), 2 usage.</returns>
    internal static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (!CollectOptions.TryParse(args, out CollectOptions? options, out string? usage))
        {
            Console.Error.WriteLine(usage);
            return 2;
        }

        return LicenseCollector.Run(options, Console.Error);
    }
}
