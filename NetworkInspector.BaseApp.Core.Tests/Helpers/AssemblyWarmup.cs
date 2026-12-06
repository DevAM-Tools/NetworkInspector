// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Helpers;

/// <summary>
/// Builds one pipeline with every base command before the first test, so the one-time cost of a cold process (JIT of
/// the JSON
/// schema exporter and the first export of every base command schema, about 130 ms) is paid once here instead of inside
/// each
/// test that starts in the first parallel wave. The schema cache it fills is <c>CommandCatalog.SchemaOf</c>.
/// </summary>
internal static class AssemblyWarmup
{
    /// <summary>Composes the base commands once.</summary>
    /// <returns>A task that completes when the pipeline was built and disposed.</returns>
    [Before(Assembly)]
    public static async Task WarmAsync()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = harness.BuildWithBase(new());
        _ = await pipeline.Run("app.status");
    }
}
