// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Live.Native;

/// <summary>
/// Resolves and loads host <c>Npcap</c> (Windows) or <c>libpcap</c> (Linux and macOS) exclusively from trusted
/// operating-system directories without ever probing the current working directory. Stateless; thread-safe.
/// </summary>
/// <remarks>
/// Security: on Windows, probing the current working directory would allow DLL planting when opening a directory
/// containing a hostile <c>wpcap.dll</c>. This loader resolves only <c>%SystemRoot%\System32\Npcap\wpcap.dll</c> and
/// <see cref="DllImportSearchPath.System32"/>.
/// </remarks>
/// <seealso cref="LibPcapNative"/>
internal static class LibPcapLoader
{
    #region Candidate paths

    /// <summary>Name of the Windows capture library installed by Npcap.</summary>
    internal const string WindowsLibraryName = "wpcap.dll";

    /// <summary>Win32 <c>LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR</c> flag (<c>0x00000100</c>). Format fact.</summary>
    internal const uint LoadLibrarySearchDllLoadDir = 0x0000_0100u;

    /// <summary>Win32 <c>LOAD_LIBRARY_SEARCH_SYSTEM32</c> flag (<c>0x00000800</c>). Format fact.</summary>
    internal const uint LoadLibrarySearchSystem32 = 0x0000_0800u;

    /// <summary>Win32 flags used for <c>&lt;System32&gt;\Npcap\wpcap.dll</c> so <c>Packet.dll</c> resolves from
    /// <c>Npcap\</c> or <c>System32</c> only (never CWD or <c>PATH</c>).</summary>
    internal const uint WindowsNpcapLoadFlags = LoadLibrarySearchDllLoadDir | LoadLibrarySearchSystem32;

    /// <summary>Win32 flags used for <c>System32\wpcap.dll</c> (System32 only, never CWD).</summary>
    internal const uint WindowsSystem32LoadFlags = LoadLibrarySearchSystem32;

    /// <summary>Loads a Windows DLL using explicit trusted-directory search flags without probing CWD or
    /// <c>PATH</c>.</summary>
    /// <param name="lpLibFileName">Absolute path or System32 library name.</param>
    /// <param name="hFile">Reserved; must be <c>0</c>.</param>
    /// <param name="dwFlags">Trusted <c>LOAD_LIBRARY_SEARCH_*</c> flags.</param>
    /// <returns>Loaded module handle, or <c>0</c> on failure.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("kernel32.dll", EntryPoint = "LoadLibraryExW", CharSet = CharSet.Unicode, SetLastError = true,
        ExactSpelling = true)]
    private static extern nint _LoadLibraryExW(string lpLibFileName, nint hFile, uint dwFlags);

    /// <summary>Trusted Linux shared-library sonames probed via OS dynamic-linker paths.</summary>
    private static readonly string[] _LinuxCandidates = ["libpcap.so.1", "libpcap.so.0.8", "libpcap.so"];

    /// <summary>Trusted macOS dylib paths probed in priority order.</summary>
    private static readonly string[] _MacOsCandidates = ["/usr/lib/libpcap.A.dylib", "libpcap.A.dylib", "libpcap.dylib"];

    /// <summary>Computes the full trusted Windows Npcap DLL path below <paramref name="system32Directory"/>.</summary>
    /// <param name="system32Directory">Absolute Windows <c>System32</c> folder (from
    /// <see cref="Environment.SpecialFolder.System"/>).</param>
    /// <returns>The normalized path <c>&lt;System32&gt;\Npcap\wpcap.dll</c>.</returns>
    /// <exception cref="ArgumentException"><paramref name="system32Directory"/> is null or whitespace.</exception>
    internal static string GetWindowsNpcapDllPath(string system32Directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(system32Directory);
        return Path.Combine(system32Directory, "Npcap", WindowsLibraryName);
    }

    /// <summary>Returns the ordered Windows trusted probe specification for unit-test verification.</summary>
    /// <param name="system32Directory">Absolute Windows <c>System32</c> folder.</param>
    /// <returns>Ordered candidate entries (<c>PathOrName</c>, <c>SearchPath</c>) excluding the working
    /// directory.</returns>
    internal static IReadOnlyList<(string PathOrName, DllImportSearchPath? SearchPath)> GetWindowsProbeOrder(
        string system32Directory)
    {
        string npcapPath = GetWindowsNpcapDllPath(system32Directory);
        return
        [
            (npcapPath, null),
            (WindowsLibraryName, DllImportSearchPath.System32),
        ];
    }

    /// <summary>Returns the Win32 <c>LoadLibraryExW</c> search flags for a Windows probe entry.</summary>
    /// <param name="searchPath">Entry search path from <see cref="GetWindowsProbeOrder"/>.</param>
    /// <returns><see cref="WindowsNpcapLoadFlags"/> for the full Npcap path, or
    /// <see cref="WindowsSystem32LoadFlags"/> for the System32 fallback.</returns>
    internal static uint GetWindowsLoadFlags(DllImportSearchPath? searchPath) =>
        searchPath.HasValue
            ? WindowsSystem32LoadFlags
            : WindowsNpcapLoadFlags;

    /// <summary>Attempts to load the host capture library strictly from trusted OS locations.</summary>
    /// <param name="handle">Loaded native library handle when returning <see langword="true"/>.</param>
    /// <param name="unavailableReason">Actionable OS-specific installation hint when returning
    /// <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when a native library handle was loaded; <see langword="false"/>
    /// otherwise.</returns>
    internal static bool TryLoad(out nint handle, [NotNullWhen(false)] out string? unavailableReason)
    {
        handle = 0;

        // Security: Threat = DLL planting (CWE-427) via untrusted wpcap.dll or Packet.dll in the current working
        // directory or PATH, and File.Exists TOCTOU probes.
        // Mitigation = on Windows call LoadLibraryExW directly with LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR |
        // LOAD_LIBRARY_SEARCH_SYSTEM32 for <System32>\Npcap\wpcap.dll and LOAD_LIBRARY_SEARCH_SYSTEM32 for wpcap.dll;
        // on Linux/macOS probe only OS system library paths. Rejected alternative = 2-arg NativeLibrary.TryLoad (falls
        // back to CWD/PATH for Packet.dll). Residual risk = a local administrator modifying System32.
        if (OperatingSystem.IsWindows())
        {
            string system32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
            if (!string.IsNullOrWhiteSpace(system32))
            {
                foreach ((string pathOrName, DllImportSearchPath? searchPath) in GetWindowsProbeOrder(system32))
                {
                    uint flags = GetWindowsLoadFlags(searchPath);
                    handle = _LoadLibraryExW(pathOrName, 0, flags);
                    if (handle != 0)
                    {
                        unavailableReason = null;
                        return true;
                    }
                }
            }

            handle = 0;
            unavailableReason =
                "Npcap (wpcap.dll) was not found in System32\\Npcap or System32. Install Npcap from https://npcap.com/ to enable live capture on Windows.";
            return false;
        }

        if (OperatingSystem.IsMacOS())
        {
            foreach (string candidate in _MacOsCandidates)
            {
                if (NativeLibrary.TryLoad(candidate, typeof(LibPcapLoader).Assembly, DllImportSearchPath
                    .SafeDirectories, out handle))
                {
                    unavailableReason = null;
                    return true;
                }
            }

            handle = 0;
            unavailableReason =
                "libpcap (/usr/lib/libpcap.A.dylib) could not be loaded on macOS. Ensure system libpcap is available and /dev/bpf* permissions are configured.";
            return false;
        }

        foreach (string candidate in _LinuxCandidates)
        {
            if (NativeLibrary.TryLoad(candidate, typeof(LibPcapLoader).Assembly, DllImportSearchPath.SafeDirectories,
                out handle))
            {
                unavailableReason = null;
                return true;
            }
        }

        handle = 0;
        unavailableReason =
            "libpcap (libpcap.so.1 / libpcap.so.0.8) was not found. Install libpcap (for example 'sudo apt-get install libpcap0.8' or 'sudo dnf install libpcap') and grant cap_net_raw,cap_net_admin=eip to enable non-root live capture on Linux.";
        return false;
    }

    #endregion
}
