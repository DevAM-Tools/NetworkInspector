// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace BrokenInventory.Application;

/// <summary>A test application whose embedded license inventory is cut in the middle of an entry: the popup shows the
/// problem and
/// refuses acceptance.</summary>
public static class Program
{
    /// <summary>Starts the application.</summary>
    /// <param name="args">The process arguments.</param>
    /// <returns>The exit code.</returns>
    public static async Task<int> Main(string[] args)
    {
        BaseApplicationBuilder builder = BaseApplication.CreateBuilder(args,
            ApplicationIdentity.FromEntryAssembly("BrokenInventory.Application", "Broken Inventory", "BrokenInventoryApplication"));
        return await builder.Build().RunAsync().ConfigureAwait(false);
    }
}
