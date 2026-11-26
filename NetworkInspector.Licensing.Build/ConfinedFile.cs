// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information.

namespace NetworkInspector.Licensing.Build;

/// <summary>Checks the location of the already open file before the collector reads any bytes from it.</summary>
internal static partial class ConfinedFile
{
    internal static bool IsInside(FileStream file, string folder)
    {
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;
        SafeFileHandle handle = file.SafeFileHandle;
        string? resolved;
        if (OperatingSystem.IsWindows())
        {
            char[] buffer = new char[32768];
            uint length = GetFinalPathNameByHandle(handle, buffer, (uint)buffer.Length, 0);
            if (length == 0 || length >= buffer.Length)
            {
                return false;
            }

            string path = new(buffer, 0, (int)length);
            resolved = path.StartsWith(@"\\?\UNC\", StringComparison.Ordinal) ? @"\\" + path[8..] : Path.GetFullPath(path[4..]);
        }
        else if (OperatingSystem.IsLinux())
        {
            string fd = handle.DangerousGetHandle().ToString(CultureInfo.InvariantCulture);
            resolved = File.ResolveLinkTarget("/proc/self/fd/" + fd, returnFinalTarget: false)?.FullName;
        }
        else if (OperatingSystem.IsMacOS())
        {
            // Darwin F_GETPATH returns the open descriptor's absolute UTF-8 path (MAXPATHLEN).
            byte[] buffer = new byte[1024];
            // On Darwin arm64 the variadic argument of fcntl is stack-passed. The six unused slots fill x2 through x7.
            int result = RuntimeInformation.ProcessArchitecture == Architecture.Arm64
                ? GetDescriptorPathArm64(handle, 50, 0, 0, 0, 0, 0, 0, buffer)
                : GetDescriptorPath(handle, 50, buffer);
            int end = Array.IndexOf(buffer, (byte)0);
            resolved = result == 0 && end > 0 ? Encoding.UTF8.GetString(buffer, 0, end) : null;
        }
        else
        {
            return false;
        }

        return resolved is not null && resolved.StartsWith(root, StringComparison.Ordinal);
    }

    [LibraryImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint GetFinalPathNameByHandle(SafeFileHandle file, [Out] char[] path, uint length, uint flags);

    [LibraryImport("libc", EntryPoint = "fcntl")]
    private static partial int GetDescriptorPathArm64(SafeFileHandle file, int command, nint x2, nint x3, nint x4, nint x5, nint x6, nint x7,
        [Out] byte[] path);

    [LibraryImport("libc", EntryPoint = "fcntl")]
    private static partial int GetDescriptorPath(SafeFileHandle file, int command, [Out] byte[] path);
}
