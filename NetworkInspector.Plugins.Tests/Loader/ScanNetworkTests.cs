// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests.Loader;

/// <summary>Tests that <see cref="PluginScanner"/> asks <see cref="PluginLoaderOptions.PathRefusal"/> before any
/// file-system call, records a failed row per refused path, refuses discovered <c>.dll</c> links inside an allowed
/// folder, and leaves cache-only network entries unopened with no row.</summary>
/// <remarks>Host effect: Contained (uses <see cref="TempFolder"/> and recording <see cref="IScanFiles"/>).</remarks>
public sealed class ScanNetworkTests
{
    private sealed class RecordingScanFiles(string allowedFolder, string localDll, string linkedDll) : IScanFiles
    {
        public List<string> Touched { get; } = [];

        public bool FolderExists(string path)
        {
            Touched.Add("FolderExists:" + path);
            return string.Equals(path, allowedFolder, StringComparison.OrdinalIgnoreCase);
        }

        public bool FileExists(string path)
        {
            Touched.Add("FileExists:" + path);
            return string.Equals(path, localDll, StringComparison.OrdinalIgnoreCase);
        }

        public IEnumerable<string> DllFiles(string folder)
        {
            Touched.Add("DllFiles:" + folder);
            return string.Equals(folder, allowedFolder, StringComparison.OrdinalIgnoreCase)
                ? [localDll, linkedDll]
                : [];
        }

        public bool TryGetFileInfo(string path, out long length, out long lastWriteUtcTicks)
        {
            Touched.Add("FileInfo:" + path);
            FileInfo info = new(path);
            if (!info.Exists)
            {
                length = 0;
                lastWriteUtcTicks = 0;
                return false;
            }

            length = info.Length;
            lastWriteUtcTicks = info.LastWriteTimeUtc.Ticks;
            return true;
        }
    }

    [Test, Property("Card", "TEST-PLUGIN-NETWORK-PATHS")]
    public async Task RefusedConfiguredAndDiscoveredPathsNeverTouchDiskAndCacheOnlyEntriesGetNoRow()
    {
        using TempFolder folder = new("scan-net-");
        string allowed = Path.Combine(folder.Path, "local");
        _ = Directory.CreateDirectory(allowed);
        string sourceDll = Path.Combine(AppContext.BaseDirectory, "TestPlugins", "Sample.Protocol", "Sample.Protocol.dll");
        string localDll = Path.Combine(allowed, "Sample.Protocol.dll");
        File.Copy(sourceDll, localDll);
        string linkedDll = Path.Combine(allowed, "LinkedToShare.dll");
        string shareEntry = OperatingSystem.IsWindows()
            ? @"\\server\share\plugins"
            : Path.Combine(folder.Path, "refused-remote");
        string cacheFile = Path.Combine(folder.Path, "cache.json");

        // Pre-seed a cache file containing a network path that is NOT in pluginPaths (cache-only entry).
        string cachedShareDll = OperatingSystem.IsWindows()
            ? @"\\old-server\share\Cached.dll"
            : Path.Combine(folder.Path, "old-cached.dll");
        await File.WriteAllTextAsync(cacheFile, JsonSerializer.Serialize(new
        {
            version = 1,
            files = new[]
            {
                new
                {
                    path = cachedShareDll,
                    length = 123L,
                    lastWriteUtcTicks = 1L,
                    version = "1.0.0",
                    versionSize = 5L,
                    licenseSize = 0L,
                    entries = Array.Empty<object>(),
                },
            },
        }));

        RecordingScanFiles seam = new(allowed, localDll, linkedDll);
        PluginLoader loader = new(new PluginLoaderOptions(
            cacheFile,
            "TestApp",
            new SemanticVersion(1, 0, 0),
            [],
            [],
            new PluginLoaderLimits(
                new LimitWriter(PluginLimits.MetadataSize).Limit,
                new LimitWriter(PluginLimits.CallTimeout).Limit),
            PluginLimitTexts.WithChangeHint(static _ => "settings"))
        {
            PathRefusal = path =>
            {
                if (string.Equals(path, shareEntry, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(path, linkedDll, StringComparison.OrdinalIgnoreCase))
                {
                    return Invariant($"{path} is a network path; turn on access.networkPaths in the application settings to use it.");
                }

                return null;
            },
            Files = seam,
        });

        PluginScan scan = loader.Scan([shareEntry, allowed], CancellationToken.None);

        // Zero file-system calls for the refused share entry, the refused linked dll, or the cache-only entry.
        await Assert.That(seam.Touched.Any(p => p.Contains(shareEntry, StringComparison.OrdinalIgnoreCase))).IsFalse();
        await Assert.That(seam.Touched.Any(p => p.Contains("LinkedToShare.dll", StringComparison.OrdinalIgnoreCase)))
            .IsFalse();
        await Assert.That(seam.Touched.Any(p => p.Contains("Cached.dll", StringComparison.OrdinalIgnoreCase)
            || p.Contains("old-cached.dll", StringComparison.OrdinalIgnoreCase))).IsFalse();

        // Refused entries produce Failed rows with the reason; local dll is scanned; cache-only entry produces no row.
        ScannedPlugin shareRow = scan.Plugins.Single(
            p => string.Equals(p.Path, shareEntry, StringComparison.OrdinalIgnoreCase));
        ScannedPlugin linkedRow = scan.Plugins.Single(
            p => string.Equals(p.Path, linkedDll, StringComparison.OrdinalIgnoreCase));
        await Assert.That(shareRow.State).IsEqualTo(PluginState.Failed);
        await Assert.That(shareRow.Reason!).Contains("access.networkPaths");
        await Assert.That(linkedRow.State).IsEqualTo(PluginState.Failed);
        await Assert.That(linkedRow.Reason!).Contains("access.networkPaths");
        await Assert.That(scan.Plugins.Any(
            p => string.Equals(p.Path, localDll, StringComparison.OrdinalIgnoreCase))).IsTrue();
        await Assert.That(scan.Plugins.Any(
            p => string.Equals(p.Path, cachedShareDll, StringComparison.OrdinalIgnoreCase))).IsFalse();
    }
}
