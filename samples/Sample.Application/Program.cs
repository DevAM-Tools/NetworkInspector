// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application;

/// <summary>The sample's entry point: one straight line through the base.</summary>
public static class Program
{
    /// <summary>Runs the sample.</summary>
    /// <param name="args">The process arguments.</param>
    /// <returns>The exit code.</returns>
    public static async Task<int> Main(string[] args)
    {
        BaseApplicationBuilder builder = BaseApplication.CreateBuilder(args, SampleApplication.CreateIdentity());
        SampleApplication.Configure(builder);
        return await builder.Build().RunAsync().ConfigureAwait(false);
    }
}
