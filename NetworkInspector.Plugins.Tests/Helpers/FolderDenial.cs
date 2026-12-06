// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>
/// Makes a folder unreadable for the current user until disposed, without administrator rights: on Windows a deny rule
/// for
/// listing the folder (the owner keeps the right to change the rules, so the rule can be removed again); elsewhere the
/// Unix mode
/// none. Not thread-safe; one per folder.
/// </summary>
internal sealed class FolderDenial : IDisposable
{
    /// <summary>The folder.</summary>
    private readonly string _Folder;

    /// <summary>The Unix mode to restore; unused on Windows.</summary>
    private readonly UnixFileMode _Mode;

    /// <summary>Creates the denial.</summary>
    /// <param name="folder">The folder.</param>
    /// <param name="mode">The Unix mode to restore.</param>
    private FolderDenial(string folder, UnixFileMode mode)
    {
        _Folder = folder;
        _Mode = mode;
    }

    /// <summary>Denies listing the folder.</summary>
    /// <param name="folder">An existing folder.</param>
    /// <returns>The denial; disposing it restores access.</returns>
    internal static FolderDenial Deny(string folder)
    {
        if (OperatingSystem.IsWindows())
        {
            DirectoryInfo info = new(folder);
            System.Security.AccessControl.DirectorySecurity security = info.GetAccessControl();
            security.AddAccessRule(_Rule());
            info.SetAccessControl(security);
            return new FolderDenial(folder, default);
        }

        UnixFileMode mode = File.GetUnixFileMode(folder);
        File.SetUnixFileMode(folder, UnixFileMode.None);
        return new FolderDenial(folder, mode);
    }

    /// <summary>The Windows deny rule of the current user for listing a folder.</summary>
    /// <returns>The rule.</returns>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static System.Security.AccessControl.FileSystemAccessRule _Rule() =>
        new(Expect.NotNull(System.Security.Principal.WindowsIdentity.GetCurrent().User), System.Security.AccessControl
            .FileSystemRights.ListDirectory,
            System.Security.AccessControl.AccessControlType.Deny);

    /// <summary>Restores access.</summary>
    public void Dispose()
    {
        if (OperatingSystem.IsWindows())
        {
            DirectoryInfo info = new(_Folder);
            System.Security.AccessControl.DirectorySecurity security = info.GetAccessControl();
            _ = security.RemoveAccessRule(_Rule());
            info.SetAccessControl(security);
            return;
        }

        File.SetUnixFileMode(_Folder, _Mode);
    }
}
