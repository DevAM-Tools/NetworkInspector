// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources;

/// <summary>
/// Checks a limit value that code puts into a source option class, against the definition the source declares. The
/// settings
/// already refuse an out-of-range text, so this is the guard of a library caller that sets the property directly.
/// </summary>
/// <remarks>
/// Stateless; thread-safe. Sync: link-compiled into
/// <c>NetworkInspector.Sources.Live/NetworkInspector.Sources.Live.csproj</c>.
/// </remarks>
internal static class LimitOptionValue
{
    #region Internal API

    /// <summary>Returns <paramref name="value"/> when <paramref name="definition"/> accepts it.</summary>
    /// <param name="definition">The limit the option carries.</param>
    /// <param name="value">The value an <c>init</c> accessor received.</param>
    /// <param name="parameterName">The property name, for the exception.</param>
    /// <returns><paramref name="value"/>, unchanged.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The value lies outside the range of the definition, or is <c>off</c> for a definition that does not allow it;
    /// the message
    /// is the refusal text of the definition, which names the key and the range.
    /// </exception>
    internal static LimitValue Check(LimitDefinition definition, LimitValue value, string parameterName) =>
        definition.TryValidate(value, out string? problem)
            ? value
            : throw new ArgumentOutOfRangeException(parameterName, value, problem);

    #endregion
}
