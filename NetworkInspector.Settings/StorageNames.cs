// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Settings;

/// <summary>
/// Maps names of 1–256 characters to portable file and folder names (profiles, presets, data folders of components). A
/// name of at
/// most <see cref="MaxDirectLength"/> characters that is not a device name is its own storage name. Any other name
/// becomes
/// its first 100 characters (lower case, trailing spaces and dots removed), <c>~</c>, and 16 lower-case hex digits of
/// the
/// 64-bit FNV-1a hash of its upper-invariant UTF-16 form; <c>~</c> is not a name character, so a mapped and a direct
/// name
/// never collide, and names that differ only in case map to the same storage name. A mapped entry keeps its full name
/// in the
/// sidecar file <c>&lt;storage name&gt;.name</c> next to it. Stateless; thread-safe; sidecar writes are atomic
/// (temporary
/// file, then move).
/// </summary>
public static class StorageNames
{
    #region Format constants of the storage name

    /// <summary>Most characters of a name (profiles, presets, sessions, components, kinds, formats, labels).</summary>
    public const int MaxNameLength = 256;

    /// <summary>Longest name used as storage name unchanged; leaves room for suffixes such as <c>.json</c> and
    /// <c>.creating</c>.</summary>
    public const int MaxDirectLength = 120;

    /// <summary>Extension of the sidecar file that holds the full name of a mapped entry.</summary>
    public const string NameFileExtension = ".name";

    /// <summary>Characters of the name kept in front of the hash of a mapped storage name.</summary>
    private const int _MappedPrefixLength = 100;

    /// <summary>Number of hex digits of the hash.</summary>
    private const int _HashDigits = 16;

    /// <summary>
    /// Most bytes read from a sidecar; a larger file is not a name file. Threat: the sidecar sits in a folder the user
    /// (or
    /// another program) can write, so a replaced or garbage file must not make the reader load an unbounded amount. A
    /// name
    /// has at most <see cref="MaxNameLength"/> UTF-16 code units and every code unit takes at most 3 UTF-8 bytes (a
    /// surrogate
    /// pair takes 4 bytes for 2 units), so the longest valid sidecar is 768 bytes and 1,024 leaves a margin. Constant,
    /// not
    /// configurable: it follows from the format fact above, not from the application. Secure by default; nothing to
    /// loosen.
    /// </summary>
    private const int _MaxSidecarBytes = 1024;

    /// <summary>FNV-1a 64-bit offset basis (a constant of the hash definition).</summary>
    private const ulong _FnvOffsetBasis = 14695981039346656037UL;

    /// <summary>FNV-1a 64-bit prime (a constant of the hash definition).</summary>
    private const ulong _FnvPrime = 1099511628211UL;

    #endregion

    #region Name mapping and name files

    /// <summary>Maps a name to its storage name (see the type description).</summary>
    /// <param name="name">The name, 1–256 characters.</param>
    /// <returns>The file or folder name to use under the parent folder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is empty or longer than
    /// <see cref="MaxNameLength"/>.</exception>
    public static string ToStorageName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (name.Length is 0 or > MaxNameLength)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"A name has 1 to {MaxNameLength} characters, got {name.Length}."), nameof(name));
        }

        if (name.Length <= MaxDirectLength && !IsDeviceName(name))
        {
            return name;
        }

        // Prefix: readable start of the name in lower case, so that names differing only in case share one storage
        // name. Never slice between the two code units of a UTF-16 surrogate pair at the 100-code-unit boundary. The
        // trailing spaces and dots are cut because Windows strips them from a file or folder name, which would silently
        // change the storage name the caller asked for.
        int prefixLength = Math.Min(name.Length, _MappedPrefixLength);
        if (prefixLength == _MappedPrefixLength && name.Length > _MappedPrefixLength
            && char.IsHighSurrogate(name[prefixLength - 1]))
        {
            prefixLength--;
        }

        string prefix = name[..prefixLength].ToLowerInvariant().TrimEnd(' ', '.');

        // Hash of the whole name in upper-invariant form, so that the case-insensitive uniqueness of names also holds
        // for the
        // storage name. FNV-1a has a fixed definition, so the storage name of a name is the same in every run, on every
        // platform, and in every runtime version (string.GetHashCode is randomized per process and could not be used).
        // It is
        // not collision resistant: a crafted pair of names can collide. That is accepted because the sidecar comparison
        // in
        // TryWriteNameFile refuses a colliding name instead of letting it share the folder. Each UTF-16 code unit is
        // fed as
        // two bytes, low byte first; changing the byte order or the case form would orphan every existing mapped entry.
        // Residual risk: a deliberately colliding name cannot be created.
        ulong hash = _FnvOffsetBasis;
        foreach (char c in name.ToUpperInvariant())
        {
            hash = (hash ^ (byte)(c & 0xFF)) * _FnvPrime;
            hash = (hash ^ (byte)(c >> 8)) * _FnvPrime;
        }

        return string.Create(CultureInfo.InvariantCulture, $"{prefix}~{hash:x16}");
    }

    /// <summary>Whether a storage name is a mapped one (its full name lives in a sidecar file).</summary>
    /// <param name="storageName">A storage name.</param>
    /// <returns><see langword="true"/> for the form <c>&lt;prefix&gt;~&lt;16 hex digits&gt;</c>.</returns>
    public static bool IsMapped(ReadOnlySpan<char> storageName)
    {
        // The tilde sits in front of exactly 16 lower-case hex digits at the end.
        if (storageName.Length < _HashDigits + 1 || storageName[^(_HashDigits + 1)] != '~')
        {
            return false;
        }

        foreach (char c in storageName[^_HashDigits..])
        {
            if (!char.IsAsciiHexDigitLower(c))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Whether the part of the name before the first dot is a reserved device name of Windows: <c>CON</c>, <c>PRN</c>,
    /// <c>AUX</c>, <c>NUL</c>, <c>COM1</c>–<c>COM9</c>, or <c>LPT1</c>–<c>LPT9</c>, in any case.
    /// </summary>
    /// <param name="name">A name or file name.</param>
    /// <returns><see langword="true"/> for a device name.</returns>
    public static bool IsDeviceName(ReadOnlySpan<char> name)
    {
        int dot = name.IndexOf('.');
        ReadOnlySpan<char> stem = dot < 0
            ? name
            : name[..dot];
        if (stem.Length == 3)
        {
            return stem.Equals("CON", StringComparison.OrdinalIgnoreCase)
                || stem.Equals("PRN", StringComparison.OrdinalIgnoreCase)
                || stem.Equals("AUX", StringComparison.OrdinalIgnoreCase)
                || stem.Equals("NUL", StringComparison.OrdinalIgnoreCase);
        }

        return stem.Length == 4
            && (stem.StartsWith("COM", StringComparison.OrdinalIgnoreCase) || stem.StartsWith("LPT", StringComparison
                .OrdinalIgnoreCase))
            && stem[3] is >= '1' and <= '9';
    }

    /// <summary>
    /// Writes the sidecar of a mapped name when it is missing or does not hold a name that maps to the same storage
    /// name. A
    /// direct name needs no sidecar and succeeds without writing.
    /// </summary>
    /// <param name="parentDirectory">The folder that holds the entry and its sidecar; it must exist.</param>
    /// <param name="name">The full name.</param>
    /// <param name="problem">Why the sidecar was not written; <see langword="null"/> on success.</param>
    /// <returns><see langword="false"/> when the sidecar names a different name with the same storage name (a
    /// collision) or
    /// the file cannot be written.</returns>
    /// <exception cref="ArgumentException"><paramref name="parentDirectory"/> is empty, or <paramref name="name"/> is
    /// not 1–256 characters.</exception>
    public static bool TryWriteNameFile(string parentDirectory, string name, [NotNullWhen(
        false)] out string? problem) =>
        TryWriteNameFile(parentDirectory, name, ToStorageName, overwriteCaseOnlyDifference: true, out problem);

    /// <summary>The mapping is a parameter so that tests can force two names onto one storage name.</summary>
    /// <param name="parentDirectory">The folder that holds the entry and its sidecar; it must exist.</param>
    /// <param name="name">The full name.</param>
    /// <param name="toStorageName">The name-to-storage-name mapping; production code passes
    /// <see cref="ToStorageName"/>.</param>
    /// <param name="overwriteCaseOnlyDifference">
    /// Whether a sidecar that holds the same name in another letter case is rewritten with <paramref name="name"/>. A
    /// rename
    /// passes <see langword="true"/> (a case-only rename changes the spelling on purpose); a creator passes
    /// <see langword="false"/>, so the loser of a race for one name never changes what the winner wrote.
    /// </param>
    /// <param name="problem">Why the sidecar was not written; <see langword="null"/> on success.</param>
    /// <returns><see langword="false"/> on a collision or when the file cannot be written.</returns>
    internal static bool TryWriteNameFile(string parentDirectory, string name, Func<string, string> toStorageName,
        bool overwriteCaseOnlyDifference, [NotNullWhen(false)] out string? problem)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(parentDirectory);

        // A direct name is its own storage name and needs no sidecar.
        string storageName = toStorageName(name);
        problem = null;
        if (!IsMapped(storageName))
        {
            return true;
        }

        // Security: Threat: path traversal or drive-qualified escape from a direct library caller supplying a name
        // whose mapped prefix contains separators, colons, or control characters. Mitigation: verify the mapped
        // component is one single portable file name before any filesystem call. Rejected: relying on profile-layer
        // callers to validate first. Residual risk: symbolic links inside parentDirectory are governed separately.
        if (!IsValidStorageNameComponent(storageName))
        {
            problem = string.Create(CultureInfo.InvariantCulture,
                $"The mapped storage name '{SettingValidation.Quote(storageName)}' is not a valid file name.");
            return false;
        }

        // A sidecar that holds another name for the same storage name is a hash collision (FNV-1a is not collision
        // resistant,
        // see ToStorageName). Sharing the folder would mix the data of two entries, so refusing is the only safe
        // answer. A
        // sidecar that differs only in case is the same name: a rename rewrites it (a case-only rename), a creator
        // leaves it.
        if (TryReadName(parentDirectory, storageName, toStorageName, out string? existing))
        {
            if (!string.Equals(existing, name, StringComparison.OrdinalIgnoreCase))
            {
                problem = string.Create(CultureInfo.InvariantCulture,
                    $"The name '{name}' collides with the existing name '{existing}' (same storage name '{storageName}').");
                return false;
            }

            // The name belongs to whoever wrote it first; nothing to write when it is the same or when this call may
            // not rewrite.
            if (!overwriteCaseOnlyDifference || string.Equals(existing, name, StringComparison.Ordinal))
            {
                return true;
            }
        }

        // Write to a uniquely named temporary file and move it over the sidecar, so a reader sees the old or the new
        // complete
        // name, never a half-written one, and a crash leaves only a stray .tmp file. The unique name keeps two writers
        // from
        // sharing a temporary file. No byte-order mark: the reader decodes strictly and a mark would be part of the
        // name.
        string path = Path.Combine(parentDirectory, storageName + NameFileExtension);
        string temporary = path + "." + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture) + ".tmp";
        try
        {
            File.WriteAllText(temporary, name, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            try
            {
                File.Move(temporary, path, overwrite: existing is not null);
            }
            catch (IOException) when (existing is null && TryReadName(parentDirectory, storageName, toStorageName,
                out string? winner)
                && string.Equals(winner, name, StringComparison.OrdinalIgnoreCase))
            {
                if (overwriteCaseOnlyDifference && !string.Equals(winner, name, StringComparison.Ordinal))
                {
                    File.Move(temporary, path, overwrite: true);
                }
                else
                {
                    _DeleteQuietly(temporary);
                }
            }
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _DeleteQuietly(temporary);
            problem = string.Create(CultureInfo.InvariantCulture, $"The name file '{path}' cannot be written: {exception.Message}");
            return false;
        }
    }

    /// <summary>
    /// Reads the full name of a mapped entry from its sidecar: at most 1,024 bytes of UTF-8, accepted only when the
    /// content is a
    /// valid name that maps back to <paramref name="storageName"/>.
    /// </summary>
    /// <param name="parentDirectory">The folder that holds the entry and its sidecar.</param>
    /// <param name="storageName">The storage name of the entry.</param>
    /// <param name="name">The full name; <see langword="null"/> when there is no usable sidecar.</param>
    /// <returns><see langword="true"/> when <paramref name="name"/> is set.</returns>
    public static bool TryReadName(string parentDirectory, string storageName, [NotNullWhen(true)] out string? name) =>
        TryReadName(parentDirectory, storageName, ToStorageName, out name);

    /// <summary>The mapping is a parameter so that tests can force two names onto one storage name.</summary>
    /// <param name="parentDirectory">The folder that holds the entry and its sidecar.</param>
    /// <param name="storageName">The storage name of the entry.</param>
    /// <param name="toStorageName">The name-to-storage-name mapping; production code passes
    /// <see cref="ToStorageName"/>.</param>
    /// <param name="name">The full name; <see langword="null"/> when there is no usable sidecar.</param>
    /// <returns><see langword="true"/> when <paramref name="name"/> is set.</returns>
    internal static bool TryReadName(string parentDirectory, string storageName, Func<string, string> toStorageName,
        [NotNullWhen(true)] out string? name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(parentDirectory);
        _ValidateStorageName(storageName, nameof(storageName));
        name = null;
        string path = Path.Combine(parentDirectory, storageName + NameFileExtension);
        try
        {
            // Full sharing (including delete), so that a concurrent TryWriteNameFile can still move a new sidecar over
            // this one
            // while it is being read. A missing file ends in the catch block below like any other unusable sidecar.
            using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

            // Read at most one byte more than the limit: that extra byte is how an oversized file is recognized without
            // reading the rest of it. A single Read may return less than asked for, hence the loop. The buffer is not a
            // hot
            // path allocation: sidecars are read while listing entries, not per frame.
            byte[] buffer = new byte[_MaxSidecarBytes + 1];
            int length = 0;
            int read;
            while (length < buffer.Length && (read = stream.Read(buffer, length, buffer.Length - length)) > 0)
            {
                length += read;
            }

            if (length is 0 or > _MaxSidecarBytes)
            {
                return false;
            }

            // Strict decoding: invalid UTF-8 is not a name (the decoder throws a DecoderFallbackException, an
            // ArgumentException,
            // which the catch block below turns into "no usable sidecar"). The content is trusted only when it maps
            // back to this
            // very storage name: a sidecar copied or edited by hand cannot claim a folder that belongs to another name.
            string content = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true)
                .GetString(buffer, 0, length);
            if (content.Length > MaxNameLength || !string.Equals(toStorageName(content), storageName, StringComparison
                .Ordinal))
            {
                return false;
            }

            name = content;
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>Deletes the sidecar of a mapped entry; a missing sidecar or a failed delete is ignored (a leftover
    /// sidecar is harmless).</summary>
    /// <param name="parentDirectory">The folder that holds the entry and its sidecar.</param>
    /// <param name="storageName">The storage name of the entry.</param>
    /// <exception cref="ArgumentException"><paramref name="parentDirectory"/> is empty, or
    /// <paramref name="storageName"/> is not a single file name component.</exception>
    public static void DeleteNameFile(string parentDirectory, string storageName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(parentDirectory);
        _ValidateStorageName(storageName, nameof(storageName));
        _DeleteQuietly(Path.Combine(parentDirectory, storageName + NameFileExtension));
    }

    /// <summary>Checks whether <paramref name="storageName"/> is a single portable file name component without
    /// separators, drive prefixes, traversal segments, or control characters.</summary>
    /// <param name="storageName">The candidate storage name component.</param>
    /// <returns><see langword="true"/> when <paramref name="storageName"/> can be safely joined under a parent
    /// directory.</returns>
    internal static bool IsValidStorageNameComponent(string storageName)
    {
        if (string.IsNullOrWhiteSpace(storageName)
            || storageName is "." or ".."
            || Path.IsPathRooted(storageName))
        {
            return false;
        }

        foreach (char c in storageName)
        {
            if (c is '/' or '\\' or ':' || char.IsControl(c))
            {
                return false;
            }
        }

        return string.Equals(Path.GetFileName(storageName), storageName, StringComparison.Ordinal);
    }

    /// <summary>Ensures <paramref name="storageName"/> is a single file name component before joining with a parent
    /// directory.</summary>
    /// <param name="storageName">The caller-supplied storage name.</param>
    /// <param name="paramName">The parameter name for the thrown exception.</param>
    /// <exception cref="ArgumentException"><paramref name="storageName"/> is empty, rooted, or contains path
    /// separators, colons, traversal segments, or control characters.</exception>
    private static void _ValidateStorageName(string storageName, string paramName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(storageName, paramName);
        if (!IsValidStorageNameComponent(storageName))
        {
            throw new ArgumentException("A storage name must be one file name.", paramName);
        }
    }

    #endregion

    #region Quiet deletion

    /// <summary>Deletes a file and ignores I/O and access errors (cleanup paths).</summary>
    /// <param name="path">The file to delete.</param>
    private static void _DeleteQuietly(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Cleanup only: the file is a leftover and the next write replaces it.
        }
    }

    #endregion
}
