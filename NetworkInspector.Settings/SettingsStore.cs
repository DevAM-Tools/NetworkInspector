// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Settings;

/// <summary>Outcome of a bounded read from an <see cref="ISettingsStore"/> or
/// <see cref="ISettingsStoreLock"/>.</summary>
public enum SettingsStoreReadKind
{
    /// <summary>The requested group file, manifest, or external configuration does not exist.</summary>
    NotFound = 0,

    /// <summary>The payload was read completely within the caller's byte cap.</summary>
    Found = 1,

    /// <summary>The payload exceeded the caller's byte cap before or during reading.</summary>
    TooLarge = 2,
}

/// <summary>
/// Result of a bounded read from a settings store.
/// Distinguishes missing entries, payloads within the size cap, and payloads rejected for exceeding the size cap.
/// </summary>
public readonly struct SettingsStoreReadResult
{
    #region State and construction

    /// <summary>Creates a read result.</summary>
    /// <param name="kind">The outcome kind.</param>
    /// <param name="bytes">Payload bytes when <paramref name="kind"/> is
    /// <see cref="SettingsStoreReadKind.Found"/>.</param>
    private SettingsStoreReadResult(SettingsStoreReadKind kind, byte[]? bytes)
    {
        Kind = kind;
        Bytes = bytes;
    }

    /// <summary>Outcome of the bounded read.</summary>
    public SettingsStoreReadKind Kind { get; }

    /// <summary>
    /// Payload bytes when <see cref="Kind"/> is <see cref="SettingsStoreReadKind.Found"/>;
    /// otherwise <see langword="null"/>.
    /// </summary>
    public byte[]? Bytes { get; }

    /// <summary>Result representing a missing entry.</summary>
    public static SettingsStoreReadResult NotFound => new(SettingsStoreReadKind.NotFound, null);

    /// <summary>Result representing an entry that exceeded the caller's byte cap.</summary>
    public static SettingsStoreReadResult TooLarge => new(SettingsStoreReadKind.TooLarge, null);

    /// <summary>Creates a result carrying the complete payload bytes read within the size cap.</summary>
    /// <param name="bytes">The payload bytes.</param>
    /// <returns>A found result carrying <paramref name="bytes"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="bytes"/> is <see langword="null"/>.</exception>
    public static SettingsStoreReadResult Found(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        return new SettingsStoreReadResult(SettingsStoreReadKind.Found, bytes);
    }

    #endregion
}

/// <summary>
/// Exclusively held write session on an <see cref="ISettingsStore"/>.
/// <para>
/// Writers read the latest group files and ownership manifest, replace or delete group files, update the ownership
/// manifest, clean up leftover temporary files, and call <see cref="Commit"/> before disposing the lock.
/// Transactional stores (such as <see cref="MemorySettingsStore"/>) stage writes until <see cref="Commit"/> and roll
/// back uncommitted writes on <see cref="IDisposable.Dispose"/>.
/// </para>
/// <para>
/// <b>Thread safety:</b> A lock instance is single-threaded per held session except that
/// <see cref="IDisposable.Dispose"/> is idempotent and thread-safe.
/// </para>
/// </summary>
public interface ISettingsStoreLock : IDisposable
{
    #region Exclusive store operations

    /// <summary>Lists all plain <c>*.json</c> group file names currently visible inside the locked store.</summary>
    /// <returns>Plain file names (for example <c>default.json</c> or <c>app.json</c>), without directory
    /// paths.</returns>
    IReadOnlyList<string> ListGroupFiles();

    /// <summary>Reads a group file within <paramref name="maxBytes"/> under the write lock.</summary>
    /// <param name="fileName">Plain <c>*.json</c> group file name without directory separators.</param>
    /// <param name="maxBytes">Maximum accepted payload size in bytes; must be positive.</param>
    /// <returns>The bounded read result.</returns>
    SettingsStoreReadResult ReadGroupFile(string fileName, long maxBytes);

    /// <summary>Reads the owned-group manifest within <paramref name="maxBytes"/> under the write lock.</summary>
    /// <param name="maxBytes">Maximum accepted payload size in bytes; must be positive.</param>
    /// <returns>The bounded read result.</returns>
    SettingsStoreReadResult ReadOwnedManifest(long maxBytes);

    /// <summary>Writes or atomically replaces a group file with UTF-8 JSON bytes.</summary>
    /// <param name="fileName">Plain <c>*.json</c> group file name without directory separators.</param>
    /// <param name="utf8Json">Complete UTF-8 JSON bytes of the group object.</param>
    void WriteGroupFile(string fileName, ReadOnlyMemory<byte> utf8Json);

    /// <summary>Deletes a group file when present; missing files are ignored.</summary>
    /// <param name="fileName">Plain <c>*.json</c> group file name without directory separators.</param>
    void DeleteGroupFile(string fileName);

    /// <summary>Writes or atomically replaces the owned-group manifest bytes.</summary>
    /// <param name="utf8Content">Complete UTF-8 manifest content.</param>
    void WriteOwnedManifest(ReadOnlyMemory<byte> utf8Content);

    /// <summary>Removes leftover temporary files from prior interrupted writes when the backend uses them.</summary>
    void CleanupTempFiles();

    /// <summary>Commits staged writes made through this lock handle.</summary>
    void Commit();

    #endregion
}

/// <summary>
/// Pluggable persistence backend for <see cref="SettingsManager"/>.
/// <para>
/// Read operations (<see cref="GroupFileExists"/>, <see cref="ListGroupFiles"/>, <see cref="ReadGroupFile"/>,
/// <see cref="ReadOwnedManifest"/>) must not create storage folders or lock files as a side effect. Write operations
/// acquire an exclusive <see cref="ISettingsStoreLock"/> honoring <see cref="SettingsLimits.FolderLockTimeout"/>.
/// </para>
/// <para>
/// <b>Thread safety:</b> Implementations must be thread-safe for concurrent readers and serialized writers across
/// multiple <see cref="SettingsManager"/> instances.
/// </para>
/// </summary>
public interface ISettingsStore
{
    #region Identity and metadata

    /// <summary>
    /// Display label or path identifying the backing store (for example the folder path of a
    /// <see cref="FileSettingsStore"/> or <c>"memory"</c> for a <see cref="MemorySettingsStore"/>).
    /// Exposed via <see cref="SettingsManager.StoragePath"/> and used in lock-timeout diagnostics.
    /// </summary>
    string? StorageLabel { get; }

    /// <summary>Safe file label of the owned-group manifest used in size-limit diagnostics.</summary>
    string ManifestLabel => SettingsStorageLayout.DefaultOwnedManifestFileName;

    /// <summary>
    /// Whether uncommitted writes made through <see cref="ISettingsStoreLock"/> roll back on disposal when
    /// <see cref="ISettingsStoreLock.Commit"/> was not called.
    /// </summary>
    bool IsTransactional => false;

    #endregion

    #region Read operations

    /// <summary>Returns whether the named group file exists without creating storage or taking a lock.</summary>
    /// <param name="fileName">Plain <c>*.json</c> group file name without directory separators.</param>
    /// <returns><see langword="true"/> when the group file exists; otherwise <see langword="false"/>.</returns>
    bool GroupFileExists(string fileName);

    /// <summary>Lists all plain <c>*.json</c> group file names currently stored, or empty when absent.</summary>
    /// <returns>Plain file names (for example <c>default.json</c> or <c>app.json</c>), without directory
    /// paths.</returns>
    IReadOnlyList<string> ListGroupFiles();

    /// <summary>Reads a group file within <paramref name="maxBytes"/> without modifying storage.</summary>
    /// <param name="fileName">Plain <c>*.json</c> group file name without directory separators.</param>
    /// <param name="maxBytes">Maximum accepted payload size in bytes; must be positive.</param>
    /// <returns>The bounded read result.</returns>
    SettingsStoreReadResult ReadGroupFile(string fileName, long maxBytes);

    /// <summary>Reads the owned-group manifest within <paramref name="maxBytes"/> without modifying storage.</summary>
    /// <param name="maxBytes">Maximum accepted payload size in bytes; must be positive.</param>
    /// <returns>The bounded read result.</returns>
    SettingsStoreReadResult ReadOwnedManifest(long maxBytes);

    /// <summary>
    /// Optional hook allowing non-filesystem stores to serve external JSON files referenced by string or path settings
    /// (see <see cref="SettingsManagerExtensions.TryLoadReferencedJsonConfig"/>).
    /// </summary>
    /// <param name="path">The path value stored in the setting.</param>
    /// <param name="maxBytes">Maximum accepted payload size in bytes; must be positive.</param>
    /// <param name="result">The bounded read result when handled without an error message.</param>
    /// <param name="error">A human-readable refusal message (for example path escape) when handled as a
    /// refusal.</param>
    /// <returns>
    /// <see langword="true"/> when this store handled the external configuration lookup;
    /// <see langword="false"/> when the store does not serve external configurations directly.
    /// </returns>
    bool TryReadExternalConfig(
        string path,
        long maxBytes,
        out SettingsStoreReadResult result,
        out string? error)
    {
        result = SettingsStoreReadResult.NotFound;
        error = null;
        return false;
    }

    #endregion

    #region Write locking

    /// <summary>Ensures backing storage is ready and acquires an exclusive write lock within
    /// <paramref name="timeout"/>.</summary>
    /// <param name="timeout">Maximum wait for the lock; <see cref="LimitValue.Off"/> waits indefinitely.</param>
    /// <returns>An exclusively held write lock.</returns>
    ISettingsStoreLock AcquireWriteLock(LimitValue timeout);

    /// <summary>
    /// Asynchronously ensures backing storage is ready and acquires an exclusive write lock within
    /// <paramref name="timeout"/> without blocking a thread.
    /// </summary>
    /// <param name="timeout">Maximum wait for the lock; <see cref="LimitValue.Off"/> waits indefinitely.</param>
    /// <param name="cancellationToken">Cancels waiting for the lock.</param>
    /// <returns>An exclusively held write lock.</returns>
    ValueTask<ISettingsStoreLock> AcquireWriteLockAsync(
        LimitValue timeout,
        CancellationToken cancellationToken = default);

    #endregion
}

/// <summary>
/// Shared file-name and path validation helpers for settings stores.
/// </summary>
internal static class SettingsStoreValidation
{
    #region Validation helpers

    /// <summary>Validates that <paramref name="fileName"/> is a plain <c>*.json</c> file name with no path segments,
    /// drive prefixes, or control characters.</summary>
    /// <param name="fileName">The group file name to validate.</param>
    /// <exception cref="ArgumentException">The file name is empty, contains path separators, drive colons, traversal,
    /// control characters, or does not end in <c>.json</c>.</exception>
    /// <remarks>
    /// Security: Threat: path traversal, drive-relative paths, or newline injection into the line-delimited ownership
    /// manifest. Mitigation: reject separators, colons, all Unicode control characters, and non-<c>*.json</c> names
    /// before any store lookup or write. Rejected: relying on <see cref="Path.GetFileName(string)"/> alone, which
    /// allows newlines on Unix and colons on non-Windows. Residual risk: group-name grammar rules (lowercase
    /// identifiers) are still enforced separately by <see cref="SettingNames.IsValidGroupName"/> during load.
    /// </remarks>
    internal static void ValidateGroupFileName(string fileName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        bool hasInvalidChar = false;
        foreach (char c in fileName)
        {
            if (c is '/' or '\\' or ':' || char.IsControl(c))
            {
                hasInvalidChar = true;
                break;
            }
        }

        if (hasInvalidChar
            || !string.Equals(Path.GetFileName(fileName), fileName, StringComparison.Ordinal)
            || !fileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
            || fileName.Length <= ".json".Length)
        {
            throw new ArgumentException(
                Invariant($"'{SettingValidation.Quote(fileName)}' is not a valid group file name."),
                nameof(fileName));
        }
    }

    /// <summary>
    /// Normalizes a relative logical path for in-memory external configuration lookups and rejects escapes, rooted
    /// paths, and control characters.
    /// </summary>
    /// <param name="path">The raw path from a setting or test setup.</param>
    /// <param name="normalized">Normalized slash-separated relative path when <see langword="true"/>.</param>
    /// <param name="error">Human-readable refusal reason when <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the path is confined and valid; otherwise
    /// <see langword="false"/>.</returns>
    /// <remarks>
    /// Security: Threat: path traversal, rooted escape, drive-prefix, or alternate-data-stream abuse from a
    /// user-editable setting value. Mitigation: reject control characters, rooted prefixes, colons, and escaping
    /// <c>..</c> segments, normalizing into a slash-separated relative key. Rejected: delegating to
    /// <see cref="Path.GetFullPath(string)"/>, which resolves against the process working directory. Residual risk:
    /// in-memory external keys match ordinally (case-sensitive).
    /// </remarks>
    internal static bool TryNormalizeRelativeExternalPath(
        string path,
        [NotNullWhen(true)] out string? normalized,
        out string? error)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            normalized = null;
            error = "Configuration file path is empty.";
            return false;
        }

        foreach (char c in path)
        {
            if (char.IsControl(c))
            {
                normalized = null;
                error = "Configuration file path is not a valid path.";
                return false;
            }
        }

        string label = SettingsFileAccess.SafeFileLabel(path);
        if (Path.IsPathRooted(path) || path.StartsWith('/') || path.StartsWith('\\'))
        {
            normalized = null;
            error = Invariant($"Configuration file path '{label}' resolves outside the allowed base directory.");
            return false;
        }

        string[] rawSegments = path.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        List<string> resolved = new(rawSegments.Length);
        foreach (string segment in rawSegments)
        {
            if (segment == ".")
            {
                continue;
            }

            if (segment == "..")
            {
                if (resolved.Count == 0)
                {
                    normalized = null;
                    error = Invariant($"Configuration file path '{label}' resolves outside the allowed base directory.");
                    return false;
                }

                resolved.RemoveAt(resolved.Count - 1);
                continue;
            }

            if (segment.Contains(':', StringComparison.Ordinal))
            {
                normalized = null;
                error = Invariant($"Configuration file path '{label}' resolves outside the allowed base directory.");
                return false;
            }

            resolved.Add(segment);
        }

        if (resolved.Count == 0)
        {
            normalized = null;
            error = "Configuration file path is not a valid path.";
            return false;
        }

        normalized = string.Join('/', resolved);
        error = null;
        return true;
    }

    #endregion
}

/// <summary>
/// Optional internal lazy enumeration capability for <see cref="ISettingsStore"/> implementations so
/// <see cref="SettingsManager.Load"/> can enforce <see cref="SettingsLimits.MaxGroupFiles"/> without materializing
/// every file name in a large folder.
/// </summary>
internal interface IGroupFileEnumerator
{
    /// <summary>Lazily yields group file names matching <c>*.json</c> in the store.</summary>
    /// <returns>A lazy sequence of file names without directory prefixes.</returns>
    IEnumerable<string> EnumerateGroupFiles();
}

/// <summary>
/// Filesystem-backed <see cref="ISettingsStore"/> persisting one indented UTF-8 JSON file per group inside a folder,
/// serialized across processes by <see cref="SettingsStorageLayout.LockFileName"/> and tracked by
/// <see cref="SettingsStorageLayout.OwnedManifestFileName"/>.
/// <para>
/// Construction never touches disk: the storage directory is created lazily when a write lock is acquired.
/// </para>
/// <para>
/// <b>Thread safety:</b> Thread-safe and stateless per call; concurrent readers share read/delete access and writers
/// serialize through the cross-process folder lock file.
/// </para>
/// </summary>
public sealed class FileSettingsStore : ISettingsStore, IGroupFileEnumerator
{
    #region State and construction

    /// <summary>
    /// Creates a filesystem store for <paramref name="storagePath"/> using the bookkeeping names of
    /// <paramref name="layout"/>. Does not inspect or create the folder until I/O runs.
    /// </summary>
    /// <param name="storagePath">Directory for group JSON files, lock file, and ownership manifest.</param>
    /// <param name="layout">The application layout naming the lock file and ownership manifest.</param>
    /// <exception cref="ArgumentNullException"><paramref name="storagePath"/> or <paramref name="layout"/> is
    /// <see langword="null"/>.</exception>
    public FileSettingsStore(string storagePath, SettingsStorageLayout layout)
    {
        ArgumentNullException.ThrowIfNull(storagePath);
        ArgumentNullException.ThrowIfNull(layout);
        StoragePath = storagePath;
        Layout = layout;
    }

    /// <summary>Directory path for JSON persistence.</summary>
    public string StoragePath { get; }

    /// <summary>Storage layout naming the lock file and ownership manifest.</summary>
    public SettingsStorageLayout Layout { get; }

    /// <inheritdoc/>
    public string? StorageLabel => StoragePath;

    /// <inheritdoc/>
    public string ManifestLabel => Layout.OwnedManifestFileName;

    #endregion

    #region Read operations

    /// <inheritdoc/>
    public bool GroupFileExists(string fileName)
    {
        SettingsStoreValidation.ValidateGroupFileName(fileName);
        if (string.IsNullOrEmpty(StoragePath))
        {
            return false;
        }

        return File.Exists(Path.Combine(StoragePath, fileName));
    }

    /// <inheritdoc/>
    public IReadOnlyList<string> ListGroupFiles() => [.. EnumerateGroupFiles()];

    /// <summary>Lazily enumerates <c>*.json</c> file names in <see cref="StoragePath"/> without collecting the full
    /// directory up front.</summary>
    /// <returns>Lazy sequence of group file names; empty when the directory does not exist.</returns>
    internal IEnumerable<string> EnumerateGroupFiles()
    {
        if (!Directory.Exists(StoragePath))
        {
            yield break;
        }

        foreach (string path in Directory.EnumerateFiles(StoragePath, "*.json"))
        {
            yield return Path.GetFileName(path);
        }
    }

    /// <inheritdoc/>
    IEnumerable<string> IGroupFileEnumerator.EnumerateGroupFiles() => EnumerateGroupFiles();

    /// <inheritdoc/>
    public SettingsStoreReadResult ReadGroupFile(string fileName, long maxBytes)
    {
        SettingsStoreValidation.ValidateGroupFileName(fileName);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        if (string.IsNullOrEmpty(StoragePath))
        {
            return SettingsStoreReadResult.NotFound;
        }

        return _ReadFileBounded(Path.Combine(StoragePath, fileName), maxBytes);
    }

    /// <inheritdoc/>
    public SettingsStoreReadResult ReadOwnedManifest(long maxBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        if (string.IsNullOrEmpty(StoragePath))
        {
            return SettingsStoreReadResult.NotFound;
        }

        return _ReadFileBounded(Path.Combine(StoragePath, Layout.OwnedManifestFileName), maxBytes);
    }

    #endregion

    #region Write locking

    /// <inheritdoc/>
    public ISettingsStoreLock AcquireWriteLock(LimitValue timeout)
    {
        _CreateStorageFolder(StoragePath);
        SettingsManager.FolderLock folderLock = SettingsManager.FolderLock.Acquire(
            StoragePath,
            Layout.LockFileName,
            timeout);
        return new FileSettingsStoreLock(this, folderLock);
    }

    /// <inheritdoc/>
    public async ValueTask<ISettingsStoreLock> AcquireWriteLockAsync(
        LimitValue timeout,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _CreateStorageFolder(StoragePath);
        SettingsManager.FolderLock folderLock = await SettingsManager.FolderLock
            .AcquireAsync(StoragePath, Layout.LockFileName, timeout, cancellationToken)
            .ConfigureAwait(false);
        return new FileSettingsStoreLock(this, folderLock);
    }

    #endregion

    #region Filesystem helpers

    /// <summary>Creates the storage folder, mapping framework path exceptions to
    /// <see cref="PersistenceSettingsException"/>.</summary>
    /// <param name="storagePath">The configured storage path.</param>
    /// <exception cref="PersistenceSettingsException">The path cannot be used by the filesystem.</exception>
    private static void _CreateStorageFolder(string storagePath)
    {
        try
        {
            _ = Directory.CreateDirectory(storagePath);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
        {
            throw PersistenceSettingsException.ForInvalidPath(ex);
        }
    }

    /// <summary>Reads a file with shared read/delete access and enforces <paramref name="maxBytes"/> on both reported
    /// length and actual bytes read.</summary>
    /// <param name="path">Target file path.</param>
    /// <param name="maxBytes">Maximum accepted payload size in bytes.</param>
    /// <returns>The bounded read result.</returns>
    private static SettingsStoreReadResult _ReadFileBounded(string path, long maxBytes)
    {
        try
        {
            using FileStream stream = SettingsFileAccess.OpenSharedRead(path);
            if (stream.Length > maxBytes)
            {
                return SettingsStoreReadResult.TooLarge;
            }

            // Cap initial buffer allocation at 1 MiB so an unusually large reported length cannot force a giant upfront
            // allocation before bytes are read.
            int initialCapacity = stream.Length > 0
                ? checked((int)Math.Min(stream.Length, 1024 * 1024))
                : 0;
            using BoundedReadStream bounded = new(stream, maxBytes);
            using MemoryStream buffer = new(initialCapacity);
            bounded.CopyTo(buffer);
            if (bounded.Exceeded)
            {
                return SettingsStoreReadResult.TooLarge;
            }

            // Perf: reuse the exact-sized MemoryStream backing array when capacity matches length, avoiding a second
            // full-file allocation and copy on every group/manifest read.
            if (buffer.TryGetBuffer(out ArraySegment<byte> segment)
                && segment.Offset == 0
                && segment.Array is not null
                && segment.Count == segment.Array.Length)
            {
                return SettingsStoreReadResult.Found(segment.Array);
            }

            return SettingsStoreReadResult.Found(buffer.ToArray());
        }
        catch (FileNotFoundException)
        {
            return SettingsStoreReadResult.NotFound;
        }
        catch (DirectoryNotFoundException)
        {
            return SettingsStoreReadResult.NotFound;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
        {
            throw PersistenceSettingsException.ForInvalidPath(ex);
        }
    }

    /// <summary>Writes complete bytes to a unique temporary file and atomically replaces
    /// <paramref name="targetPath"/>.</summary>
    /// <param name="targetPath">Destination path.</param>
    /// <param name="content">Bytes to write.</param>
    private static void _WriteAtomic(string targetPath, ReadOnlyMemory<byte> content)
    {
        string tempPath = SettingsFileAccess.NewTempPath(targetPath);
        try
        {
            using (FileStream stream = new(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(content.Span);
            }

            SettingsFileAccess.ReplaceFile(tempPath, targetPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try
            {
                File.Delete(tempPath);
            }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
            {
                // The next save cleans up any leftover temporary file carrying this unique id.
            }

            throw;
        }
    }

    /// <summary>Held cross-process lock handle for <see cref="FileSettingsStore"/>.</summary>
    private sealed class FileSettingsStoreLock : ISettingsStoreLock
    {
        /// <summary>Owning store.</summary>
        private readonly FileSettingsStore _Store;

        /// <summary>Underlying cross-process lock file handle.</summary>
        private readonly SettingsManager.FolderLock _FolderLock;

        /// <summary>Non-zero once disposed.</summary>
        private int _Disposed;

        /// <summary>Creates a lock handle wrapping <paramref name="folderLock"/>.</summary>
        /// <param name="store">The owning filesystem store.</param>
        /// <param name="folderLock">The acquired folder lock.</param>
        internal FileSettingsStoreLock(FileSettingsStore store, SettingsManager.FolderLock folderLock)
        {
            _Store = store;
            _FolderLock = folderLock;
        }

        /// <inheritdoc/>
        public IReadOnlyList<string> ListGroupFiles()
        {
            _ThrowIfDisposed();
            return _Store.ListGroupFiles();
        }

        /// <inheritdoc/>
        public SettingsStoreReadResult ReadGroupFile(string fileName, long maxBytes)
        {
            _ThrowIfDisposed();
            return _Store.ReadGroupFile(fileName, maxBytes);
        }

        /// <inheritdoc/>
        public SettingsStoreReadResult ReadOwnedManifest(long maxBytes)
        {
            _ThrowIfDisposed();
            return _Store.ReadOwnedManifest(maxBytes);
        }

        /// <inheritdoc/>
        public void WriteGroupFile(string fileName, ReadOnlyMemory<byte> utf8Json)
        {
            _ThrowIfDisposed();
            SettingsStoreValidation.ValidateGroupFileName(fileName);
            _WriteAtomic(Path.Combine(_Store.StoragePath, fileName), utf8Json);
        }

        /// <inheritdoc/>
        public void DeleteGroupFile(string fileName)
        {
            _ThrowIfDisposed();
            SettingsStoreValidation.ValidateGroupFileName(fileName);
            File.Delete(Path.Combine(_Store.StoragePath, fileName));
        }

        /// <inheritdoc/>
        public void WriteOwnedManifest(ReadOnlyMemory<byte> utf8Content)
        {
            _ThrowIfDisposed();
            _WriteAtomic(Path.Combine(_Store.StoragePath, _Store.Layout.OwnedManifestFileName), utf8Content);
        }

        /// <inheritdoc/>
        public void CleanupTempFiles()
        {
            _ThrowIfDisposed();
            foreach (string tempFile in Directory.EnumerateFiles(_Store.StoragePath, "*.tmp"))
            {
                if (SettingsFileAccess.IsTempFileName(Path.GetFileName(tempFile)))
                {
                    File.Delete(tempFile);
                }
            }
        }

        /// <inheritdoc/>
        public void Commit() => _ThrowIfDisposed();

        /// <inheritdoc/>
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _Disposed, 1) == 0)
            {
                _FolderLock.Dispose();
            }
        }

        /// <summary>Throws when this lock handle has already been disposed.</summary>
        private void _ThrowIfDisposed() =>
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _Disposed) != 0, this);
    }

    #endregion
}

/// <summary>
/// Thread-safe, in-memory <see cref="ISettingsStore"/> for tests, sandboxed hosts, and non-filesystem runtimes.
/// <para>
/// Supports concurrent access across multiple <see cref="SettingsManager"/> instances, exclusive write locking with
/// <see cref="SettingsLimits.FolderLockTimeout"/> and cancellation, transactional staging (disposing a lock without
/// calling <see cref="ISettingsStoreLock.Commit"/> rolls back all staged writes), and in-memory external configuration
/// files without touching the host filesystem.
/// </para>
/// </summary>
public sealed class MemorySettingsStore : ISettingsStore
{
    #region State and construction

    // Concurrency primitive choice: an object monitor + LinkedList<LockWaiter> + TaskCompletionSource<bool> provides
    // strict FIFO ordering across mixed synchronous (Monitor.Wait) and asynchronous callers, O(1) waiter unlink on
    // timeout/cancellation, and zero OS wait-handle allocation (avoiding IDisposable on MemorySettingsStore;
    // SemaphoreSlim lacks mixed sync/async FIFO ordering and allocates an OS event on sync wait).
    /// <summary>Guards committed group files, manifest, external configs, and lock queue state.</summary>
    private readonly object _SyncLock = new();

    /// <summary>Committed group files keyed by file name ignoring case.</summary>
    private readonly Dictionary<string, byte[]> _GroupFiles = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Committed owned-group manifest bytes, or <see langword="null"/> when absent.</summary>
    private byte[]? _OwnedManifest;

    /// <summary>In-memory external JSON configuration files keyed by normalized relative path.</summary>
    private readonly Dictionary<string, byte[]> _ExternalConfigs = new(StringComparer.Ordinal);

    /// <summary>Whether an exclusive write lock is currently held.</summary>
    private bool _WriteLockHeld;

    /// <summary>FIFO waiters queued for the exclusive write lock; guarded by <see cref="_SyncLock"/>.</summary>
    private readonly LinkedList<LockWaiter> _LockWaiters = new();

    /// <summary>Creates an in-memory settings store.</summary>
    /// <param name="storageLabel">Optional display label exposed via <see cref="StorageLabel"/>; defaults to
    /// <c>"memory"</c>.</param>
    public MemorySettingsStore(string? storageLabel = "memory")
    {
        StorageLabel = storageLabel;
    }

    /// <inheritdoc/>
    public string? StorageLabel { get; }

    /// <inheritdoc/>
    public bool IsTransactional => true;

    #endregion

    #region Direct inspection and seeding helpers

    /// <summary>Stores raw UTF-8 bytes for a group file directly in committed state.</summary>
    /// <param name="fileName">Plain <c>*.json</c> group file name.</param>
    /// <param name="utf8Json">Raw bytes to store.</param>
    public void SetGroupFile(string fileName, ReadOnlySpan<byte> utf8Json)
    {
        SettingsStoreValidation.ValidateGroupFileName(fileName);
        byte[] copy = utf8Json.ToArray();
        lock (_SyncLock)
        {
            _GroupFiles[fileName] = copy;
        }
    }

    /// <summary>Encodes <paramref name="utf8Json"/> as UTF-8 without BOM and stores it as a committed group
    /// file.</summary>
    /// <param name="fileName">Plain <c>*.json</c> group file name.</param>
    /// <param name="utf8Json">Text content to store.</param>
    /// <exception cref="ArgumentNullException"><paramref name="utf8Json"/> is <see langword="null"/>.</exception>
    public void SetGroupFile(string fileName, string utf8Json)
    {
        ArgumentNullException.ThrowIfNull(utf8Json);
        SetGroupFile(fileName, Encoding.UTF8.GetBytes(utf8Json));
    }

    /// <summary>Reads a defensive copy of a committed group file when present.</summary>
    /// <param name="fileName">Plain <c>*.json</c> group file name.</param>
    /// <param name="utf8Json">Defensive copy of the stored bytes when <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the group file exists.</returns>
    public bool TryGetGroupFile(string fileName, [NotNullWhen(true)] out byte[]? utf8Json)
    {
        SettingsStoreValidation.ValidateGroupFileName(fileName);
        lock (_SyncLock)
        {
            if (_GroupFiles.TryGetValue(fileName, out byte[]? stored))
            {
                utf8Json = stored.ToArray();
                return true;
            }
        }

        utf8Json = null;
        return false;
    }

    /// <summary>Removes a committed group file when present.</summary>
    /// <param name="fileName">Plain <c>*.json</c> group file name.</param>
    /// <returns><see langword="true"/> when the file existed and was removed.</returns>
    public bool RemoveGroupFile(string fileName)
    {
        SettingsStoreValidation.ValidateGroupFileName(fileName);
        lock (_SyncLock)
        {
            return _GroupFiles.Remove(fileName);
        }
    }

    /// <summary>Sets the committed owned-group manifest bytes directly.</summary>
    /// <param name="utf8Content">Manifest bytes.</param>
    public void SetOwnedManifest(ReadOnlySpan<byte> utf8Content)
    {
        byte[] copy = utf8Content.ToArray();
        lock (_SyncLock)
        {
            _OwnedManifest = copy;
        }
    }

    /// <summary>Returns a defensive copy of the committed owned-group manifest, or <see langword="null"/> when
    /// absent.</summary>
    /// <returns>Manifest bytes or <see langword="null"/>.</returns>
    public byte[]? GetOwnedManifest()
    {
        lock (_SyncLock)
        {
            return _OwnedManifest?.ToArray();
        }
    }

    /// <summary>Stores an in-memory external configuration payload under a relative logical path.</summary>
    /// <param name="relativePath">Relative path confined inside the store (no leading root or escaping
    /// <c>..</c>).</param>
    /// <param name="utf8Json">Raw payload bytes.</param>
    /// <exception cref="ArgumentException"><paramref name="relativePath"/> is invalid or escapes the store
    /// root.</exception>
    public void SetExternalConfig(string relativePath, ReadOnlySpan<byte> utf8Json)
    {
        if (!SettingsStoreValidation.TryNormalizeRelativeExternalPath(
            relativePath,
            out string? normalized,
            out string? error))
        {
            throw new ArgumentException(error, nameof(relativePath));
        }

        byte[] copy = utf8Json.ToArray();
        lock (_SyncLock)
        {
            _ExternalConfigs[normalized] = copy;
        }
    }

    /// <summary>Encodes <paramref name="utf8Json"/> as UTF-8 and stores it as an in-memory external
    /// configuration.</summary>
    /// <param name="relativePath">Relative path confined inside the store.</param>
    /// <param name="utf8Json">JSON text payload.</param>
    /// <exception cref="ArgumentNullException"><paramref name="utf8Json"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="relativePath"/> is invalid or escapes the store
    /// root.</exception>
    public void SetExternalConfig(string relativePath, string utf8Json)
    {
        ArgumentNullException.ThrowIfNull(utf8Json);
        SetExternalConfig(relativePath, Encoding.UTF8.GetBytes(utf8Json));
    }

    #endregion

    #region Read operations

    /// <inheritdoc/>
    public bool GroupFileExists(string fileName)
    {
        SettingsStoreValidation.ValidateGroupFileName(fileName);
        lock (_SyncLock)
        {
            return _GroupFiles.ContainsKey(fileName);
        }
    }

    /// <inheritdoc/>
    public IReadOnlyList<string> ListGroupFiles()
    {
        lock (_SyncLock)
        {
            if (_GroupFiles.Count == 0)
            {
                return [];
            }

            return [.. _GroupFiles.Keys];
        }
    }

    /// <inheritdoc/>
    public SettingsStoreReadResult ReadGroupFile(string fileName, long maxBytes)
    {
        SettingsStoreValidation.ValidateGroupFileName(fileName);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        lock (_SyncLock)
        {
            if (!_GroupFiles.TryGetValue(fileName, out byte[]? stored))
            {
                return SettingsStoreReadResult.NotFound;
            }

            return _BoundBytes(stored, maxBytes);
        }
    }

    /// <inheritdoc/>
    public SettingsStoreReadResult ReadOwnedManifest(long maxBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        lock (_SyncLock)
        {
            if (_OwnedManifest is null)
            {
                return SettingsStoreReadResult.NotFound;
            }

            return _BoundBytes(_OwnedManifest, maxBytes);
        }
    }

    /// <inheritdoc/>
    public bool TryReadExternalConfig(
        string path,
        long maxBytes,
        out SettingsStoreReadResult result,
        out string? error)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        if (!SettingsStoreValidation.TryNormalizeRelativeExternalPath(path, out string? normalized, out error))
        {
            result = SettingsStoreReadResult.NotFound;
            return true;
        }

        lock (_SyncLock)
        {
            if (!_ExternalConfigs.TryGetValue(normalized, out byte[]? stored))
            {
                result = SettingsStoreReadResult.NotFound;
                return true;
            }

            result = _BoundBytes(stored, maxBytes);
            return true;
        }
    }

    #endregion

    #region Write locking

    /// <inheritdoc/>
    public ISettingsStoreLock AcquireWriteLock(LimitValue timeout)
    {
        long start = Stopwatch.GetTimestamp();
        bool releaseOnFault = false;
        try
        {
            lock (_SyncLock)
            {
                if (!_WriteLockHeld)
                {
                    _WriteLockHeld = true;
                    return new MemorySettingsStoreLock(this);
                }

                LockWaiter waiter = new(asyncSource: null);
                LinkedListNode<LockWaiter> node = _LockWaiters.AddLast(waiter);
                try
                {
                    while (!waiter.Granted)
                    {
                        if (timeout.IsOff)
                        {
                            _ = Monitor.Wait(_SyncLock);
                            continue;
                        }

                        double elapsedMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                        double remainingMs = timeout.Ceiling - elapsedMs;
                        if (remainingMs <= 0)
                        {
                            waiter.Canceled = true;
                            if (node.List is not null)
                            {
                                _LockWaiters.Remove(node);
                            }

                            break;
                        }

                        int waitMs = remainingMs >= int.MaxValue
                            ? int.MaxValue
                            : Math.Max(1, checked((int)Math.Ceiling(remainingMs)));
                        _ = Monitor.Wait(_SyncLock, waitMs);
                    }
                }
                catch
                {
                    if (waiter.Granted)
                    {
                        releaseOnFault = true;
                    }
                    else
                    {
                        waiter.Canceled = true;
                        if (node.List is not null)
                        {
                            _LockWaiters.Remove(node);
                        }
                    }

                    throw;
                }

                if (waiter.Granted)
                {
                    return new MemorySettingsStoreLock(this);
                }
            }
        }
        finally
        {
            if (releaseOnFault)
            {
                _ReleaseWriteLock();
            }
        }

        throw PersistenceSettingsException.ForLocked(StorageLabel ?? "memory", timeout);
    }

    /// <inheritdoc/>
    public async ValueTask<ISettingsStoreLock> AcquireWriteLockAsync(
        LimitValue timeout,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        long start = Stopwatch.GetTimestamp();
        TaskCompletionSource<bool> asyncSource;
        LinkedListNode<LockWaiter> node;
        lock (_SyncLock)
        {
            if (!_WriteLockHeld)
            {
                _WriteLockHeld = true;
                return new MemorySettingsStoreLock(this);
            }

            asyncSource = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            node = _LockWaiters.AddLast(new LockWaiter(asyncSource));
        }

        try
        {
            if (timeout.IsOff)
            {
                _ = await asyncSource.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            else
            {
                while (true)
                {
                    double elapsedMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                    double remainingMs = timeout.Ceiling - elapsedMs;
                    if (remainingMs <= 0)
                    {
                        throw new TimeoutException();
                    }

                    // Task.WaitAsync caps timeouts below uint.MaxValue ms; slice longer finite limits into
                    // int.MaxValue ms chunks so valid LimitValue values never throw ArgumentOutOfRangeException or
                    // OverflowException.
                    int chunkMs = remainingMs >= int.MaxValue
                        ? int.MaxValue
                        : Math.Max(1, checked((int)Math.Ceiling(remainingMs)));
                    try
                    {
                        _ = await asyncSource.Task
                            .WaitAsync(TimeSpan.FromMilliseconds(chunkMs), cancellationToken)
                            .ConfigureAwait(false);
                        break;
                    }
                    catch (TimeoutException) when (remainingMs > chunkMs)
                    {
                        // Continue waiting for the remaining finite budget.
                    }
                }
            }

            return new MemorySettingsStoreLock(this);
        }
        catch (TimeoutException)
        {
            _CancelOrReleaseAsyncWaiter(asyncSource, node, CancellationToken.None);
            throw PersistenceSettingsException.ForLocked(StorageLabel ?? "memory", timeout);
        }
        catch (OperationCanceledException)
        {
            _CancelOrReleaseAsyncWaiter(asyncSource, node, cancellationToken);
            throw;
        }
        catch
        {
            _CancelOrReleaseAsyncWaiter(asyncSource, node, CancellationToken.None);
            throw;
        }
    }

    /// <summary>Cancels and unlinks an async waiter, or releases ownership if the releaser already granted
    /// it.</summary>
    /// <param name="asyncSource">The waiter's completion source.</param>
    /// <param name="node">The waiter's linked-list node.</param>
    /// <param name="cancellationToken">Token recorded on cancellation.</param>
    private void _CancelOrReleaseAsyncWaiter(
        TaskCompletionSource<bool> asyncSource,
        LinkedListNode<LockWaiter> node,
        CancellationToken cancellationToken)
    {
        if (asyncSource.TrySetCanceled(cancellationToken))
        {
            lock (_SyncLock)
            {
                if (node.List is not null)
                {
                    _LockWaiters.Remove(node);
                }
            }
        }
        else
        {
            _ReleaseWriteLock();
        }
    }

    /// <summary>Hands the exclusive write lock to the next live waiter, or marks it free.</summary>
    private void _ReleaseWriteLock()
    {
        while (true)
        {
            TaskCompletionSource<bool>? asyncTarget = null;
            lock (_SyncLock)
            {
                while (_LockWaiters.First is { } first)
                {
                    _LockWaiters.RemoveFirst();
                    LockWaiter next = first.Value;
                    if (next.Canceled)
                    {
                        continue;
                    }

                    if (next.AsyncSource is not null)
                    {
                        asyncTarget = next.AsyncSource;
                        break;
                    }

                    next.Granted = true;
                    Monitor.PulseAll(_SyncLock);
                    return;
                }

                if (asyncTarget is null)
                {
                    _WriteLockHeld = false;
                    return;
                }
            }

            if (asyncTarget.TrySetResult(true))
            {
                return;
            }
        }
    }

    /// <summary>Returns a bounded defensive copy of <paramref name="stored"/> or
    /// <see cref="SettingsStoreReadResult.TooLarge"/>.</summary>
    /// <param name="stored">Stored bytes.</param>
    /// <param name="maxBytes">Caller's byte cap.</param>
    /// <returns>The bounded read result.</returns>
    private static SettingsStoreReadResult _BoundBytes(byte[] stored, long maxBytes) =>
        stored.LongLength > maxBytes
            ? SettingsStoreReadResult.TooLarge
            : SettingsStoreReadResult.Found(stored.ToArray());

    /// <summary>Waiter node in the FIFO write-lock queue supporting both synchronous and asynchronous
    /// callers.</summary>
    private sealed class LockWaiter
    {
        /// <summary>Creates a waiter node.</summary>
        /// <param name="asyncSource">Completion source for async waiters, or <see langword="null"/> for sync
        /// waiters.</param>
        internal LockWaiter(TaskCompletionSource<bool>? asyncSource)
        {
            AsyncSource = asyncSource;
        }

        /// <summary>Completion source for async waiters, or <see langword="null"/> for synchronous waiters.</summary>
        internal TaskCompletionSource<bool>? AsyncSource { get; }

        /// <summary>Whether ownership was handed to this synchronous waiter; guarded by <c>_SyncLock</c>.</summary>
        internal bool Granted { get; set; }

        /// <summary>Whether this synchronous waiter timed out and should be skipped; guarded by
        /// <c>_SyncLock</c>.</summary>
        internal bool Canceled { get; set; }
    }

    /// <summary>Transactional write lock handle for <see cref="MemorySettingsStore"/>.</summary>
    private sealed class MemorySettingsStoreLock : ISettingsStoreLock
    {
        /// <summary>Owning in-memory store.</summary>
        private readonly MemorySettingsStore _Store;

        /// <summary>Staged group file writes (<see langword="byte"/>[]) and deletions
        /// (<see langword="null"/>).</summary>
        private readonly Dictionary<string, byte[]?> _StagedGroupFiles = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Whether the owned-group manifest has been written in this lock session.</summary>
        private bool _ManifestStaged;

        /// <summary>Staged owned-group manifest payload.</summary>
        private byte[]? _StagedManifest;

        /// <summary>Non-zero once disposed.</summary>
        private int _Disposed;

        /// <summary>Creates a transactional write lock handle for <paramref name="store"/>.</summary>
        /// <param name="store">The owning store.</param>
        internal MemorySettingsStoreLock(MemorySettingsStore store)
        {
            _Store = store;
        }

        /// <inheritdoc/>
        public IReadOnlyList<string> ListGroupFiles()
        {
            _ThrowIfDisposed();
            HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
            lock (_Store._SyncLock)
            {
                foreach (string key in _Store._GroupFiles.Keys)
                {
                    names.Add(key);
                }
            }

            foreach (KeyValuePair<string, byte[]?> entry in _StagedGroupFiles)
            {
                if (entry.Value is null)
                {
                    names.Remove(entry.Key);
                }
                else
                {
                    names.Add(entry.Key);
                }
            }

            return names.Count == 0
                ? []
                : [.. names];
        }

        /// <inheritdoc/>
        public SettingsStoreReadResult ReadGroupFile(string fileName, long maxBytes)
        {
            _ThrowIfDisposed();
            SettingsStoreValidation.ValidateGroupFileName(fileName);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
            if (_StagedGroupFiles.TryGetValue(fileName, out byte[]? staged))
            {
                return staged is null
                    ? SettingsStoreReadResult.NotFound
                    : _BoundBytes(staged, maxBytes);
            }

            return _Store.ReadGroupFile(fileName, maxBytes);
        }

        /// <inheritdoc/>
        public SettingsStoreReadResult ReadOwnedManifest(long maxBytes)
        {
            _ThrowIfDisposed();
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
            if (_ManifestStaged)
            {
                return _StagedManifest is null
                    ? SettingsStoreReadResult.NotFound
                    : _BoundBytes(_StagedManifest, maxBytes);
            }

            return _Store.ReadOwnedManifest(maxBytes);
        }

        /// <inheritdoc/>
        public void WriteGroupFile(string fileName, ReadOnlyMemory<byte> utf8Json)
        {
            _ThrowIfDisposed();
            SettingsStoreValidation.ValidateGroupFileName(fileName);
            _StagedGroupFiles[fileName] = utf8Json.ToArray();
        }

        /// <inheritdoc/>
        public void DeleteGroupFile(string fileName)
        {
            _ThrowIfDisposed();
            SettingsStoreValidation.ValidateGroupFileName(fileName);
            _StagedGroupFiles[fileName] = null;
        }

        /// <inheritdoc/>
        public void WriteOwnedManifest(ReadOnlyMemory<byte> utf8Content)
        {
            _ThrowIfDisposed();
            _ManifestStaged = true;
            _StagedManifest = utf8Content.ToArray();
        }

        /// <inheritdoc/>
        public void CleanupTempFiles() => _ThrowIfDisposed();

        /// <inheritdoc/>
        public void Commit()
        {
            _ThrowIfDisposed();
            lock (_Store._SyncLock)
            {
                foreach (KeyValuePair<string, byte[]?> entry in _StagedGroupFiles)
                {
                    if (entry.Value is null)
                    {
                        _Store._GroupFiles.Remove(entry.Key);
                    }
                    else
                    {
                        _Store._GroupFiles[entry.Key] = entry.Value;
                    }
                }

                if (_ManifestStaged)
                {
                    _Store._OwnedManifest = _StagedManifest;
                }
            }

            _StagedGroupFiles.Clear();
            _ManifestStaged = false;
            _StagedManifest = null;
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _Disposed, 1) == 0)
            {
                // Uncommitted staged mutations are discarded cleanly when releasing the lock.
                _StagedGroupFiles.Clear();
                _ManifestStaged = false;
                _StagedManifest = null;
                _Store._ReleaseWriteLock();
            }
        }

        /// <summary>Throws when this lock handle has already been disposed.</summary>
        private void _ThrowIfDisposed() =>
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _Disposed) != 0, this);
    }

    #endregion
}
