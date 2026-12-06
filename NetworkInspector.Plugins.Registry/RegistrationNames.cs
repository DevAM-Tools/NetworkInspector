// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Registry;

/// <summary>
/// The grammar of source kinds and export format names: they appear in command lines and settings, so a letter first,
/// then ASCII letters, digits, <c>_</c>, <c>.</c>, or <c>-</c>, and compared ignoring case elsewhere. Stateless;
/// thread-safe.
/// </summary>
internal static class RegistrationNames
{
    /// <summary>Longest source kind or format name, in characters: the length every storage name shares.</summary>
    /// <remarks>
    /// Limit: 1 to 256 UTF-16 characters, constant: a format fact of <see cref="StorageNames"/>, which maps any valid
    /// name to a file system name. Threat: an overlong name used in file names, settings, and logs.
    /// </remarks>
    internal const int MaxLength = StorageNames.MaxNameLength;

    /// <summary>Checks a source kind or export format name.</summary>
    /// <param name="name">The name to check; <see langword="null"/> is invalid.</param>
    /// <returns><see langword="true"/> when the name follows the grammar of the type summary.</returns>
    internal static bool IsValid(string? name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > MaxLength || !char.IsAsciiLetter(name[0]))
        {
            return false;
        }

        foreach (char c in name)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('_' or '.' or '-'))
            {
                return false;
            }
        }

        return true;
    }
}
