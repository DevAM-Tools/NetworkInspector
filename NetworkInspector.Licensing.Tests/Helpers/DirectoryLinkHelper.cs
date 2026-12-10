// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing.Tests.Helpers;

/// <summary>Creates directory junctions (Windows) or directory symbolic links (Unix) with a bounded helper
/// timeout.</summary>
internal static class DirectoryLinkHelper
{
    /// <summary>Maximum time to wait for the Windows <c>mklink /J</c> helper process.</summary>
    private const int _ProcessTimeoutMilliseconds = 10_000;

    /// <summary>Creates a directory junction on Windows or a directory symbolic link on Unix.</summary>
    /// <param name="linkPath">The link path to create.</param>
    /// <param name="targetPath">The existing directory target.</param>
    /// <returns><see langword="true"/> when the link was created.</returns>
    internal static bool TryCreate(string linkPath, string targetPath)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                using System.Diagnostics.Process? process = System.Diagnostics.Process.Start(
                    new System.Diagnostics.ProcessStartInfo("cmd.exe",
                        string.Create(CultureInfo.InvariantCulture, $"/c mklink /J \"{linkPath}\" \"{targetPath}\""))
                    {
                        CreateNoWindow = true,
                        UseShellExecute = false,
                    });
                if (process is null)
                {
                    return false;
                }

                if (!process.WaitForExit(_ProcessTimeoutMilliseconds))
                {
                    process.Kill(entireProcessTree: true);
                    return false;
                }

                return process.ExitCode == 0;
            }

            _ = Directory.CreateSymbolicLink(linkPath, targetPath);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
