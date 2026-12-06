// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core.Tests;

/// <summary>Runs the Core test executable and reports managed runner failures to the invoking console or CI
/// job.</summary>
internal static class CoreTestProgram
{
    /// <summary>Forwards runner exit codes. An exception escaping the runner is an infrastructure failure (MTP exit
    /// code 1).</summary>
    /// <param name="args">Original Microsoft.Testing.Platform command-line arguments.</param>
    /// <returns>The platform result, or 1 when the platform failed before returning a result.</returns>
// This project explicitly replaces MTP's Main to report runner failures before discovery.
#pragma warning disable TUnit0034
    public static async Task<int> Main(string[] args)
#pragma warning restore TUnit0034
    {
        try
        {
            return await MicrosoftTestingPlatformApplication.RunAsync(args).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException and not AccessViolationException)
        {
            // A malformed tree filter can fault the runner task before TUnit can attribute a failure
            // to a test. Observing it here preserves the original stack and avoids the Windows crash dialog.
            Console.Error.WriteLine(exception);
            return 1;
        }
    }
}
