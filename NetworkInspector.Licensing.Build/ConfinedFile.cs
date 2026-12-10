// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing.Build;

/// <summary>Checks the location of the already open file before the collector reads any bytes from it.</summary>
internal static partial class ConfinedFile
{
    /// <summary>Windows share flags permitting metadata query on an existing directory.</summary>
    private const uint _FileShareAll = 0x00000001 | 0x00000002 | 0x00000004;

    /// <summary>Windows <c>OPEN_EXISTING</c> creation disposition.</summary>
    private const uint _OpenExisting = 3;

    /// <summary>Windows <c>FILE_FLAG_BACKUP_SEMANTICS</c> required to open a directory handle.</summary>
    private const uint _FileFlagBackupSemantics = 0x02000000;

    /// <summary>
    /// Answers whether the file behind the open <paramref name="file"/> handle lies below <paramref name="folder"/>,
    /// judged by the canonical OS paths of both the directory and the open file handle (links and junctions resolved).
    /// </summary>
    /// <param name="file">The open file; its handle is asked for its final path.</param>
    /// <param name="folder">The permitted folder, absolute or relative to the working directory, in any letter
    /// case.</param>
    /// <returns><see langword="true"/> when the final file path starts with the canonical folder path;
    /// <see langword="false"/> when it does not, when the OS cannot report either path, or on an OS other than Windows,
    /// Linux, and macOS.</returns>
    /// <remarks>
    /// Security: Threat = a license text path in a package or overrides file escapes its folder through a link or
    /// junction so the build embeds an arbitrary file. Mitigation = resolve both the permitted root folder and the
    /// already open file handle through OS path canonicalization before prefix comparison. Resolving the folder too
    /// ensures symlinked OS roots (such as macOS <c>/var</c> → <c>/private/var</c> or a junctioned package cache) do
    /// not cause false rejections while symlinked leaves that escape the root are always refused.
    /// </remarks>
    /// <seealso cref="AssetsGraph.PathComparison"/>
    internal static bool IsInside(FileStream file, string folder)
    {
        string? resolvedFolder = _ResolveDirectory(folder);
        if (resolvedFolder is null)
        {
            return false;
        }

        string root = Path.TrimEndingDirectorySeparator(resolvedFolder) + Path.DirectorySeparatorChar;
        string? resolvedFile = _ResolveFileHandle(file.SafeFileHandle);
        return resolvedFile is not null && resolvedFile.StartsWith(root, AssetsGraph.PathComparison);
    }

    /// <summary>Resolves the canonical OS path of an existing directory, following ancestor and leaf links.</summary>
    /// <param name="folder">The directory path.</param>
    /// <returns>The canonical path, or <see langword="null"/> when resolution fails.</returns>
    private static string? _ResolveDirectory(string folder)
    {
        string full = Path.GetFullPath(folder);
        if (OperatingSystem.IsWindows())
        {
            using SafeFileHandle handle = _CreateFile(
                full,
                0,
                _FileShareAll,
                IntPtr.Zero,
                _OpenExisting,
                _FileFlagBackupSemantics,
                IntPtr.Zero);
            return handle.IsInvalid
                ? null
                : _GetWindowsFinalPath(handle);
        }

        if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
        {
            IntPtr pointer = _RealPath(full, IntPtr.Zero);
            if (pointer == IntPtr.Zero)
            {
                return null;
            }

            try
            {
                return Marshal.PtrToStringUTF8(pointer);
            }
            finally
            {
                _Free(pointer);
            }
        }

        return null;
    }

    /// <summary>Resolves the canonical OS path of an open file handle.</summary>
    /// <param name="handle">The open file handle.</param>
    /// <returns>The canonical path, or <see langword="null"/> on failure or unsupported OS.</returns>
    private static string? _ResolveFileHandle(SafeFileHandle handle)
    {
        if (OperatingSystem.IsWindows())
        {
            return _GetWindowsFinalPath(handle);
        }

        if (OperatingSystem.IsLinux())
        {
            string fd = handle.DangerousGetHandle().ToString(CultureInfo.InvariantCulture);
            return File.ResolveLinkTarget("/proc/self/fd/" + fd, returnFinalTarget: false)?.FullName;
        }

        if (OperatingSystem.IsMacOS())
        {
            // Darwin F_GETPATH returns the open descriptor's absolute UTF-8 path (MAXPATHLEN).
            byte[] buffer = new byte[1024];

            // On Darwin arm64 the variadic argument of fcntl is stack-passed. The six unused slots fill x2 through x7.
            int result = RuntimeInformation.ProcessArchitecture == Architecture.Arm64
                ? _GetDescriptorPathArm64(handle, 50, 0, 0, 0, 0, 0, 0, buffer)
                : _GetDescriptorPath(handle, 50, buffer);
            int end = Array.IndexOf(buffer, (byte)0);
            return result == 0 && end > 0
                ? Encoding.UTF8.GetString(buffer, 0, end)
                : null;
        }

        return null;
    }

    /// <summary>Queries <c>GetFinalPathNameByHandleW</c> and strips the Win32 extended-length prefix.</summary>
    /// <param name="handle">An open Windows file or directory handle.</param>
    /// <returns>The normalized Win32 path, or <see langword="null"/> if the OS returned an unexpected prefix or
    /// error.</returns>
    private static string? _GetWindowsFinalPath(SafeFileHandle handle)
    {
        char[] buffer = new char[32768];
        uint length = _GetFinalPathNameByHandle(handle, buffer, (uint)buffer.Length, 0);
        if (length == 0 || length >= buffer.Length)
        {
            return null;
        }

        string path = new(buffer, 0, (int)length);
        if (path.StartsWith(@"\\?\UNC\", StringComparison.Ordinal))
        {
            return @"\\" + path[8..];
        }

        return path.StartsWith(@"\\?\", StringComparison.Ordinal)
            ? Path.GetFullPath(path[4..])
            : null;
    }

    /// <summary>Opens a Windows directory handle with metadata-query access to resolve its canonical path.</summary>
    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", StringMarshalling = StringMarshalling.Utf16,
        SetLastError = true)]
    private static partial SafeFileHandle _CreateFile(string fileName, uint desiredAccess, uint shareMode,
        IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

    /// <summary>Queries the canonical Win32 extended-length path of an open file or directory handle.</summary>
    [LibraryImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW",
        StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint _GetFinalPathNameByHandle(SafeFileHandle file, [Out] char[] path, uint length,
        uint flags);

    /// <summary>Resolves all symbolic links and relative segments of a POSIX path via <c>libc realpath</c>.</summary>
    [LibraryImport("libc", EntryPoint = "realpath", StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr _RealPath(string path, IntPtr resolvedPath);

    /// <summary>Frees a heap buffer allocated by <c>libc realpath</c>.</summary>
    [LibraryImport("libc", EntryPoint = "free")]
    private static partial void _Free(IntPtr pointer);

    /// <summary>Queries the canonical path of an open file descriptor via Darwin arm64
    /// <c>fcntl(F_GETPATH)</c>.</summary>
    [LibraryImport("libc", EntryPoint = "fcntl")]
    private static partial int _GetDescriptorPathArm64(SafeFileHandle file, int command, nint x2, nint x3, nint x4,
        nint x5, nint x6, nint x7, [Out] byte[] path);

    /// <summary>Queries the canonical path of an open file descriptor via Darwin x64
    /// <c>fcntl(F_GETPATH)</c>.</summary>
    [LibraryImport("libc", EntryPoint = "fcntl")]
    private static partial int _GetDescriptorPath(SafeFileHandle file, int command, [Out] byte[] path);
}
