// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Protocols.Tests.Infrastructure;

/// <summary>The test parameters of the tshark cross-validation: the escape hatch for a machine without tshark and the
/// folder for
/// debug trees. Stateless; thread-safe.</summary>
/// <remarks>Test parameters and no environment variables: the owner ruled that environment variables play no role in
/// test
/// behavior. Sync: README.md § Cross-validation tests; NetworkInspector.Testing.Tshark/TsharkVerifier.cs
/// (<see cref="TsharkVerifier.AllowMissingParameter"/>).</remarks>
public static class TsharkParameters
{
    /// <summary>The parameter whose value names a folder for the full TCP trees of <c>TcpTsharkAnalysisTests</c>:
    /// <c>--test-parameter tshark-dump-folder=&lt;folder&gt;</c>.</summary>
    public const string DumpFolder = "tshark-dump-folder";

    /// <summary>Applies <see cref="TsharkVerifier.AllowMissingParameter"/> before the first test.</summary>
    /// <exception cref="InvalidOperationException">The parameter has a value other than <c>true</c> or
    /// <c>false</c>.</exception>
    [Before(HookType.TestSession)]
    public static void ApplyAllowMissing()
    {
        if (!TestParameters.TryGet(TsharkVerifier.AllowMissingParameter, out string? text))
        {
            return;
        }

        // A misspelled value must not leave the hatch closed or open without the person noticing.
        if (!bool.TryParse(text, out bool allowed))
        {
            throw new InvalidOperationException(Invariant($"--test-parameter {TsharkVerifier.AllowMissingParameter}: {text} is not true or false."));
        }

        TsharkVerifier.AllowMissing(allowed);
    }
}
