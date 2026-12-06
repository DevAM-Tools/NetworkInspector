// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Access;

/// <summary>Creates files that only the current operating system user may read: the attach records.</summary>
/// <remarks>
/// Security: the record names a running process of the user; another account of the machine should not read it.
/// Mitigation: the
/// file is created user-only from its first byte (Unix mode 600 through UnixCreateMode; Windows: a protected access
/// list with
/// one rule for the current user's SID through FileSystemAclExtensions.Create), then moved over the old file. Rejected:
/// create,
/// then tighten (a window in which the file is readable). Residual risk: an administrator or root can still read it.
/// Thread safety: stateless; each call writes its own temporary file.
/// </remarks>
internal static class UserOnlyFile
{
    /// <summary>Writes <paramref name="content"/> to <paramref name="path"/> through a user-only temporary file and a
    /// move.</summary>
    /// <param name="path">The target file; its folder is created.</param>
    /// <param name="content">UTF-8 content; short (one JSON record).</param>
    /// <param name="problem">The operating system's reason when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the file holds the content.</returns>
    public static bool TryWrite(string path, ReadOnlySpan<byte> content, [NotNullWhen(false)] out string? problem)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        string temporary = Invariant($"{path}.{Guid.NewGuid():N}.tmp");
        try
        {
            _ = Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(
                path))!); // Non-null: a full file path has a folder.
            using (FileStream stream = _CreateUserOnly(temporary))
            {
                stream.Write(content);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporary, path, overwrite: true);
            problem = null;
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            problem = _Cleanup(temporary, exception.Message);
            return false;
        }
    }

    /// <summary>Creates a new file that only the current user can open.</summary>
    /// <param name="path">The new file.</param>
    /// <returns>The open stream.</returns>
    private static FileStream _CreateUserOnly(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            return new FileStream(path, new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.Write,
                Share = FileShare.None,
                UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
            });
        }

        // Windows: a protected list without inherited rules and one rule for the user, applied at creation.
        FileSecurity security = new();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        SecurityIdentifier user = WindowsIdentity.GetCurrent()
            .User!; // Invariant: a Windows process token always has a user SID.
        security.AddAccessRule(new FileSystemAccessRule(user, FileSystemRights.FullControl, AccessControlType.Allow));
        return FileSystemAclExtensions.Create(new FileInfo(path), FileMode.CreateNew, FileSystemRights.Write
            | FileSystemRights.ReadData,
            FileShare.None, 4096, FileOptions.None, security);
    }

    /// <summary>Deletes the temporary file after a failure; a failing delete is reported with the first
    /// reason.</summary>
    /// <param name="temporary">The temporary file.</param>
    /// <param name="reason">The reason of the failed write.</param>
    /// <returns>The sentence of both reasons, or the first.</returns>
    private static string _Cleanup(string temporary, string reason)
    {
        try
        {
            File.Delete(temporary);
            return reason;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Invariant($"{reason} The temporary file {temporary} could not be deleted either: {exception.Message}");
        }
    }
}
