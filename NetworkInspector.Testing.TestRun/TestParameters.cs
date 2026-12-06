// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Testing.TestRun;

/// <summary>Reads the test parameters of the run (<c>--test-parameter name=value</c>). Stateless;
/// thread-safe.</summary>
/// <remarks>Why parameters and no environment variables: the owner ruled that environment variables play no role in
/// test
/// behavior; a parameter is visible on the command line of the run. Compiled into every test project through
/// <c>Directory.Build.targets</c>, so names are written in full. Sync: custom_instructions.md § Test runs.</remarks>
public static class TestParameters
{
    /// <summary>Reads one parameter.</summary>
    /// <param name="name">The parameter name, for example <c>browser-channel</c>.</param>
    /// <param name="value">The last value given for it when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the run names the parameter with a non-empty value.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> is empty.</exception>
    public static bool TryGet(string name, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        value = global::TUnit.Core.TestContext.Parameters.TryGetValue(name,
            out System.Collections.Generic.List<string>? values)
            && values is { Count: > 0 } && !string.IsNullOrWhiteSpace(values[^1])
            ? values[^1]
            : null;
        return value is not null;
    }
}
