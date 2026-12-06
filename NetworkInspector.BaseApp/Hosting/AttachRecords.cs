// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Hosting;

/// <summary>One running instance as its record describes it.</summary>
/// <param name="ProcessId">The process id.</param>
/// <param name="ProcessStart">The process start time (UTC), which tells a reused process id apart.</param>
/// <param name="Address">The loopback root address of its host.</param>
/// <param name="SettingsFolder">The full path of its settings folder.</param>
internal sealed record AttachRecord(int ProcessId, DateTimeOffset ProcessStart, Uri Address, string SettingsFolder);

/// <summary>Writes, finds, and removes the records by which command-line calls find a running instance of the
/// application.</summary>
/// <remarks>
/// Records live in {default settings folder}/{ApplicationIdentity.AttachFolderName}/{pid}-{port}.json (the folder is
/// "run"), below the identity's default folder whatever settings folder the instance uses, so one place lists every
/// instance; each record names its settings folder. Profiles live only under <c>profiles</c>, so the attach folder
/// never lists as a profile.
/// Security: a record holds no secret: no access token, no key, no session id (the token exists only in memory and is
/// never on
/// disk). It lists a process id, a loopback address, a start time, the application name, and the settings folder, which
/// tells a
/// local reader only that the application runs. It is created with user-only permissions (UserOnlyFile) as defence in
/// depth, so
/// another account on the machine does not see the process. Rejected: an attach key in the record (a secret on disk
/// would let any
/// process of the user pass the access check without the token) and trusting the record as proof (it identifies an
/// instance, it
/// authenticates nothing). Residual risk: a process of the same user can read the record and then needs the token like
/// any client.
/// Thread safety: written once at start and deleted once at shutdown by the session; read by other processes only.
/// </remarks>
internal static class AttachRecords
{
    /// <summary>The most record files one search reads (internal tuning: a user runs few instances).</summary>
    private const int _MaxFiles = 4_096;

    /// <summary>The largest record file that is read (format fact: a record is under 1 KiB).</summary>
    private const int _MaxRecordBytes = 4_096;

    /// <summary>The record format this version writes and reads.</summary>
    private const int _FormatVersion = 1;

    /// <summary>Strict reading: an unknown member (an old <c>attachKey</c>) makes the record damaged.</summary>
    private static readonly JsonSerializerOptions _Options = _CreateOptions();

    /// <summary>The folder of the records of an application.</summary>
    /// <param name="identity">The application.</param>
    /// <returns>The folder path.</returns>
    public static string Folder(ApplicationIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        return Path.Combine(identity.DefaultSettingsFolder(), ApplicationIdentity.AttachFolderName);
    }

    /// <summary>Writes this process's record; a failure is a Warning of the caller, the instance runs on without
    /// attach.</summary>
    /// <param name="identity">The application.</param>
    /// <param name="address">The root address of the host.</param>
    /// <param name="settingsFolder">The settings folder of the instance.</param>
    /// <param name="path">The record file when written.</param>
    /// <param name="problem">The reason when not written.</param>
    /// <param name="attachFolder">Optional override folder for tests; null uses <see cref="Folder"/>.</param>
    /// <returns><see langword="true"/> when the record exists.</returns>
    public static bool TryWrite(ApplicationIdentity identity, Uri address, string settingsFolder, [NotNullWhen(
        true)] out string? path,
        [NotNullWhen(false)] out string? problem,
        string? attachFolder = null)
    {
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(address);
        using Process self = Process.GetCurrentProcess();
        RecordJson record = new(_FormatVersion, identity.Name, Environment.ProcessId,
            new DateTimeOffset(self.StartTime.ToUniversalTime(), TimeSpan.Zero), address.AbsoluteUri, Path.GetFullPath(
                settingsFolder));
        // Process id and port: in-process tests run several hosts in one process, each with its own record.
        string file = Path.Combine(
            attachFolder ?? Folder(identity),
            Invariant($"{Environment.ProcessId}-{address.Port}.json"));
        if (!UserOnlyFile.TryWrite(file, JsonSerializer.SerializeToUtf8Bytes(record, _Options), out problem))
        {
            path = null;
            return false;
        }

        path = file;
        return true;
    }

    /// <summary>Deletes a record this process wrote; a failure is ignored on purpose (the next search deletes a record
    /// of an
    /// ended process).</summary>
    /// <param name="path">The record file.</param>
    public static void Delete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Left behind: FindLive of the next call sees an ended process and deletes it.
        }
    }

    /// <summary>Finds the live instances that use <paramref name="settingsFolder"/>; deletes records of ended processes
    /// and damaged records.</summary>
    /// <param name="identity">The application.</param>
    /// <param name="settingsFolder">The settings folder of the call.</param>
    /// <param name="attachFolder">Optional override folder for tests; null uses <see cref="Folder"/>.</param>
    /// <returns>The live instances of that folder.</returns>
    public static IReadOnlyList<AttachRecord> FindLive(
        ApplicationIdentity identity,
        string settingsFolder,
        string? attachFolder = null)
    {
        ArgumentNullException.ThrowIfNull(identity);
        string folder = attachFolder ?? Folder(identity);
        if (!Directory.Exists(folder))
        {
            return [];
        }

        string wanted = Path.GetFullPath(settingsFolder);
        StringComparison comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        List<AttachRecord> live = [];
        foreach (string file in Directory.EnumerateFiles(folder, "*.json").Take(_MaxFiles))
        {
            if (_TryRead(file, identity, out AttachRecord? record) is false)
            {
                Delete(file);
                continue;
            }

            if (record is not null && string.Equals(_Trim(record.SettingsFolder), _Trim(wanted), comparison))
            {
                live.Add(record);
            }
        }

        return live;
    }

    /// <summary>Reads one record: false for a damaged record or an ended process (to delete), null record for another
    /// application.</summary>
    /// <param name="file">The file.</param>
    /// <param name="identity">The application.</param>
    /// <param name="record">The live record of this application, or null.</param>
    /// <returns>False when the file should be deleted.</returns>
    private static bool _TryRead(string file, ApplicationIdentity identity, out AttachRecord? record)
    {
        record = null;
        RecordJson? json;
        try
        {
            using FileStream stream = new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
                4_096);
            if (stream.Length > _MaxRecordBytes)
            {
                return false;
            }

            json = JsonSerializer.Deserialize<RecordJson>(stream, _Options);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Being written or deleted right now: skipped this time, not deleted.
            return true;
        }
        catch (JsonException)
        {
            return false;
        }

        if (json is null || json.FormatVersion != _FormatVersion || !Uri.TryCreate(json.Address, UriKind.Absolute,
            out Uri? address)
            || !address.IsLoopback)
        {
            return false;
        }

        if (!string.Equals(json.Application, identity.Name, StringComparison.Ordinal))
        {
            return true;
        }

        if (!_IsAlive(json.Pid, json.ProcessStart))
        {
            return false;
        }

        record = new AttachRecord(json.Pid, json.ProcessStart, address, json.SettingsFolder);
        return true;
    }

    /// <summary>Whether a process with the id runs and started at the recorded time (within one millisecond).</summary>
    /// <param name="pid">The process id.</param>
    /// <param name="start">The recorded start.</param>
    /// <returns><see langword="true"/> for the same live process.</returns>
    private static bool _IsAlive(int pid, DateTimeOffset start)
    {
        try
        {
            using Process process = Process.GetProcessById(pid);
            DateTimeOffset actual = new(process.StartTime.ToUniversalTime(), TimeSpan.Zero);
            return Math.Abs((actual - start).TotalMilliseconds) <= 1;
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or System
            .ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    /// <summary>A folder path without trailing separators, for the comparison.</summary>
    /// <param name="path">The path.</param>
    /// <returns>The trimmed path.</returns>
    private static string _Trim(string path) => Path.TrimEndingDirectorySeparator(path);

    /// <summary>The strict options of the record format.</summary>
    /// <returns>Read-only options.</returns>
    private static JsonSerializerOptions _CreateOptions()
    {
        JsonSerializerOptions options = new(JsonSerializerDefaults.Web)
        {
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            RespectRequiredConstructorParameters = true,
        };
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }

    /// <summary>The JSON form of a record. Sync: the written members are the format (formatVersion 1).</summary>
    /// <param name="FormatVersion">The format version.</param>
    /// <param name="Application">The application name.</param>
    /// <param name="Pid">The process id.</param>
    /// <param name="ProcessStart">The process start (UTC, milliseconds).</param>
    /// <param name="Address">The loopback root address.</param>
    /// <param name="SettingsFolder">The full settings folder path.</param>
    private sealed record RecordJson(int FormatVersion, string Application, int Pid, DateTimeOffset ProcessStart,
        string Address, string SettingsFolder);
}
