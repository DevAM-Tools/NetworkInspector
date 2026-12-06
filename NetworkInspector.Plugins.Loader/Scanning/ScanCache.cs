// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Loader;

/// <summary>
/// The per-file cache of the metadata scan: one JSON file keyed by full path, length, and last write time (UTC). A
/// cache that is
/// missing, unreadable, of another format version, or damaged is treated as empty and rebuilt by the next write. It
/// stores
/// facts, not decisions: kinds are matched and limits applied on every scan, so applications with other kinds share it.
/// Thread safety: stateless apart from the file name; safe for concurrent use within and across processes.
/// </summary>
/// <remarks>
/// Security: the cache is not a trust boundary of its own — a hit only skips reading a file whose path, length, and
/// write time
/// are unchanged, and every cached blob size is judged against the current <c>plugins.metadataSize</c> ceiling.
/// Residual risk:
/// no size limit for the cache file itself (owner decision), so a huge cache file is read once per start.
/// Writes go to a unique temporary file in the same folder and replace the cache with one move, so a reader never sees
/// a
/// torn file and several processes can write at once (the last complete write wins).
/// </remarks>
internal sealed class ScanCache
{
    #region Configuration

    /// <summary>
    /// The format version: 2 is the first generic format (the tier pre-scan wrote 1, without the host requirement). A
    /// file of
    /// another version is read as empty and replaced.
    /// </summary>
    internal const int FormatVersion = 2;

    /// <summary>The cache file.</summary>
    private readonly string _File;

    /// <summary>Creates a cache over a file.</summary>
    /// <param name="file">Full path of the cache file.</param>
    /// <exception cref="ArgumentException"><paramref name="file"/> is empty or white space.</exception>
    internal ScanCache(string file)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(file);
        _File = file;
    }

    /// <summary>Path comparison for cache keys and de-duplication: Windows and macOS ignore case, Linux does
    /// not.</summary>
    /// <remarks>
    /// Sync: <c>PluginHost.PathComparer</c> of NetworkInspector.BaseApp.Core (the origin of a row finds its application
    /// folder by this rule).</remarks>
    internal static StringComparer PathComparer { get; } = OperatingSystem.IsLinux()
        ? StringComparer.Ordinal
        : StringComparer.OrdinalIgnoreCase;

    #endregion

    #region Read

    /// <summary>Reads the cache; any problem with the file yields an empty result.</summary>
    /// <returns>The cached facts by full path.</returns>
    internal IReadOnlyDictionary<string, ScannedFile> Read()
    {
        Dictionary<string, ScannedFile> files = new(PathComparer);
        ScanCacheFile? document;
        try
        {
            if (!File.Exists(_File))
            {
                return files;
            }

            // FileShare.ReadWrite | Delete lets another process replace the cache while this one reads; the stream is
            // deserialized directly, never held as one string.
            using FileStream stream = new(_File, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
                4096,
                FileOptions.SequentialScan);
            document = JsonSerializer.Deserialize(stream, ScanCacheJsonContext.Default.ScanCacheFile);
        }
        catch (Exception ex) when (ex is JsonException
            or IOException
            or UnauthorizedAccessException
            or NotSupportedException)
        {
            return files;
        }

        // Deserialization ignores nullable annotations: a damaged file can leave lists null; another version is never
        // read.
        if (document is null || document.Version != FormatVersion || document.Files is null)
        {
            return files;
        }

        foreach (ScanCacheFileEntry entry in document.Files)
        {
            if (!_TryConvert(entry, out ScannedFile? file))
            {
                // One damaged entry makes the whole file untrustworthy: rebuild instead of mixing.
                files.Clear();
                return files;
            }

            files[file.Path] = file;
        }

        return files;
    }

    /// <summary>
    /// Format check of one entry: a null list, an empty path or type name, a negative stamp, a license entry with a
    /// null
    /// string field, or a size below -1 rejects the file.
    /// </summary>
    /// <param name="entry">The entry as deserialized.</param>
    /// <param name="file">The converted facts when the entry is well formed.</param>
    /// <returns><see langword="true"/> when well formed.</returns>
    private static bool _TryConvert(ScanCacheFileEntry? entry, [NotNullWhen(true)] out ScannedFile? file)
    {
        file = null;
        if (entry is null || string.IsNullOrEmpty(entry.Path) || entry.Length < 0 || entry.LastWriteUtcTicks < 0
            || entry.Types is null
            || entry.VersionSize < -1 || entry.LicenseSize < -1)
        {
            return false;
        }

        LicenseInventory? licenses = null;
        if (entry.Licenses is not null)
        {
            foreach (LicenseEntry? license in entry.Licenses)
            {
                if (license is null || license.Name is null || license.Version is null || license.License is null
                    || license.Holder is null
                    || license.Text is null)
                {
                    return false;
                }
            }

            try
            {
                licenses = new LicenseInventory(entry.Licenses);
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        List<ScannedEntry> types = new(entry.Types.Count);
        foreach (ScanCacheTypeEntry? type in entry.Types)
        {
            if (type is null || string.IsNullOrEmpty(type.TypeName) || type.Interfaces is null || type
                .KindBuilders is null
                || type.EntryBlobSize < -1 || type.HostBlobSize < -1 || !_AreComplete(type.Interfaces) || !_AreComplete(
                    type.KindBuilders))
            {
                return false;
            }

            types.Add(new ScannedEntry(type.TypeName, type.DeclarationProblem, type.HasEntry, type.EntryProblem, type
                .Name, type.UiName,
                type.Description, type.HostMinimum, type.HostMaximumExclusive, type.HostProblem, type.EntryBlobSize,
                    type.HostBlobSize,
                type.Interfaces, type.KindBuilders));
        }

        file = new ScannedFile(entry.Path, entry.Length, entry.LastWriteUtcTicks, entry.IsAssembly, entry.Version, entry
            .VersionSize,
            entry.LicenseSize, entry.LicenseProblem, licenses, types, Cacheable: true);
        return true;
    }

    /// <summary>Whether every interface reference holds its three names.</summary>
    /// <param name="references">The deserialized references.</param>
    /// <returns><see langword="true"/> when none is <see langword="null"/>.</returns>
    /// <remarks>Deserialization ignores nullable annotations; the kind matcher derives names from these
    /// strings.</remarks>
    private static bool _AreComplete(List<InterfaceRef> references)
    {
        foreach (InterfaceRef reference in references)
        {
            if (reference.Namespace is null || reference.Name is null || reference.Scope is null)
            {
                return false;
            }
        }

        return true;
    }

    #endregion

    #region Write

    /// <summary>
    /// Replaces the cache with the cacheable facts (entries of vanished files are dropped; an over-limit or unreadable
    /// file is
    /// not written, so it is inspected again and a raised limit takes effect). Failures are swallowed; a leftover
    /// temporary file
    /// is removed.
    /// </summary>
    /// <param name="files">The facts of the scan that just finished.</param>
    internal void Write(IReadOnlyList<ScannedFile> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        List<ScanCacheFileEntry> entries = new(files.Count);
        foreach (ScannedFile file in files)
        {
            if (!file.Cacheable)
            {
                continue;
            }

            List<ScanCacheTypeEntry> types = new(file.Entries.Count);
            foreach (ScannedEntry type in file.Entries)
            {
                types.Add(new ScanCacheTypeEntry(type.TypeName, type.DeclarationProblem, type.HasEntry, type
                    .EntryProblem, type.Name, type.UiName,
                    type.Description, type.HostMinimum, type.HostMaximumExclusive, type.HostProblem, type.EntryBlobSize,
                        type.HostBlobSize,
                    [.. type.Interfaces], [.. type.KindBuilders]));
            }

            List<LicenseEntry>? licenses = file.Licenses is null
                ? null
                : [.. file.Licenses.Entries];
            entries.Add(new ScanCacheFileEntry(file.Path, file.Length, file.LastWriteUtcTicks, file.IsAssembly, file
                .Version, file.VersionSize,
                file.LicenseSize, file.LicenseProblem, licenses, types));
        }

        // Write to a unique temporary file in the same folder, then move it over the cache: a reader sees the old or
        // the new
        // file and never a torn one; two processes can write at once. Rejected: writing the cache in place.
        ScanCacheFile document = new(FormatVersion, entries);
        string? folder = Path.GetDirectoryName(_File);
        string temp = Path.Combine(folder ?? string.Empty, Invariant($"{Path.GetFileName(_File)}.{Guid.NewGuid():N}.tmp"));
        try
        {
            if (!string.IsNullOrEmpty(folder))
            {
                _ = Directory.CreateDirectory(folder);
            }

            using (FileStream stream = new(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, document, ScanCacheJsonContext.Default.ScanCacheFile);
            }

            File.Move(temp, _File, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _DeleteQuietly(temp);
        }
    }

    /// <summary>Removes a leftover temporary file; a failure is ignored because the file only wastes space.</summary>
    /// <param name="path">The temporary file.</param>
    private static void _DeleteQuietly(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort only: the temporary file has a unique name and nothing reads it.
        }
    }

    #endregion
}

/// <summary>The cache file as JSON.</summary>
/// <param name="Version">Format version, <see cref="ScanCache.FormatVersion"/>.</param>
/// <param name="Files">One entry per inspected file.</param>
internal sealed record ScanCacheFile(int Version, List<ScanCacheFileEntry> Files);

/// <summary>One inspected file in the cache file; the members mirror <see cref="ScannedFile"/>.</summary>
/// <param name="Path">Full path.</param>
/// <param name="Length">Length in bytes.</param>
/// <param name="LastWriteUtcTicks">Last write time (UTC ticks).</param>
/// <param name="IsAssembly">Whether the file is a plugin assembly candidate.</param>
/// <param name="Version">The version text.</param>
/// <param name="VersionSize">The version blob size; -1 without one.</param>
/// <param name="LicenseSize">The license resource size; -1 without one.</param>
/// <param name="LicenseProblem">Why the inventory cannot be read.</param>
/// <param name="Licenses">The inventory entries, or <see langword="null"/>.</param>
/// <param name="Types">The entry candidates.</param>
internal sealed record ScanCacheFileEntry(string Path, long Length, long LastWriteUtcTicks, bool IsAssembly,
    string? Version, long VersionSize,
    long LicenseSize, string? LicenseProblem, List<LicenseEntry>? Licenses, List<ScanCacheTypeEntry> Types);

/// <summary>One entry candidate in the cache file; the members mirror <see cref="ScannedEntry"/>.</summary>
/// <param name="TypeName">Full type name.</param>
/// <param name="DeclarationProblem">Declaration problem.</param>
/// <param name="HasEntry">Whether it carries the entry attribute.</param>
/// <param name="EntryProblem">Entry attribute problem.</param>
/// <param name="Name">Declared name.</param>
/// <param name="UiName">Declared UI name.</param>
/// <param name="Description">Declared description.</param>
/// <param name="HostMinimum">Declared host minimum.</param>
/// <param name="HostMaximumExclusive">Declared host maximum.</param>
/// <param name="HostProblem">Host attribute problem.</param>
/// <param name="EntryBlobSize">Entry blob size; -1 without the attribute.</param>
/// <param name="HostBlobSize">Host blob size; -1 without the attribute.</param>
/// <param name="Interfaces">Plain interfaces.</param>
/// <param name="KindBuilders">Kind builders.</param>
internal sealed record ScanCacheTypeEntry(string TypeName, string? DeclarationProblem, bool HasEntry,
    string? EntryProblem, string? Name,
    string? UiName, string? Description, string? HostMinimum, string? HostMaximumExclusive, string? HostProblem,
        long EntryBlobSize,
    long HostBlobSize, List<InterfaceRef> Interfaces, List<InterfaceRef> KindBuilders);

/// <summary>Source-generated serializer metadata for the cache file (no reflection, camel-case names).</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ScanCacheFile))]
internal sealed partial class ScanCacheJsonContext : JsonSerializerContext;
