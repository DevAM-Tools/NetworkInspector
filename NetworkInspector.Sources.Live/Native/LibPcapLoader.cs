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

    /// <summary>Attempts to load the host capture library strictly from trusted OS locations.</summary>
    /// <param name="handle">Loaded native library handle when returning <see langword="true"/>.</param>
    /// <param name="unavailableReason">Actionable OS-specific installation hint when returning
    /// <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when a native library handle was loaded; <see langword="false"/>
    /// otherwise.</returns>
    internal static bool TryLoad(out nint handle, [NotNullWhen(false)] out string? unavailableReason)
    {
        handle = 0;

        // Security: Threat = DLL planting (CWE-427) via untrusted wpcap.dll / libpcap.so in the current working
        // directory.
        // Mitigation = on Windows probe only <System32>\Npcap\wpcap.dll (absolute path) and wpcap.dll with
        // DllImportSearchPath.System32; on Linux/macOS probe only OS system library paths. Rejected alternative = plain
        // DllImport("wpcap") (searches application/CWD folders). Residual risk = a local administrator modifying
        // System32.
        if (OperatingSystem.IsWindows())
        {
            string system32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
            if (!string.IsNullOrWhiteSpace(system32))
            {
                foreach ((string pathOrName, DllImportSearchPath? searchPath) in GetWindowsProbeOrder(system32))
                {
                    bool loaded = searchPath.HasValue
                        ? NativeLibrary.TryLoad(pathOrName, typeof(LibPcapLoader).Assembly, searchPath.Value,
                            out handle)
                        : File.Exists(pathOrName) && NativeLibrary.TryLoad(pathOrName, out handle);
                    if (loaded)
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
