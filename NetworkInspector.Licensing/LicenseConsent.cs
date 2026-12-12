// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing;

#region Store contract

/// <summary>The outcome of reading a stored consent marker.</summary>
public enum LicenseMarkerReadKind : byte
{
    /// <summary>No marker exists for the requested hash.</summary>
    NotFound,

    /// <summary>A marker was read within the byte limit.</summary>
    Found,

    /// <summary>A marker exists but exceeds the byte limit and is treated as damaged.</summary>
    TooLarge,
}

/// <summary>Result of reading one consent marker from a store.</summary>
/// <param name="Kind">Whether the marker was found, missing, or too large.</param>
/// <param name="Bytes">The raw marker bytes when <paramref name="Kind"/> is <see cref="LicenseMarkerReadKind.Found"/>;
/// otherwise <see langword="null"/>.</param>
public readonly record struct LicenseMarkerReadResult(LicenseMarkerReadKind Kind, byte[]? Bytes)
{
    /// <summary>No marker exists for the hash.</summary>
    public static LicenseMarkerReadResult NotFound => new(LicenseMarkerReadKind.NotFound, null);

    /// <summary>The marker exceeded the maximum byte limit.</summary>
    public static LicenseMarkerReadResult TooLarge => new(LicenseMarkerReadKind.TooLarge, null);

    /// <summary>Creates a found marker result.</summary>
    /// <param name="bytes">The raw marker bytes.</param>
    /// <returns>A found result.</returns>
    public static LicenseMarkerReadResult Found(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        return new LicenseMarkerReadResult(LicenseMarkerReadKind.Found, bytes);
    }
}

/// <summary>Persistence boundary for license acceptance markers. Implementations must be thread-safe.</summary>
public interface ILicenseConsentStore
{
    /// <summary>Human-readable location label for diagnostics (such as the marker folder path or
    /// <c>memory</c>).</summary>
    string StorageLabel { get; }

    /// <summary>Reads the raw marker bytes for <paramref name="hash"/> up to <paramref name="maxBytes"/>
    /// bytes.</summary>
    /// <param name="hash">A validated 64-character lowercase hexadecimal hash.</param>
    /// <param name="maxBytes">The maximum accepted byte count (at least 1).</param>
    /// <param name="result">The read result when this method returns <see langword="true"/>.</param>
    /// <param name="problem">The storage error text when this method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the store answered cleanly (including <c>NotFound</c> or <c>TooLarge</c>);
    /// <see langword="false"/> on a storage or policy failure.</returns>
    bool TryReadMarker(string hash, int maxBytes, out LicenseMarkerReadResult result,
        [NotNullWhen(false)] out string? problem);

    /// <summary>Atomically persists the marker bytes for <paramref name="hash"/>.</summary>
    /// <param name="hash">A validated 64-character lowercase hexadecimal hash.</param>
    /// <param name="content">The canonical marker bytes.</param>
    /// <param name="problem">The storage error text when this method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the marker is persisted cleanly.</returns>
    bool TryWriteMarker(string hash, ReadOnlySpan<byte> content, [NotNullWhen(false)] out string? problem);
}

#endregion

#region Memory store

/// <summary>In-memory <see cref="ILicenseConsentStore"/> for headless hosts and deterministic tests.
/// Thread-safe.</summary>
public sealed class MemoryLicenseConsentStore : ILicenseConsentStore
{
    /// <summary>Guards all store state.</summary>
    private readonly Lock _Lock = new();

    /// <summary>Stored raw markers keyed by canonical 64-hex hash.</summary>
    private readonly Dictionary<string, byte[]> _Markers = new(StringComparer.Ordinal);

    /// <summary>Optional write error message injected for failure-path testing.</summary>
    private string? _SimulatedWriteFailure;

    /// <inheritdoc/>
    public string StorageLabel => "memory";

    /// <summary>When non-null, every <see cref="TryWriteMarker"/> call fails with this message.</summary>
    public string? SimulatedWriteFailure
    {
        get
        {
            lock (_Lock)
            {
                return _SimulatedWriteFailure;
            }
        }
        set
        {
            lock (_Lock)
            {
                _SimulatedWriteFailure = value;
            }
        }
    }

    /// <summary>Directly inserts or replaces raw marker bytes (including damaged or oversized payloads).</summary>
    /// <param name="hash">A valid 64-character lowercase hexadecimal hash.</param>
    /// <param name="bytes">The raw bytes to store.</param>
    public void SetRawMarker(string hash, byte[] bytes)
    {
        _RequireHash(hash);
        ArgumentNullException.ThrowIfNull(bytes);
        lock (_Lock)
        {
            _Markers[hash] = [.. bytes];
        }
    }

    /// <summary>Removes the stored marker for <paramref name="hash"/>, if present.</summary>
    /// <param name="hash">A valid 64-character lowercase hexadecimal hash.</param>
    public void RemoveMarker(string hash)
    {
        _RequireHash(hash);
        lock (_Lock)
        {
            _ = _Markers.Remove(hash);
        }
    }

    /// <inheritdoc/>
    public bool TryReadMarker(string hash, int maxBytes, out LicenseMarkerReadResult result,
        [NotNullWhen(false)] out string? problem)
    {
        _RequireHash(hash);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxBytes, 1);
        lock (_Lock)
        {
            if (!_Markers.TryGetValue(hash, out byte[]? stored))
            {
                result = LicenseMarkerReadResult.NotFound;
                problem = null;
                return true;
            }

            result = stored.Length > maxBytes
                ? LicenseMarkerReadResult.TooLarge
                : LicenseMarkerReadResult.Found([.. stored]);
            problem = null;
            return true;
        }
    }

    /// <inheritdoc/>
    public bool TryWriteMarker(string hash, ReadOnlySpan<byte> content, [NotNullWhen(false)] out string? problem)
    {
        _RequireHash(hash);
        lock (_Lock)
        {
            if (_SimulatedWriteFailure is not null)
            {
                problem = _SimulatedWriteFailure;
                return false;
            }

            _Markers[hash] = content.ToArray();
            problem = null;
            return true;
        }
    }

    /// <summary>Validates that <paramref name="hash"/> is 64 lowercase hexadecimal characters.</summary>
    /// <param name="hash">The hash.</param>
    private static void _RequireHash(string hash)
    {
        if (!LicenseHash.IsValid(hash))
        {
            throw new ArgumentException("The marker name needs a 64-character lower-case hexadecimal hash.",
                nameof(hash));
        }
    }
}

#endregion

#region File store

/// <summary>
/// Filesystem <see cref="ILicenseConsentStore"/> storing one file per hash at <c>{root}/accepted-{hash}.txt</c>.
/// Thread-safe and safe across processes: writes to a unique temporary file, flushes to disk, moves atomically, and
/// refuses symbolic links and junctions on the root folder and marker path.
/// </summary>
public sealed class FileLicenseConsentStore : ILicenseConsentStore
{
    /// <summary>Maximum atomic replacement attempts when another process transiently locks the target marker.</summary>
    private const int _MaxReplaceAttempts = 6;

    /// <summary>Creates a filesystem store rooted at <paramref name="rootFolder"/>. Relative paths are resolved
    /// against the construction-time working directory so later directory changes cannot shift marker I/O.</summary>
    /// <param name="rootFolder">The folder that holds <c>accepted-{hash}.txt</c> files.</param>
    /// <exception cref="ArgumentNullException"><paramref name="rootFolder"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="rootFolder"/> is empty or whitespace.</exception>
    public FileLicenseConsentStore(string rootFolder)
    {
        ArgumentNullException.ThrowIfNull(rootFolder);
        if (string.IsNullOrWhiteSpace(rootFolder))
        {
            throw new ArgumentException("The consent folder path must not be empty.", nameof(rootFolder));
        }

        RootFolder = Path.GetFullPath(rootFolder);
    }

    /// <summary>The marker folder path.</summary>
    public string RootFolder { get; }

    /// <inheritdoc/>
    public string StorageLabel => RootFolder;

    /// <summary>Returns the canonical marker path <c>{RootFolder}/accepted-{hash}.txt</c>.</summary>
    /// <param name="hash">A validated 64-character lowercase hexadecimal hash.</param>
    /// <returns>The full marker file path.</returns>
    /// <exception cref="ArgumentException"><paramref name="hash"/> is not a valid canonical hash.</exception>
    public string MarkerPath(string hash)
    {
        if (!LicenseHash.IsValid(hash))
        {
            throw new ArgumentException("The marker name needs a 64-character lower-case hexadecimal hash.",
                nameof(hash));
        }

        return Path.Combine(RootFolder, string.Create(CultureInfo.InvariantCulture, $"accepted-{hash}.txt"));
    }

    /// <inheritdoc/>
    public bool TryReadMarker(string hash, int maxBytes, out LicenseMarkerReadResult result,
        [NotNullWhen(false)] out string? problem)
    {
        string path = MarkerPath(hash);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxBytes, 1);

        try
        {
            if (_IsReparsePoint(RootFolder))
            {
                result = LicenseMarkerReadResult.NotFound;
                problem = string.Create(
                    CultureInfo.InvariantCulture,
                    $"The consent folder {RootFolder} is a symbolic link and is refused.");
                return false;
            }

            if (_IsReparsePoint(path))
            {
                result = LicenseMarkerReadResult.NotFound;
                problem = string.Create(
                    CultureInfo.InvariantCulture,
                    $"The acceptance marker {path} is a symbolic link and is refused.");
                return false;
            }

            using (FileStream stream = new(path, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete))
            {
                long fileLength = stream.Length;
                if (fileLength > maxBytes)
                {
                    result = LicenseMarkerReadResult.TooLarge;
                    problem = null;
                    return true;
                }

                // Bound allocation to the smaller of the current file length (+ 1 probe byte) and maxBytes (+ 1
                // without overflow).
                int probeLimit = maxBytes >= Array.MaxLength
                    ? Array.MaxLength
                    : maxBytes + 1;
                int bufferSize = (int)Math.Min(probeLimit, fileLength + 1);
                byte[] buffer = new byte[bufferSize];
                int read = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
                if (read > maxBytes || (read == buffer.Length && stream.ReadByte() != -1))
                {
                    result = LicenseMarkerReadResult.TooLarge;
                    problem = null;
                    return true;
                }

                result = LicenseMarkerReadResult.Found(read == buffer.Length
                    ? buffer
                    : buffer[..read]);
                problem = null;
                return true;
            }
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            result = LicenseMarkerReadResult.NotFound;
            problem = null;
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            result = LicenseMarkerReadResult.NotFound;
            problem = string.Create(CultureInfo.InvariantCulture,
                $"The acceptance marker {path} could not be read: {exception.Message}");
            return false;
        }
    }

    /// <inheritdoc/>
    public bool TryWriteMarker(string hash, ReadOnlySpan<byte> content, [NotNullWhen(false)] out string? problem)
    {
        string path = MarkerPath(hash);
        string temp = string.Create(CultureInfo.InvariantCulture, $"{path}.{Guid.NewGuid():N}.tmp");
        try
        {
            if (_IsReparsePoint(RootFolder))
            {
                problem = string.Create(
                    CultureInfo.InvariantCulture,
                    $"The acceptance cannot be saved in {RootFolder}: the folder is a symbolic link.");
                return false;
            }

            _ = Directory.CreateDirectory(RootFolder);
            if (_IsReparsePoint(RootFolder))
            {
                problem = string.Create(
                    CultureInfo.InvariantCulture,
                    $"The acceptance cannot be saved in {RootFolder}: the folder is a symbolic link.");
                return false;
            }

            if (_IsReparsePoint(path))
            {
                problem = string.Create(
                    CultureInfo.InvariantCulture,
                    $"The acceptance cannot be saved in {RootFolder}: the marker path is a symbolic link.");
                return false;
            }

            using (FileStream stream = new(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(content);
                stream.Flush(flushToDisk: true);
            }

            if (!_TryPublishTempFile(temp, path, hash, content, out problem))
            {
                return false;
            }

            problem = null;
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            problem = string.Create(
                CultureInfo.InvariantCulture,
                $"The acceptance cannot be saved in {RootFolder}: {exception.Message}");
            return false;
        }
        finally
        {
            _DeleteQuietly(temp);
        }
    }

    /// <summary>Moves <paramref name="temp"/> into <paramref name="path"/> atomically, tolerating concurrent wins by
    /// another process and replacing damaged regular files without ever following symbolic links.</summary>
    /// <param name="temp">The flushed temporary file path.</param>
    /// <param name="path">The target marker path.</param>
    /// <param name="hash">The canonical hash.</param>
    /// <param name="content">The expected marker payload.</param>
    /// <param name="problem">The problem when publication fails.</param>
    /// <returns><see langword="true"/> when a valid marker exists at <paramref name="path"/> afterwards.</returns>
    private bool _TryPublishTempFile(string temp, string path, string hash, ReadOnlySpan<byte> content,
        [NotNullWhen(false)] out string? problem)
    {
        try
        {
            File.Move(temp, path, overwrite: false);
            problem = null;
            return true;
        }
        catch (IOException) when (File.Exists(path))
        {
            // Another process wrote it first, or a damaged file is in the way.
        }

        string? lastMessage = null;
        for (int attempt = 0; attempt < _MaxReplaceAttempts; attempt++)
        {
            if (_IsReparsePoint(path))
            {
                problem = string.Create(
                    CultureInfo.InvariantCulture,
                    $"The acceptance cannot be saved in {RootFolder}: the marker path is a symbolic link.");
                return false;
            }

            if (TryReadMarker(hash, LicenseConsentGate.MaxMarkerBytes, out LicenseMarkerReadResult existing, out _)
                && existing.Kind == LicenseMarkerReadKind.Found
                && existing.Bytes is not null
                && existing.Bytes.AsSpan().SequenceEqual(content))
            {
                problem = null;
                return true;
            }

            try
            {
                File.Move(temp, path, overwrite: true);
                problem = null;
                return true;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                lastMessage = exception.Message;
                if (attempt + 1 < _MaxReplaceAttempts)
                {
                    // Transient Windows sharing violation during concurrent replace; back off briefly and re-check.
                    Thread.Sleep(10 * (attempt + 1));
                }
            }
        }

        problem = string.Create(
            CultureInfo.InvariantCulture,
            $"The acceptance cannot be saved in {RootFolder}: {lastMessage ?? "the marker file could not be replaced."}");
        return false;
    }

    /// <summary>Returns <see langword="true"/> when <paramref name="path"/> exists as a symbolic link or
    /// junction.</summary>
    /// <param name="path">The filesystem path to inspect without following the leaf link.</param>
    /// <returns><see langword="true"/> when the leaf entry carries <see cref="FileAttributes.ReparsePoint"/>.</returns>
    /// <remarks>
    /// Security: Threat = a symbolic link or junction at the consent root or marker path redirects reads or atomic
    /// replacements outside the intended directory. Mitigation = trim any trailing directory separator so POSIX
    /// <c>lstat</c> inspects the leaf link itself rather than following it, and refuse
    /// <see cref="FileAttributes.ReparsePoint"/> before I/O. Rejected = canonicalizing all ancestors (breaks macOS
    /// <c>/var</c> → <c>/private/var</c> and junctioned user profiles). Residual risk = same-user TOCTOU between the
    /// attribute probe and open/move.
    /// </remarks>
    private static bool _IsReparsePoint(string path)
    {
        try
        {
            // Trim trailing separators so POSIX lstat inspects the link entry itself instead of following it.
            string leaf = Path.TrimEndingDirectorySeparator(path);
            return (File.GetAttributes(leaf) & FileAttributes.ReparsePoint) != 0;
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
        }
    }

    /// <summary>Deletes a leftover temporary file when present; a failure leaves a harmless <c>.tmp</c> file.</summary>
    /// <param name="path">The temporary file path.</param>
    private static void _DeleteQuietly(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _ = exception;
        }
    }
}

#endregion

#region Consent gate

/// <summary>The state of a <see cref="LicenseConsentGate"/>.</summary>
public enum LicenseConsentState : byte
{
    /// <summary>The licenses of this inventory are not accepted yet.</summary>
    Closed,

    /// <summary>Accepted and remembered by the consent store.</summary>
    Accepted,

    /// <summary>Accepted for this run only because persisting the marker failed.</summary>
    AcceptedThisRunOnly,

    /// <summary>The inventory could not be read; nothing can be accepted.</summary>
    Broken,
}

/// <summary>Why a <see cref="LicenseConsentGate.TryAccept"/> call was refused.</summary>
public enum LicenseConsentFailureCode : byte
{
    /// <summary>The supplied hash is not 64 lowercase hexadecimal characters.</summary>
    InvalidHash,

    /// <summary>The gate is broken and cannot be accepted.</summary>
    InventoryBroken,

    /// <summary>The supplied hash does not match the current inventory hash.</summary>
    HashMismatch,
}

/// <summary>Refusal details returned by <see cref="LicenseConsentGate.TryAccept"/>.</summary>
/// <param name="Code">The structured refusal reason.</param>
/// <param name="Message">One English diagnostic sentence.</param>
public sealed record LicenseConsentFailure(LicenseConsentFailureCode Code, string Message);

/// <summary>Success outcome returned by <see cref="LicenseConsentGate.TryAccept"/>.</summary>
/// <param name="Hash">The accepted inventory hash.</param>
/// <param name="State">The gate state after acceptance.</param>
/// <param name="MarkerProblem">Why the marker could not be persisted, or <see langword="null"/>.</param>
/// <param name="OpenedNow"><see langword="true"/> when this call transitioned the gate from
/// <see cref="LicenseConsentState.Closed"/> to an open state.</param>
public sealed record LicenseConsentOutcome(string Hash, LicenseConsentState State, string? MarkerProblem,
    bool OpenedNow);

/// <summary>
/// Standalone consent state machine over a <see cref="LicenseInventory"/> and an <see cref="ILicenseConsentStore"/>.
/// Thread-safe: all store I/O and <see cref="Opened"/> event notifications run outside internal locks.
/// </summary>
public sealed class LicenseConsentGate
{
    /// <summary>The maximum byte count read from a consent marker (exact valid payload is 72 ASCII bytes).</summary>
    public const int MaxMarkerBytes = 128;

    /// <summary>Guards mutable state transitions.</summary>
    private readonly Lock _Lock = new();

    /// <summary>Backing marker store.</summary>
    private readonly ILicenseConsentStore _Store;

    /// <summary>Current gate state.</summary>
    private LicenseConsentState _State;

    /// <summary>Last storage problem while in <see cref="LicenseConsentState.AcceptedThisRunOnly"/>.</summary>
    private string? _MarkerProblem;

    /// <summary>Creates a consent gate for <paramref name="inventory"/> and checks <paramref name="store"/>
    /// once.</summary>
    /// <param name="inventory">The canonical license inventory.</param>
    /// <param name="store">The marker persistence store.</param>
    /// <exception cref="ArgumentNullException"><paramref name="inventory"/> or <paramref name="store"/> is
    /// <see langword="null"/>.</exception>
    public LicenseConsentGate(LicenseInventory inventory, ILicenseConsentStore store)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentNullException.ThrowIfNull(store);

        Inventory = inventory;
        _Store = store;
        Hash = LicenseHash.Compute(inventory.Entries);
        BrokenReason = null;

        if (_Store.TryReadMarker(Hash, MaxMarkerBytes, out LicenseMarkerReadResult read, out string? readProblem))
        {
            if (read.Kind == LicenseMarkerReadKind.Found
                && read.Bytes is not null
                && IsValidMarkerContent(Hash, read.Bytes))
            {
                _State = LicenseConsentState.Accepted;
            }
            else if (read.Kind is LicenseMarkerReadKind.Found or LicenseMarkerReadKind.TooLarge)
            {
                _State = LicenseConsentState.Closed;
                InitialMarkerDamaged = true;
                InitialMarkerWarning = string.Create(
                    CultureInfo.InvariantCulture,
                    $"The acceptance marker in {_Store.StorageLabel} is damaged; the licenses must be accepted again.");
            }
            else
            {
                _State = LicenseConsentState.Closed;
            }
        }
        else
        {
            _State = LicenseConsentState.Closed;
            InitialMarkerWarning = readProblem;
        }
    }

    /// <summary>Creates a broken consent gate whose inventory could not be loaded.</summary>
    /// <param name="brokenReason">Why the inventory is unusable.</param>
    /// <param name="store">The marker store.</param>
    private LicenseConsentGate(string brokenReason, ILicenseConsentStore store)
    {
        Inventory = null;
        _Store = store;
        Hash = null;
        BrokenReason = brokenReason;
        _State = LicenseConsentState.Broken;
    }

    /// <summary>Creates a broken gate that refuses every acceptance attempt.</summary>
    /// <param name="brokenReason">Why the inventory cannot be accepted.</param>
    /// <param name="store">The marker store.</param>
    /// <returns>A gate in <see cref="LicenseConsentState.Broken"/>.</returns>
    public static LicenseConsentGate CreateBroken(string brokenReason, ILicenseConsentStore store)
    {
        ArgumentNullException.ThrowIfNull(brokenReason);
        ArgumentNullException.ThrowIfNull(store);
        if (string.IsNullOrWhiteSpace(brokenReason))
        {
            throw new ArgumentException("A broken reason must not be empty.", nameof(brokenReason));
        }

        return new LicenseConsentGate(brokenReason, store);
    }

    /// <summary>Formats the canonical 72-byte marker content <c>sha256 {hash}\n</c>.</summary>
    /// <param name="hash">A validated 64-character lowercase hexadecimal hash.</param>
    /// <returns>The exact ASCII marker bytes.</returns>
    public static byte[] FormatMarkerContent(string hash)
    {
        if (!LicenseHash.IsValid(hash))
        {
            throw new ArgumentException("A license hash has 64 lowercase hexadecimal characters.", nameof(hash));
        }

        return Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"sha256 {hash}\n"));
    }

    /// <summary>Whether <paramref name="bytes"/> equals the exact canonical marker payload for
    /// <paramref name="hash"/>.</summary>
    /// <param name="hash">A validated 64-character lowercase hexadecimal hash.</param>
    /// <param name="bytes">The candidate marker bytes.</param>
    /// <returns><see langword="true"/> when <paramref name="bytes"/> matches <c>sha256 {hash}\n</c> exactly.</returns>
    public static bool IsValidMarkerContent(string hash, ReadOnlySpan<byte> bytes) =>
        bytes.SequenceEqual(FormatMarkerContent(hash));

    /// <summary>The inventory covered by this gate, or <see langword="null"/> when broken.</summary>
    public LicenseInventory? Inventory { get; }

    /// <summary>The canonical 64-character lowercase hexadecimal hash of <see cref="Inventory"/>, or
    /// <see langword="null"/> when broken.</summary>
    public string? Hash { get; }

    /// <summary>Why the gate is broken, or <see langword="null"/> when healthy.</summary>
    public string? BrokenReason { get; }

    /// <summary>Whether the initial startup check found a damaged or oversized marker for <see cref="Hash"/>.</summary>
    public bool InitialMarkerDamaged { get; }

    /// <summary>Warning text from startup when an existing marker was damaged, oversized, or unreadable (such as a
    /// refused symbolic link); otherwise <see langword="null"/>.</summary>
    public string? InitialMarkerWarning { get; }

    /// <summary>The current gate state.</summary>
    public LicenseConsentState State
    {
        get
        {
            lock (_Lock)
            {
                return _State;
            }
        }
    }

    /// <summary>Whether consent has been granted (<see cref="LicenseConsentState.Accepted"/> or
    /// <see cref="LicenseConsentState.AcceptedThisRunOnly"/>).</summary>
    public bool IsAccepted => State is LicenseConsentState.Accepted or LicenseConsentState.AcceptedThisRunOnly;

    /// <summary>The last storage error when in <see cref="LicenseConsentState.AcceptedThisRunOnly"/>; otherwise
    /// <see langword="null"/>.</summary>
    public string? MarkerProblem
    {
        get
        {
            lock (_Lock)
            {
                return _MarkerProblem;
            }
        }
    }

    /// <summary>Raised at most once when the gate transitions from <see cref="LicenseConsentState.Closed"/> to an open
    /// state. Always invoked outside internal locks.</summary>
    public event EventHandler? Opened;

    /// <summary>Re-checks the marker store outside internal locks and promotes
    /// <see cref="LicenseConsentState.Closed"/> or <see cref="LicenseConsentState.AcceptedThisRunOnly"/> to
    /// <see cref="LicenseConsentState.Accepted"/> if a valid marker is present.</summary>
    /// <returns><see langword="true"/> when the gate transitioned to <see cref="LicenseConsentState.Accepted"/> on this
    /// call.</returns>
    public bool Refresh()
    {
        LicenseConsentState snapshot = State;
        if (snapshot is LicenseConsentState.Broken or LicenseConsentState.Accepted)
        {
            return false;
        }

        string expectedHash = Hash!; // Non-null: non-broken gates always carry a valid hash.
        if (!_Store.TryReadMarker(expectedHash, MaxMarkerBytes, out LicenseMarkerReadResult read, out _))
        {
            return false;
        }

        if (read.Kind != LicenseMarkerReadKind.Found
            || read.Bytes is null
            || !IsValidMarkerContent(expectedHash, read.Bytes))
        {
            return false;
        }

        bool transitioned = false;
        bool openedNow = false;
        lock (_Lock)
        {
            if (_State == LicenseConsentState.Closed)
            {
                _State = LicenseConsentState.Accepted;
                _MarkerProblem = null;
                transitioned = true;
                openedNow = true;
            }
            else if (_State == LicenseConsentState.AcceptedThisRunOnly)
            {
                _State = LicenseConsentState.Accepted;
                _MarkerProblem = null;
                transitioned = true;
            }
        }

        if (openedNow)
        {
            _RaiseOpened();
        }

        return transitioned;
    }

    /// <summary>Attempts to accept the licenses identified by <paramref name="hash"/>.</summary>
    /// <param name="hash">The explicit hash shown to the user.</param>
    /// <param name="outcome">The post-acceptance outcome when this method returns <see langword="true"/>.</param>
    /// <param name="failure">The structured refusal when this method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when consent is granted (or already granted); <see langword="false"/> on invalid
    /// hash, broken inventory, or hash mismatch.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="hash"/> is <see langword="null"/>.</exception>
    public bool TryAccept(string hash, [NotNullWhen(true)] out LicenseConsentOutcome? outcome,
        [NotNullWhen(false)] out LicenseConsentFailure? failure)
    {
        ArgumentNullException.ThrowIfNull(hash);
        if (!LicenseHash.IsValid(hash))
        {
            outcome = null;
            failure = new LicenseConsentFailure(
                LicenseConsentFailureCode.InvalidHash,
                "The hash must be 64 lower-case hexadecimal characters.");
            return false;
        }

        if (BrokenReason is not null)
        {
            outcome = null;
            failure = new LicenseConsentFailure(
                LicenseConsentFailureCode.InventoryBroken,
                string.Create(CultureInfo.InvariantCulture, $"The licenses cannot be accepted: {BrokenReason}"));
            return false;
        }

        string expectedHash = Hash!; // Non-null: BrokenReason is null so this gate is healthy.
        if (!string.Equals(hash, expectedHash, StringComparison.Ordinal))
        {
            outcome = null;
            failure = new LicenseConsentFailure(
                LicenseConsentFailureCode.HashMismatch,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The hash {LicenseHash.Short(hash)} is not the hash of the shown licenses ({LicenseHash.Short(expectedHash)})."));
            return false;
        }

        if (State == LicenseConsentState.Accepted)
        {
            outcome = new LicenseConsentOutcome(expectedHash, LicenseConsentState.Accepted, null, OpenedNow: false);
            failure = null;
            return true;
        }

        // Persist marker outside internal locks so slow or blocking storage never deadlocks concurrent readers.
        bool persisted = _Store.TryWriteMarker(
            expectedHash, FormatMarkerContent(expectedHash), out string? writeProblem);

        LicenseConsentState finalState;
        string? finalProblem;
        bool openedNow = false;
        lock (_Lock)
        {
            if (persisted)
            {
                if (_State == LicenseConsentState.Closed)
                {
                    _State = LicenseConsentState.Accepted;
                    _MarkerProblem = null;
                    openedNow = true;
                }
                else if (_State == LicenseConsentState.AcceptedThisRunOnly)
                {
                    _State = LicenseConsentState.Accepted;
                    _MarkerProblem = null;
                }
            }
            else if (_State == LicenseConsentState.Closed)
            {
                _State = LicenseConsentState.AcceptedThisRunOnly;
                _MarkerProblem = writeProblem;
                openedNow = true;
            }
            else if (_State == LicenseConsentState.AcceptedThisRunOnly)
            {
                _MarkerProblem = writeProblem;
            }

            finalState = _State;
            finalProblem = _MarkerProblem;
        }

        if (openedNow)
        {
            _RaiseOpened();
        }

        outcome = new LicenseConsentOutcome(expectedHash, finalState, finalProblem, openedNow);
        failure = null;
        return true;
    }

    /// <summary>Notifies every <see cref="Opened"/> subscriber outside internal locks, isolating per-observer
    /// exceptions so committed consent transitions never skip remaining listeners or abort the caller.</summary>
    private void _RaiseOpened()
    {
        EventHandler? handlers = Opened;
        if (handlers is null)
        {
            return;
        }

        foreach (EventHandler listener in Delegate.EnumerateInvocationList(handlers))
        {
            try
            {
                listener(this, EventArgs.Empty);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // Diagnostic channel: keep the committed state intact while reporting the observer failure.
                Trace.TraceError("License consent observer failed ({0}).", ex.GetType().Name);
            }
        }
    }
}

#endregion
