// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Licenses;

/// <summary>
/// Adapter over <see cref="FileLicenseConsentStore"/> rooted at <c>{settings}/licenses</c>. Stateless; thread-safe.
/// </summary>
internal static class LicenseMarker
{
    /// <summary>The folder name below the settings folder.</summary>
    internal const string Folder = BaseFolders.Licenses;

    /// <summary>Whether <paramref name="hash"/> is 64 lower-case hexadecimal characters.</summary>
    /// <param name="hash">The text.</param>
    /// <returns><see langword="true"/> when it is a hash.</returns>
    internal static bool IsHash(string? hash) => LicenseHash.IsValid(hash);

    /// <summary>The marker path of a hash.</summary>
    /// <param name="settingsFolder">The settings folder.</param>
    /// <param name="hash">A hash checked with <see cref="IsHash"/>.</param>
    /// <returns><c>{settings}/licenses/accepted-{hash}.txt</c>.</returns>
    /// <exception cref="ArgumentException"><paramref name="hash"/> is not a hash (a caller bug).</exception>
    internal static string PathOf(string settingsFolder, string hash) =>
        _StoreOf(settingsFolder).MarkerPath(hash);

    /// <summary>Whether the marker of <paramref name="hash"/> exists and holds exactly
    /// <c>sha256 {hash}\n</c>.</summary>
    /// <param name="settingsFolder">The settings folder.</param>
    /// <param name="hash">A hash checked with <see cref="IsHash"/>.</param>
    /// <param name="damaged">True when a regular file exists with invalid or oversized content.</param>
    /// <returns><see langword="true"/> when the marker is valid.</returns>
    internal static bool IsValid(string settingsFolder, string hash, out bool damaged)
    {
        damaged = false;
        FileLicenseConsentStore store = _StoreOf(settingsFolder);
        if (!store.TryReadMarker(hash, LicenseConsentGate.MaxMarkerBytes, out LicenseMarkerReadResult read, out _))
        {
            return false;
        }

        if (read.Kind == LicenseMarkerReadKind.NotFound)
        {
            return false;
        }

        if (read.Kind == LicenseMarkerReadKind.Found
            && read.Bytes is not null
            && LicenseConsentGate.IsValidMarkerContent(hash, read.Bytes))
        {
            return true;
        }

        damaged = true;
        return false;
    }

    /// <summary>Atomically writes the marker via <see cref="FileLicenseConsentStore"/>.</summary>
    /// <param name="settingsFolder">The settings folder.</param>
    /// <param name="hash">A hash checked with <see cref="IsHash"/>.</param>
    /// <param name="problem">The folder and system message when the marker cannot be written.</param>
    /// <returns><see langword="true"/> when a valid marker exists afterwards.</returns>
    internal static bool TryWrite(string settingsFolder, string hash, [NotNullWhen(false)] out string? problem) =>
        _StoreOf(settingsFolder).TryWriteMarker(hash, LicenseConsentGate.FormatMarkerContent(hash), out problem);

    /// <summary>Creates a filesystem store for the settings folder's license directory.</summary>
    /// <param name="settingsFolder">The settings folder.</param>
    /// <returns>The backing consent store.</returns>
    internal static FileLicenseConsentStore CreateStore(string settingsFolder) => _StoreOf(settingsFolder);

    /// <summary>Creates a <see cref="FileLicenseConsentStore"/> under <c>{settingsFolder}/licenses</c>.</summary>
    /// <param name="settingsFolder">The settings folder.</param>
    /// <returns>The store.</returns>
    private static FileLicenseConsentStore _StoreOf(string settingsFolder) =>
        new(Path.Combine(settingsFolder, Folder));
}
