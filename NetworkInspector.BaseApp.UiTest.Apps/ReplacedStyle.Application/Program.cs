// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace ReplacedStyle.Application;

/// <summary>A test application that replaces the base component sheet with its own; the token sheet stays.</summary>
public static class Program
{
    /// <summary>Starts the application.</summary>
    /// <param name="args">The process arguments.</param>
    /// <returns>The exit code.</returns>
    public static async Task<int> Main(string[] args)
    {
        BaseApplicationBuilder builder = BaseApplication.CreateBuilder(args,
            ApplicationIdentity.FromEntryAssembly("ReplacedStyle.Application", "Replaced Style", "ReplacedStyleApplication"));
        builder.Shell.Style.ReplaceStylesheet("replaced.css");
        return await builder.Build().RunAsync().ConfigureAwait(false);
    }
}
