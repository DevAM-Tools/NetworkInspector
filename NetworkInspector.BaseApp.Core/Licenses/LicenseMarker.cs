// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Licenses;

/// <summary>
/// The acceptance marker of one license hash: <c>{settings}/licenses/accepted-{hash}.txt</c> holding exactly
/// <c>sha256 {hash}\n</c>. Stateless; thread-safe; safe across processes (write to a temp file, then move without
/// overwrite).
/// </summary>
/// <remarks>Security: the marker folder is under the user's settings folder; the name is built from a validated 64-hex
/// hash only.
/// Threat: path injection by a crafted hash. Mitigation: <see cref="IsHash"/> before <see cref="PathOf"/> at every
/// caller.
/// Residual risk: none.
/// <para>
/// Sync: the hash format is the one of <see cref="LicenseHash.Compute"/> (64 lower-case hexadecimal characters).
/// </para>
/// </remarks>
internal static class LicenseMarker
{
    /// <summary>The folder name below the settings folder.</summary>
    internal const string Folder = BaseFolders.Licenses;

    /// <summary>Length of a hash.</summary>
    private const int _HashLength = 64;

    /// <summary>The most bytes read from a marker (its content is 72 bytes); a longer file is damaged.</summary>
    private const int _MaxRead = 128;

    /// <summary>Whether <paramref name="hash"/> is 64 lower-case hexadecimal characters.</summary>
    /// <param name="hash">The text.</param>
    /// <returns><see langword="true"/> when it is a hash.</returns>
    internal static bool IsHash(string? hash)
    {
        if (hash is null || hash.Length != _HashLength)
        {
            return false;
        }

        foreach (char c in hash)
        {
            if (c is not ((>= '0' and <= '9') or (>= 'a' and <= 'f')))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The marker path of a hash.</summary>
    /// <param name="settingsFolder">The settings folder.</param>
    /// <param name="hash">A hash checked with <see cref="IsHash"/>.</param>
    /// <returns><c>{settings}/licenses/accepted-{hash}.txt</c>.</returns>
    /// <exception cref="ArgumentException"><paramref name="hash"/> is not a hash (a caller bug).</exception>
    internal static string PathOf(string settingsFolder, string hash)
    {
        if (!IsHash(hash))
        {
            throw new ArgumentException("The marker name needs a 64-character lower-case hexadecimal hash.", nameof(hash));
        }

        return Path.Combine(settingsFolder, Folder, Invariant($"accepted-{hash}.txt"));
    }

    /// <summary>Whether the marker of <paramref name="hash"/> exists and holds exactly
    /// <c>sha256 {hash}\n</c>.</summary>
    /// <param name="settingsFolder">The settings folder.</param>
    /// <param name="hash">A hash checked with <see cref="IsHash"/>.</param>
    /// <param name="damaged">True when a file exists with other content (the caller reports one Warning).</param>
    /// <returns><see langword="true"/> when the marker is valid.</returns>
    /// <remarks>Reads at most 128 bytes into a stack buffer. Never throws: an I/O error counts as "no
    /// marker".</remarks>
    internal static bool IsValid(string settingsFolder, string hash, out bool damaged)
    {
        damaged = false;
        string path = PathOf(settingsFolder, hash);
        Span<byte> buffer = stackalloc byte[_MaxRead + 1];
        int read;
        try
        {
            using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            read = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Missing, locked, or unreadable: no marker; the person is asked again, which is the safe side.
            return false;
        }

        bool valid = read <= _MaxRead && buffer[..read].SequenceEqual(_Content(hash));
        damaged = !valid;
        return valid;
    }

    /// <summary>Writes the marker: create the folder, write a temp file, flush to disk, then move it without overwrite.
    /// An existing
    /// valid marker is success (another process accepted at the same moment); an existing damaged marker is replaced.
    /// The temp file
    /// is deleted in <c>finally</c>. Other files of the folder are never touched.</summary>
    /// <param name="settingsFolder">The settings folder.</param>
    /// <param name="hash">A hash checked with <see cref="IsHash"/>.</param>
    /// <param name="problem">The folder and the system message when the marker cannot be written.</param>
    /// <returns><see langword="true"/> when a valid marker exists afterwards.</returns>
    internal static bool TryWrite(string settingsFolder, string hash, [NotNullWhen(false)] out string? problem)
    {
        string path = PathOf(settingsFolder, hash);
        string folder = Path.GetDirectoryName(path)!; // Non-null: PathOf combines a folder and a name.
        string temp = Invariant($"{path}.{Guid.NewGuid():N}.tmp");
        try
        {
            _ = Directory.CreateDirectory(folder);
            using (FileStream stream = new(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(_Content(hash));
                stream.Flush(flushToDisk: true);
            }

            try
            {
                File.Move(temp, path, overwrite: false);
            }
            catch (IOException) when (File.Exists(path))
            {
                // Another process wrote it first, or a damaged file is in the way: a valid one is success, a damaged
                // one is replaced.
                if (!IsValid(settingsFolder, hash, out _))
                {
                    File.Move(temp, path, overwrite: true);
                }
            }

            problem = null;
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            problem = Invariant($"The acceptance cannot be saved in {folder}: {exception.Message}");
            return false;
        }
        finally
        {
            _DeleteQuietly(temp);
        }
    }

    /// <summary>The marker content of a hash.</summary>
    /// <param name="hash">The hash.</param>
    /// <returns><c>sha256 {hash}\n</c> as UTF-8.</returns>
    private static byte[] _Content(string hash) => Encoding.ASCII.GetBytes(Invariant($"sha256 {hash}\n"));

    /// <summary>Deletes a temp file when it is still there; a failure leaves it (it never counts as a
    /// marker).</summary>
    /// <param name="path">The temp file.</param>
    private static void _DeleteQuietly(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A left-over temp file has a .tmp name and is never read as a marker; the next write uses a new name.
            _ = exception;
        }
    }
}
