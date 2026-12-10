// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Licenses;

/// <summary>The license gate: marker, acceptance, other processes, a broken inventory, and the inventory
/// limit.</summary>
[Category(
    "Slow")] // Slow by design: every test composes the whole core with a settings folder, a log file, and a plugin scan.
internal sealed class LicenseGateTests
{
    #region Helpers

    /// <summary>The marker folder of a settings folder.</summary>
    /// <param name="folder">The settings folder.</param>
    /// <returns>The marker folder.</returns>
    private static string _Markers(string folder) => Path.Combine(folder, "licenses");

    /// <summary>The marker content of a hash.</summary>
    /// <param name="hash">The hash.</param>
    /// <returns>The exact text.</returns>
    private static string _Content(string hash) => Invariant($"sha256 {hash}\n");

    /// <summary>The Warnings of the licenses source.</summary>
    /// <param name="core">The composition.</param>
    /// <returns>The entries.</returns>
    private static MessageEntry[] _Warnings(CoreComposition core) =>
        [.. core.Messages.Read().Where(static entry => entry.Type == MessageType.Warning && entry.Source == "licenses")];

    #endregion

    #region Cards

    [Test, Property("Card", "TEST-LICENSE-MARKER")]
    [Category("Slow")] // Slow by design: composes the core five times over one settings folder.
    public async Task AcceptWritesMarkerThatTheNextStartReads()
    {
        using TempFolder folder = new();
        string hash;
        await using (CoreComposition first = await TestComposition.BuildAsync(folder.Path))
        {
            hash = first.Licenses.Hash;
            CommandResult<LicenseAcceptResult> accepted = await first.Licenses.AcceptAsync(hash, CommandOrigin.Ui);
            await Assert.That(accepted.Value!.State).IsEqualTo(LicenseGateState.Accepted);
        }

        string marker = Path.Combine(_Markers(folder.Path), Invariant($"accepted-{hash}.txt"));
        await Assert.That(await File.ReadAllTextAsync(marker)).IsEqualTo(_Content(hash));
        await using (CoreComposition second = await TestComposition.BuildAsync(folder.Path))
        {
            await Assert.That(second.Licenses.State).IsEqualTo(LicenseGateState.Accepted);
        }

        // An emptied marker: closed with one Warning.
        await File.WriteAllTextAsync(marker, string.Empty);
        await using (CoreComposition emptied = await TestComposition.BuildAsync(folder.Path))
        {
            await Assert.That(emptied.Licenses.State).IsEqualTo(LicenseGateState.Closed);
            await Assert.That(_Warnings(emptied).Single().Text).Contains("is damaged; the licenses must be accepted again.");
        }

        // An unwritable marker folder (a file where the folder must be): accepted for this run only, closed at the next
        // start.
        using TempFolder blocked = new();
        await File.WriteAllTextAsync(_Markers(blocked.Path), "not a folder");
        await using (CoreComposition thisRun = await TestComposition.BuildAsync(blocked.Path))
        {
            CommandResult<LicenseAcceptResult> accepted = await thisRun.Licenses.AcceptAsync(thisRun.Licenses.Hash,
                CommandOrigin.Ui);
            await Assert.That(accepted.Value!.State).IsEqualTo(LicenseGateState.AcceptedThisRunOnly);
            await Assert.That(_Warnings(thisRun).Single().Text).Contains(_Markers(blocked.Path));
        }

        await using (CoreComposition next = await TestComposition.BuildAsync(blocked.Path))
        {
            await Assert.That(next.Licenses.State).IsEqualTo(LicenseGateState.Closed);
        }
    }

    [Test, Property("Card", "TEST-LICENSE-MARKER-OTHERS")]
    public async Task AcceptLeavesOtherFilesUntouched()
    {
        using TempFolder folder = new();
        string hash;
        await using (CoreComposition probe = await TestComposition.BuildAsync(folder.Path))
        {
            hash = probe.Licenses.Hash;
        }

        string markers = _Markers(folder.Path);
        string older = new('a', 64);
        await File.WriteAllTextAsync(Path.Combine(markers, Invariant($"accepted-{older}.txt")), _Content(older));
        await File.WriteAllTextAsync(Path.Combine(markers, Invariant($"accepted-{hash}.txt")), _Content(hash));
        await File.WriteAllTextAsync(Path.Combine(markers, "notes.txt"), "my notes");
        Dictionary<string, (string Text, DateTime Time)> before = Directory.GetFiles(markers)
            .ToDictionary(static path => path, static path => (File.ReadAllText(path), File.GetLastWriteTimeUtc(path)),
                StringComparer.Ordinal);

        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path);
        LicenseGateState state = core.Licenses.State;
        _ = await core.Licenses.AcceptAsync(hash, CommandOrigin.Ui);

        await Assert.That(state).IsEqualTo(LicenseGateState.Accepted);
        foreach (string path in Directory.GetFiles(markers))
        {
            await Assert.That(before[path]).IsEqualTo((File.ReadAllText(path), File.GetLastWriteTimeUtc(path)));
        }

        await Assert.That(Directory.GetFiles(markers).Length).IsEqualTo(3);
    }

    [Test, Property("Card", "TEST-LICENSE-MARKER-CONCURRENT")]
    [Category("Slow")] // Slow by design: 50 rounds of two concurrent acceptances.
    public async Task TwoCompositionsAcceptTogether()
    {
        using TempFolder folder = new();
        await using CoreComposition left = await TestComposition.BuildAsync(Path.Combine(folder.Path, "s"));
        string hash = left.Licenses.Hash;
        string markers = _Markers(Path.Combine(folder.Path, "s"));
        string marker = Path.Combine(markers, Invariant($"accepted-{hash}.txt"));

        // The gate opens once per composition, so each round races the marker writer itself on the same folder.
        for (int round = 0; round < 50; round++)
        {
            if (File.Exists(marker))
            {
                File.Delete(marker);
            }

            using Barrier start = new(2);
            bool[] results = await Task.WhenAll(Enumerable.Range(0, 2).Select(writer => Task.Run(() =>
            {
                start.SignalAndWait();
                return LicenseMarker.TryWrite(Path.Combine(folder.Path, "s"), hash, out _);
            })));

            await Assert.That(results.All(static ok => ok)).IsTrue();
            await Assert.That(await File.ReadAllTextAsync(marker)).IsEqualTo(_Content(hash));
        }

        CommandResult<LicenseAcceptResult> accepted = await left.Licenses.AcceptAsync(hash, CommandOrigin.Ui);
        await Assert.That(accepted.IsOk).IsTrue();
        await Assert.That(Directory.GetFiles(markers, "*.tmp").Length).IsEqualTo(0);
        await Assert.That(Directory.GetFiles(markers, "accepted-*.txt").Length).IsEqualTo(1);
    }

    [Test, Property("Card", "TEST-LICENSE-ACCEPT-OTHER-PROCESS")]
    public async Task AcceptanceByAnotherCompositionOpensTheGate()
    {
        using TempFolder folder = new();
        await using CoreComposition waiting = await TestComposition.BuildAsync(folder.Path,
            static builder => TestComposition.WithTestKind(builder, static kinds => kinds.AddBuiltIn<PathsPlugin>()));
        TaskCompletionSource changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int raised = 0;
        waiting.Licenses.Changed += (_, _) =>
        {
            _ = Interlocked.Increment(ref raised);
            _ = changed.TrySetResult();
        };
        Task load = waiting.StartPluginsWhenAcceptedAsync(CancellationToken.None).AsTask();
        bool closedBefore = waiting.Licenses.State == LicenseGateState.Closed;

        await using (CoreComposition other = await TestComposition.BuildAsync(folder.Path,
            static builder => TestComposition.WithTestKind(builder, static kinds => kinds.AddBuiltIn<PathsPlugin>())))
        {
            _ = await other.Licenses.AcceptAsync(other.Licenses.Hash, CommandOrigin.Ui);
        }

        // No call on the waiting composition: the watcher opens it.
        await changed.Task.WaitAsync(TimeSpan.FromSeconds(30));
        await load.WaitAsync(TimeSpan.FromSeconds(30));

        await Assert.That(closedBefore).IsTrue();
        await Assert.That(waiting.Licenses.State).IsEqualTo(LicenseGateState.Accepted);
        await Assert.That(Volatile.Read(ref raised)).IsEqualTo(1);
        await Assert.That(waiting.Plugins.Rows().Single(static row => row.Name == "Test.Paths").State).IsEqualTo(PluginState
            .Loaded);
        MessageEntry info = waiting.Messages.Read().Single(static entry => entry.Type == MessageType.Info && entry
            .Source == "licenses");
        await Assert.That(info.Text).IsEqualTo(Invariant($"Licenses accepted ({LicenseHash.Short(waiting.Licenses.Hash)})."));
    }

    [Test, Property("Card", "TEST-LICENSE-INVENTORY-MISSING")]
    public async Task MissingInventoryIsBroken()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path, inventory: static () => null);

        CommandResult<LicenseAcceptResult> accepted = await core.Licenses.AcceptAsync(core.Licenses.Hash, CommandOrigin
            .Ui);

        await Assert.That(core.Licenses.State).IsEqualTo(LicenseGateState.Broken);
        await Assert.That(core.Licenses.BrokenReason).Contains("NetworkInspector.Licenses.json");
        await Assert.That(core.Messages.Read().Count(static entry => entry.Type == MessageType.Error)).IsEqualTo(1);
        await Assert.That(accepted.Error.Code).IsEqualTo(CommandErrorCode.InvalidState);
        await Assert.That(Directory.Exists(_Markers(folder.Path)) && Directory.GetFiles(_Markers(folder.Path)).Length
            > 0).IsFalse();
    }

    [Test, Property("Card", "TEST-LICENSE-LIMIT-INVENTORY")]
    public async Task InventorySizeAtOverAndOff()
    {
        RunOverride[] limit = [new("licenses.inventorySize", "64 KiB")];
        using TempFolder at = new();
        using TempFolder over = new();

        await using CoreComposition exact = await TestComposition.BuildAsync(at.Path, inventory: static () =>
            TestComposition.PaddedInventory(65_536),
            overrides: limit);
        await using CoreComposition tooLarge = await TestComposition.BuildAsync(over.Path, inventory: static () =>
            TestComposition.PaddedInventory(65_537),
            overrides: limit);

        await Assert.That(exact.Licenses.State).IsEqualTo(LicenseGateState.Closed);
        await Assert.That(tooLarge.Licenses.State).IsEqualTo(LicenseGateState.Broken);
        await Assert.That(tooLarge.Licenses.BrokenReason).Contains("(setting licenses.inventorySize)");
    }

    [Test, Property("Card", "TEST-LICENSE-LIMIT-INVENTORY")]
    [Category("Slow")] // Slow by design: reads a 20 MiB inventory.
    public async Task InventorySizeOffReadsTwentyMebibytes()
    {
        using TempFolder folder = new();

        await using CoreComposition off = await TestComposition.BuildAsync(folder.Path, inventory: static () =>
            TestComposition.PaddedInventory(20 * 1_048_576),
            overrides: [new RunOverride("licenses.inventorySize", "off")]);

        await Assert.That(off.Licenses.State).IsEqualTo(LicenseGateState.Closed);
    }

    #endregion

    #region Code tests

    [Test]
    public async Task WrongHashIsInvalidState()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path);

        CommandResult<LicenseAcceptResult> accepted = await core.Licenses.AcceptAsync(new string('0', 64), CommandOrigin
            .Mcp);

        await Assert.That(accepted.Error.Code).IsEqualTo(CommandErrorCode.InvalidState);
        await Assert.That(accepted.Error.Message).Contains("read them again with license.read");
        await Assert.That(core.Licenses.State).IsEqualTo(LicenseGateState.Closed);
    }

    [Test]
    public async Task UpperCaseHashIsInvalidParameters()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path);

        CommandResult<LicenseAcceptResult> accepted = await core.Licenses.AcceptAsync(core.Licenses.Hash
            .ToUpperInvariant(), CommandOrigin.Mcp);

        await Assert.That(accepted.Error).IsEqualTo(new CommandError(CommandErrorCode.InvalidParameters,
            "The hash must be 64 lower-case hexadecimal characters.", "hash"));
    }

    [Test]
    public async Task AcceptWhenOpenIsOk()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path);
        _ = await core.Licenses.AcceptAsync(core.Licenses.Hash, CommandOrigin.Ui);

        CommandResult<LicenseAcceptResult> again = await core.Licenses.AcceptAsync(core.Licenses.Hash, CommandOrigin
            .Ui);

        await Assert.That(again.Value!.State).IsEqualTo(LicenseGateState.Accepted);
    }

    [Test]
    public async Task ChangedRaisedOnce()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path);
        int raised = 0;
        core.Licenses.Changed += (_, _) => Interlocked.Increment(ref raised);

        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(async () => await core.Licenses.AcceptAsync(core
            .Licenses.Hash, CommandOrigin.Ui))));

        await Assert.That(Volatile.Read(ref raised)).IsEqualTo(1);
        await Assert.That(core.Messages.Read().Count(static entry => entry.Type == MessageType.Info && entry.Source
            == "licenses")).IsEqualTo(1);
    }

    [Test]
    public async Task PluginWithoutInventoryChangesTheHash()
    {
        using TempFolder bare = new();
        using TempFolder withPlugin = new();
        using TempFolder plugins = new();

        // A scanned plugin file without an embedded inventory (the test plugins embed none); built-ins belong to the
        // application's
        // own inventory and get no entry of their own.
        string copy = Path.Combine(plugins.Path, "P.dll");
        File.Copy(typeof(PathsPlugin).Assembly.Location, copy);
        await using CoreComposition without = await TestComposition.BuildAsync(bare.Path, TestComposition
            .WithTestKindOnly);
        await using CoreComposition with = await TestComposition.BuildAsync(withPlugin.Path, TestComposition
            .WithTestKindOnly,
            overrides: [new RunOverride("plugins.paths", JsonSerializer.Serialize(new[] { copy }))]);

        await Assert.That(with.Licenses.Hash).IsNotEqualTo(without.Licenses.Hash);
        LicenseEntry[] entries = [.. with.Licenses.Inventory.Entries.Where(static entry => entry.Kind
            == LicenseEntryKind.Plugin)];
        await Assert.That(entries.Length).IsGreaterThan(0);
        await Assert.That(entries.All(static entry => entry.License == "not stated")).IsTrue();
    }

    [Test]
    public async Task SymlinkedLicensesFolderEmitsStartupWarningAndStaysClosed()
    {
        using TempFolder folder = new();
        string target = Path.Combine(folder.Path, "real-licenses");
        string link = _Markers(folder.Path);
        _ = Directory.CreateDirectory(target);
        try
        {
            if (OperatingSystem.IsWindows())
            {
                using Process? process = Process.Start(new ProcessStartInfo("cmd.exe",
                    Invariant($"/c mklink /J \"{link}\" \"{target}\""))
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                });
                await Assert.That(process is not null && process.WaitForExit(10_000) && process.ExitCode == 0).IsTrue();
            }
            else
            {
                _ = Directory.CreateSymbolicLink(link, target);
            }

            await using CoreComposition core = await TestComposition.BuildAsync(folder.Path);

            await Assert.That(core.Licenses.State).IsEqualTo(LicenseGateState.Closed);
            await Assert.That(_Warnings(core).Any(static entry => entry.Text.Contains("symbolic link"))).IsTrue();
        }
        finally
        {
            if (Directory.Exists(link))
            {
                Directory.Delete(link, recursive: false);
            }
        }
    }

    #endregion
}
