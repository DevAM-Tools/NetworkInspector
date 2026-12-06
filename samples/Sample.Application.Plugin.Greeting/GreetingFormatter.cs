// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.Plugin.Greeting;

/// <summary>Formats a greeting. Stateless; thread-safe.</summary>
public static class GreetingFormatter
{
    /// <summary>The greeting with an exclamation mark.</summary>
    /// <param name="value">The greeting.</param>
    /// <returns>The formatted greeting.</returns>
    public static string Format(string value) => InvariantStringHelper.InvariantText.Invariant($"{value}!");
}
