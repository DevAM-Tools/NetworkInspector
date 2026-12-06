// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Helpers;

/// <summary>Checks that a file is readable by the current user only. Stateless.</summary>
internal static class FilePermissions
{
    /// <summary>Unix: no group or other bit. Windows: no allow rule for an identity other than the current
    /// user.</summary>
    /// <param name="path">The file.</param>
    /// <returns><see langword="true"/> when only the current user may read it.</returns>
    public static bool IsUserOnly(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            UnixFileMode mode = File.GetUnixFileMode(path);
            return (mode & (UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute | UnixFileMode
                .OtherRead
                | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute)) == 0;
        }

        System.Security.AccessControl.FileSecurity security = new FileInfo(path).GetAccessControl();
        System.Security.Principal.SecurityIdentifier user = System.Security.Principal.WindowsIdentity.GetCurrent()
            .User!;
        foreach (System.Security.AccessControl.FileSystemAccessRule rule in security.GetAccessRules(true, true,
            typeof(System.Security.Principal.SecurityIdentifier)))
        {
            if (rule.AccessControlType == System.Security.AccessControl.AccessControlType.Allow && !rule
                .IdentityReference.Equals(user))
            {
                return false;
            }
        }

        return true;
    }
}
