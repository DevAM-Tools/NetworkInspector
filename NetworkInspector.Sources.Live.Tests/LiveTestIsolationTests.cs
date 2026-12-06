// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Live.Tests;

/// <summary>
/// Mechanically enforces host-network privacy across <c>NetworkInspector.Sources.Live.Tests</c>: no test file may
/// invoke real host <c>Npcap</c>/<c>libpcap</c> capture APIs, sniff <c>localhost</c> / loopback sockets, or persist
/// real host network traffic.
/// </summary>
public sealed class LiveTestIsolationTests
{
    #region Forbidden host-capture tokens

    /// <summary>
    /// Host-capture call fragments built dynamically so this guard file itself stays free of forbidden literal patterns
    /// scanned by <c>TestCodeHygieneTests</c>.
    /// </summary>
    private static readonly string[] _ForbiddenTokens =
    [
        string.Concat("LiveSource.", "TryOpen("),
        string.Concat("LiveSource.", "TryListInterfaces("),
        string.Concat("LiveSource.", "IsAvailable("),
        string.Concat("LibPcapNative.", "Instance"),
        string.Concat("SystemOsNetworkInterfaceProvider.", "Instance"),
        string.Concat("new ", "UdpClient("),
        string.Concat("new ", "Socket("),
    ];

    #endregion

    #region Isolation verification

    [Test, Property("Card", "TEST-LIVE-TEST-ISOLATION")]
    public async Task LiveTestSuiteNeverOpensRealHostInterfacesOrSniffsLoopbackSockets()
    {
        string testsRoot = _FindLiveTestsDirectory();
        List<string> offenders = [];

        foreach (string path in Directory.EnumerateFiles(testsRoot, "*.cs", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(testsRoot, path);
            if (relative.StartsWith("obj" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                || relative.StartsWith("bin" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string content = await File.ReadAllTextAsync(path).ConfigureAwait(false);
            foreach (string token in _ForbiddenTokens)
            {
                if (content.Contains(token, StringComparison.Ordinal))
                {
                    offenders.Add(Invariant($"{relative}: {token}"));
                }
            }
        }

        await Assert.That(offenders).IsEmpty().Because(string.Join(", ", offenders));
    }

    /// <summary>Walks up from the test binary folder to locate <c>NetworkInspector.Sources.Live.Tests</c>.</summary>
    private static string _FindLiveTestsDirectory()
    {
        DirectoryInfo? current = new(AppContext.BaseDirectory);
        while (current is not null)
        {
            string candidate = Path.Combine(current.FullName, "NetworkInspector.Sources.Live.Tests");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            current = current.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate NetworkInspector.Sources.Live.Tests from AppContext.BaseDirectory.");
    }

    #endregion
}
