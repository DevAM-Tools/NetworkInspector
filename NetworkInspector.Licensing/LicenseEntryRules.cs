// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing;

/// <summary>The rules every license entry must hold, checked when an inventory is built or read. Stateless;
/// thread-safe.</summary>
/// <remarks>
/// The bounds are format rules of the inventory, not limits: a display field thousands of times longer than a line is a
/// damaged
/// file (FACT), so no user setting changes them. The size of a whole inventory is bounded by the caller's
/// <c>maxBytes</c>
/// (<see cref="LicenseInventory.TryRead"/>). Sync: the parameter docs of <see cref="LicenseEntry"/>.
/// </remarks>
internal static class LicenseEntryRules
{
    /// <summary>The longest name and required-by.</summary>
    private const int _MaxName = 256;

    /// <summary>The longest version.</summary>
    private const int _MaxVersion = 128;

    /// <summary>The longest license expression and holder line.</summary>
    private const int _MaxLine = 1024;

    /// <summary>The longest link.</summary>
    private const int _MaxLink = 2048;

    /// <summary>Checks one entry, in the order of its members.</summary>
    /// <param name="entry">The entry; not <see langword="null"/>.</param>
    /// <param name="problem">The first broken rule, one English sentence, when the method returns
    /// <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when every rule holds.</returns>
    /// <remarks>Lengths are UTF-16 code units (<see cref="string.Length"/>). A null member of a non-nullable fact
    /// (possible from
    /// a caller that ignores the annotations) counts as empty.</remarks>
    internal static bool TryValidate(LicenseEntry entry, [NotNullWhen(false)] out string? problem)
    {
        problem = _FirstProblem(entry);
        return problem is null;
    }

    /// <summary>The first broken rule of an entry.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The problem text, or <see langword="null"/> when every rule holds.</returns>
    private static string? _FirstProblem(LicenseEntry entry)
    {
        if (!Enum.IsDefined(entry.Kind))
        {
            return "kind is not a known entry kind.";
        }

        if (!_HasLength(entry.Name, _MaxName))
        {
            return "name must have 1 to 256 characters.";
        }

        if (!_HasLength(entry.Version, _MaxVersion))
        {
            return "version must have 1 to 128 characters.";
        }

        if (!_HasLength(entry.License, _MaxLine))
        {
            return "license must have 1 to 1024 characters.";
        }

        if (!_HasLength(entry.Holder, _MaxLine))
        {
            return "holder must have 1 to 1024 characters.";
        }

        if (string.IsNullOrEmpty(entry.Text))
        {
            return "text must not be empty.";
        }

        if (entry.Link is not null && !_IsWebLink(entry.Link))
        {
            return "link must be an absolute http or https address of at most 2048 characters.";
        }

        if (entry.RequiredBy is not null && !_HasLength(entry.RequiredBy, _MaxName))
        {
            return "requiredBy must have 1 to 256 characters.";
        }

        return null;
    }

    /// <summary>Whether a value has 1 to <paramref name="maximum"/> characters.</summary>
    /// <param name="value">The value; <see langword="null"/> fails.</param>
    /// <param name="maximum">The most characters.</param>
    /// <returns><see langword="true"/> when the length is in range.</returns>
    private static bool _HasLength(string? value, int maximum) => value is not null && value.Length >= 1 && value.Length
        <= maximum;

    /// <summary>Whether a link is an absolute http or https address of at most 2,048 characters.</summary>
    /// <param name="link">The link.</param>
    /// <returns><see langword="true"/> for a valid web link.</returns>
    /// <remarks>Security: a link is shown to people and may be opened; other schemes (file, javascript, data) are
    /// refused.</remarks>
    private static bool _IsWebLink(string link) =>
        link.Length <= _MaxLink
        && Uri.TryCreate(link, UriKind.Absolute, out Uri? uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
}
