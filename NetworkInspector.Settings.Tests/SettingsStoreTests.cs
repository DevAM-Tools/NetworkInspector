// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Settings.Tests;

/// <summary>
/// Contract, concurrency, rollback, limit, and pluggability tests for <see cref="ISettingsStore"/>,
/// <see cref="ISettingsStoreLock"/>, <see cref="FileSettingsStore"/>, and <see cref="MemorySettingsStore"/>.
/// </summary>
internal sealed partial class SettingsStoreTests
{
    #region MemorySettingsStore lifecycle and limits

    [Test, Property("Card", "TEST-SETTING-STORE-CONTRACT")]
    public async Task MemorySettingsStoreRoundTripsSparseSavesOrphansAndDeletesEmptiedOwnedGroups()
    {
        MemorySettingsStore store = new("mem-profile");

        using (SettingsManager writer = SettingsManagerFactory.Create(store))
        {
            await Assert.That(writer.Store).IsSameReferenceAs(store);
            await Assert.That(writer.StoragePath).IsEqualTo("mem-profile");
            await Assert.That(writer.Layout).IsNull();

            SettingsRegistrar registrar = new(writer);
            registrar.RegisterStringSetting("app.greeting", "Greeting", "app", "Hello");
            registrar.RegisterI64Setting("app.port", "Port", "app", 8080);
            registrar.RegisterBoolSetting("net.tls", "TLS", "net", false);

            // Seed an unregistered orphan in app.json before loading.
            store.SetGroupFile("app.json", """{"app.greeting": "Seeded", "app.legacy": 42}""");
            IReadOnlyList<SettingsLoadWarning> loadWarnings = writer.Load();
            await Assert.That(loadWarnings).IsEmpty();
            await Assert.That(writer.GetStringSetting("app.greeting")).IsEqualTo("Seeded");
            await Assert.That(writer.OrphanedEntryCount).IsEqualTo(1);

            // Apply non-default changes and save sparsely.
            writer.GetSetting("app.greeting")!.SetPendingValue(SettingValue.String("Updated"));
            writer.GetSetting("net.tls")!.SetPendingValue(SettingValue.Bool(true));
            writer.ApplyChanges();
            writer.Save();
        }

        // Add an unowned foreign JSON file outside the ownership manifest.
        store.SetGroupFile("foreign.json", """{"notes": "keep me"}""");

        // Verify sparse output: app.port (at default) omitted, orphan kept, foreign.json preserved.
        await Assert.That(store.TryGetGroupFile("app.json", out byte[]? appBytes)).IsTrue();
        JsonObject appJson = JsonNode.Parse(appBytes!)!.AsObject();
        await Assert.That(appJson["app.greeting"]?.GetValue<string>()).IsEqualTo("Updated");
        await Assert.That(appJson["app.legacy"]?.GetValue<int>()).IsEqualTo(42);
        await Assert.That(appJson.ContainsKey("app.port")).IsFalse();
        await Assert.That(store.GroupFileExists("net.json")).IsTrue();
        await Assert.That(store.GroupFileExists("foreign.json")).IsTrue();

        // Reload, drop orphans, reset net.tls to default, and save: owned net.json is deleted, unowned foreign.json
        // stays because it is not listed in the ownership manifest.
        using (SettingsManager reader = new(store))
        {
            SettingsRegistrar registrar = new(reader);
            registrar.RegisterStringSetting("app.greeting", "Greeting", "app", "Hello");
            registrar.RegisterI64Setting("app.port", "Port", "app", 8080);
            registrar.RegisterBoolSetting("net.tls", "TLS", "net", false);

            IReadOnlyList<SettingsLoadWarning> warnings = reader.Load();
            await Assert.That(warnings).IsEmpty();
            await Assert.That(reader.GetStringSetting("app.greeting")).IsEqualTo("Updated");
            await Assert.That(reader.GetBoolSetting("net.tls")).IsTrue();

            reader.ClearOrphanedEntries();
            reader.GetSetting("net.tls")!.SetPendingValue(SettingValue.Bool(false));
            reader.ApplyChanges();
            reader.Save();
        }

        await Assert.That(store.GroupFileExists("net.json")).IsFalse();
        await Assert.That(store.GroupFileExists("foreign.json")).IsTrue();
        await Assert.That(store.GetOwnedManifest()).IsNotNull();
    }

    [Test, Property("Card", "TEST-SETTING-STORE-CONTRACT")]
    public async Task MemorySettingsStoreMergesSaveChangedAndHandlesUnsetWithoutNoOpWrites()
    {
        MemorySettingsStore store = new();
        using SettingsManager first = new(store);
        using SettingsManager second = new(store);

        SettingsRegistrar reg1 = new(first);
        reg1.RegisterStringSetting("app.a", "A", "app", "da");
        reg1.RegisterStringSetting("app.b", "B", "app", "db");

        SettingsRegistrar reg2 = new(second);
        reg2.RegisterStringSetting("app.a", "A", "app", "da");
        reg2.RegisterStringSetting("app.b", "B", "app", "db");

        // Unsetting a default value not stored anywhere is a pure no-op: no manifest or group file created.
        bool unsetDefault = first.Unset("app.a");
        await Assert.That(unsetDefault).IsTrue();
        await Assert.That(store.ListGroupFiles()).IsEmpty();
        await Assert.That(store.GetOwnedManifest()).IsNull();

        // Two managers save distinct keys in the same group without losing each other's edits.
        first.GetSetting("app.a")!.SetPendingValue(SettingValue.String("one"));
        first.ApplyChanges();
        first.SaveChanged(["app.a"]);

        second.GetSetting("app.b")!.SetPendingValue(SettingValue.String("two"));
        second.ApplyChanges();
        await second.SaveChangedAsync(["app.b"]);

        using SettingsManager verify = new(store);
        SettingsRegistrar regV = new(verify);
        regV.RegisterStringSetting("app.a", "A", "app", "da");
        regV.RegisterStringSetting("app.b", "B", "app", "db");
        verify.Load();

        await Assert.That(verify.GetStringSetting("app.a")).IsEqualTo("one");
        await Assert.That(verify.GetStringSetting("app.b")).IsEqualTo("two");

        // Unset removes each key and deletes the emptied group file.
        bool appliedFired = false;
        verify.SettingsApplied += (_, args) => appliedFired = args.ChangedSettingNames.Contains("app.a");
        await Assert.That(verify.Unset("app.a")).IsTrue();
        await Assert.That(appliedFired).IsTrue();
        await Assert.That(verify.GetStringSetting("app.a")).IsEqualTo("da");
        await Assert.That(store.GroupFileExists("app.json")).IsTrue();

        await Assert.That(verify.Unset("app.b")).IsTrue();
        await Assert.That(store.GroupFileExists("app.json")).IsFalse();
    }

    [Test, Property("Card", "TEST-SETTING-STORE-CONTRACT")]
    public async Task MemorySettingsStoreEnforcesOwnLimitsFileSizeDepthClampAndPreflightFailClosed()
    {
        MemorySettingsStore store = new();
        // settings.json tightens maxFileSize to 1 KiB and maxJsonDepth to 4 before other groups load.
        store.SetGroupFile("settings.json", """{"settings.maxFileSize": 1024, "settings.maxJsonDepth": 4}""");
        store.SetGroupFile("big.json", Invariant($"{{\"big.v\": \"{new string('x', 1500)}\"}}"));
        store.SetGroupFile("deep.json", "}}}}[[[[[1]]]]]");
        store.SetGroupFile("bad.json", "{not valid json");
        store.SetGroupFile("BadGroup.json", """{"a": 1}""");
        store.SetGroupFile("shape.json", "[1, 2, 3]");
        store.SetGroupFile("dup.json", """{"dup.a": 1, "dup.a": 2}""");

        using SettingsManager manager = new(store);
        manager.RegisterOwnLimits();
        IReadOnlyList<SettingsLoadWarning> warnings = manager.Load();

        await Assert.That(warnings.Any(w => w.Kind == SettingsLoadWarningKind.FileTooLarge
            && w.GroupName == "big" && w.Message.Contains(SettingsLimits.MaxFileSize.Key, StringComparison.Ordinal)))
            .IsTrue();
        await Assert.That(warnings.Any(w => w.Kind == SettingsLoadWarningKind.JsonTooDeep
            && w.GroupName == "deep" && w.Message.Contains(SettingsLimits.MaxJsonDepth.Key, StringComparison.Ordinal)))
            .IsTrue();
        await Assert.That(warnings.Any(w => w.Kind == SettingsLoadWarningKind.InvalidGroupFileSyntax
            && w.GroupName == "bad")).IsTrue();
        await Assert.That(warnings.Any(w => w.Kind == SettingsLoadWarningKind.InvalidGroupName
            && w.GroupName == "BadGroup")).IsTrue();
        await Assert.That(warnings.Any(w => w.Kind == SettingsLoadWarningKind.InvalidGroupFileShape
            && w.GroupName == "shape")).IsTrue();
        await Assert.That(warnings.Any(w => w.Kind == SettingsLoadWarningKind.InvalidGroupFileSyntax
            && w.GroupName == "dup")).IsTrue();

        // Preflight fail-closed: saving into a group with damaged JSON throws and keeps the damaged bytes intact.
        SettingsRegistrar registrar = new(manager);
        registrar.RegisterStringSetting("bad.v", "V", "bad", "d");
        manager.GetSetting("bad.v")!.SetPendingValue(SettingValue.String("new"));
        manager.ApplyChanges();

        PersistenceSettingsException? saveError = Assert.Throws<PersistenceSettingsException>(manager.Save);
        await Assert.That(saveError).IsNotNull();
        await Assert.That(store.TryGetGroupFile("bad.json", out byte[]? preserved)).IsTrue();
        await Assert.That(Encoding.UTF8.GetString(preserved!)).IsEqualTo("{not valid json");
    }

    #endregion

    #region Locking, cancellation, concurrency, and transactional rollback

    [Test, Property("Card", "TEST-SETTING-STORE-CONTRACT")]
    public async Task MemorySettingsStoreUncommittedLockDisposeRollsBackStagedWritesAndDeletes()
    {
        MemorySettingsStore store = new("rollback-store");
        store.SetGroupFile("app.json", """{"app.k": "original"}""");
        store.SetGroupFile("obsolete.json", """{"obsolete.k": 1}""");

        await Assert.That(store.IsTransactional).IsTrue();

        using (ISettingsStoreLock staged = store.AcquireWriteLock(LimitValue.Of(100)))
        {
            staged.WriteGroupFile("app.json", Encoding.UTF8.GetBytes("""{"app.k": "staged"}"""));
            staged.WriteGroupFile("extra.json", Encoding.UTF8.GetBytes("""{"extra.k": 1}"""));
            staged.DeleteGroupFile("obsolete.json");
            staged.WriteOwnedManifest(Encoding.UTF8.GetBytes("app.json\nextra.json\n"));

            // Inside the lock, staged writes, deletes, and manifest updates are visible.
            SettingsStoreReadResult inside = staged.ReadGroupFile("app.json", 4096);
            await Assert.That(inside.Kind).IsEqualTo(SettingsStoreReadKind.Found);
            await Assert.That(Encoding.UTF8.GetString(inside.Bytes!)).Contains("staged");
            await Assert.That(staged.ReadGroupFile("obsolete.json", 4096).Kind)
                .IsEqualTo(SettingsStoreReadKind.NotFound);
            await Assert.That(staged.ListGroupFiles()).Contains("extra.json");
            await Assert.That(staged.ListGroupFiles()).DoesNotContain("obsolete.json");

            SettingsStoreReadResult stagedManifest = staged.ReadOwnedManifest(4096);
            await Assert.That(stagedManifest.Kind).IsEqualTo(SettingsStoreReadKind.Found);
            await Assert.That(Encoding.UTF8.GetString(stagedManifest.Bytes!)).Contains("extra.json");

            // Outside readers still see committed state until Commit.
            SettingsStoreReadResult outside = store.ReadGroupFile("app.json", 4096);
            await Assert.That(Encoding.UTF8.GetString(outside.Bytes!)).Contains("original");
            await Assert.That(store.GroupFileExists("extra.json")).IsFalse();
            await Assert.That(store.GroupFileExists("obsolete.json")).IsTrue();
        }

        // After disposing without Commit, committed state is unchanged.
        SettingsStoreReadResult afterRollback = store.ReadGroupFile("app.json", 4096);
        await Assert.That(Encoding.UTF8.GetString(afterRollback.Bytes!)).Contains("original");
        await Assert.That(store.GroupFileExists("extra.json")).IsFalse();
        await Assert.That(store.GroupFileExists("obsolete.json")).IsTrue();
        await Assert.That(store.GetOwnedManifest()).IsNull();
    }

    // Waits out two 100 ms FolderLockTimeout budgets (the smallest range value of SettingsLimits.FolderLockTimeout).
    [Test, Category("Slow"), Property("Card", "TEST-SETTING-STORE-CONTRACT")]
    public async Task MemorySettingsStoreHonorsLockTimeoutAndCancellationAcrossManagerSaves()
    {
        MemorySettingsStore store = new("lock-test-store");
        store.SetGroupFile("app.json", """{"app.k": "original"}""");

        SettingsLimitValues shortTimeout = SettingsLimitValues.Default with
        {
            FolderLockTimeout = LimitValue.Of(100),
        };
        using SettingsManager manager = new(store, shortTimeout);
        SettingsRegistrar registrar = new(manager);
        registrar.RegisterStringSetting("app.k", "K", "app", "default");
        manager.GetSetting("app.k")!.SetPendingValue(SettingValue.String("blocked"));
        manager.ApplyChanges();

        ISettingsStoreLock holder = store.AcquireWriteLock(LimitValue.Of(100));
        try
        {
            PersistenceSettingsException? syncLocked = Assert.Throws<PersistenceSettingsException>(manager.Save);
            await Assert.That(syncLocked!.Message).Contains("lock-test-store");
            await Assert.That(syncLocked.Message).Contains(SettingsLimits.FolderLockTimeout.Key);

            PersistenceSettingsException? asyncLocked = await Assert.ThrowsAsync<PersistenceSettingsException>(
                async () => await manager.SaveChangedAsync(["app.k"]));
            await Assert.That(asyncLocked!.Message).Contains(SettingsLimits.FolderLockTimeout.Key);

            using CancellationTokenSource cts = new(TimeSpan.FromMilliseconds(20));
            _ = await Assert.ThrowsAsync<OperationCanceledException>(
                async () => await store.AcquireWriteLockAsync(LimitValue.Off, cts.Token));
        }
        finally
        {
            holder.Dispose();
            // Double dispose is idempotent; calling members on a disposed lock throws ObjectDisposedException.
            holder.Dispose();
        }

        _ = Assert.Throws<ObjectDisposedException>(() => holder.ListGroupFiles());

        // Lock was released cleanly and never leaked across timeouts/cancellations.
        await manager.SaveChangedAsync(["app.k"]);
        SettingsStoreReadResult saved = store.ReadGroupFile("app.json", 4096);
        await Assert.That(Encoding.UTF8.GetString(saved.Bytes!)).Contains("blocked");
    }

    [Test]
    public async Task MemorySettingsStoreAcquireWriteLockAsyncHandlesLargeFiniteTimeoutWithoutLeakingLock()
    {
        MemorySettingsStore store = new();
        using ISettingsStoreLock holder = store.AcquireWriteLock(LimitValue.Of(100));
        using CancellationTokenSource cts = new(TimeSpan.FromMilliseconds(20));

        _ = await Assert.ThrowsAsync<OperationCanceledException>(
            async () => await store.AcquireWriteLockAsync(LimitValue.Of(5_000_000_000L), cts.Token));

        holder.Dispose();

        using ISettingsStoreLock next = store.AcquireWriteLock(LimitValue.Of(100));
        await Assert.That(next.ListGroupFiles()).IsEmpty();
    }

    [Test]
    public async Task MemorySettingsStoreIndefiniteSyncAndAsyncWaitersWakeOnReleaseAndHonorPreCanceledToken()
    {
        MemorySettingsStore store = new();

        using CancellationTokenSource preCanceled = new();
        preCanceled.Cancel();
        _ = await Assert.ThrowsAsync<OperationCanceledException>(
            async () => await store.AcquireWriteLockAsync(LimitValue.Off, preCanceled.Token));

        ISettingsStoreLock holder = store.AcquireWriteLock(LimitValue.Off);
        // Enqueue the async waiter synchronously on this thread first so FIFO grant order is deterministic
        // (asyncWaiter is guaranteed ahead of syncWaiter; disposing asyncWaiter then wakes syncWaiter).
        ValueTask<ISettingsStoreLock> asyncWaiter = store.AcquireWriteLockAsync(LimitValue.Off);
        await Assert.That(asyncWaiter.IsCompleted).IsFalse();

        Task<ISettingsStoreLock> syncWaiter = Task.Run(() => store.AcquireWriteLock(LimitValue.Off));

        holder.Dispose();

        using (ISettingsStoreLock first = await asyncWaiter)
        {
            await Assert.That(first.ListGroupFiles()).IsEmpty();
        }

        using (ISettingsStoreLock second = await syncWaiter)
        {
            await Assert.That(second.ListGroupFiles()).IsEmpty();
        }
    }

    [Test]
    public async Task MemorySettingsStorePartialMergeFailureDoesNotCorruptKnownGroupFiles()
    {
        MemorySettingsStore store = new();
        using SettingsManager first = new(store);
        first.RegisterSetting(Setting.I64("a.x", "X", "a", 0));
        first.RegisterSetting(Setting.I64("b.y", "Y", "b", 0));
        first.Load();

        // Another manager creates a.json after first loaded; b.json is damaged so a multi-group merge fails on b.json.
        using (SettingsManager other = new(store))
        {
            other.RegisterSetting(Setting.I64("a.x", "X", "a", 0));
            other.GetSetting("a.x")!.SetPendingValue(SettingValue.I64(99));
            other.ApplyChanges();
            other.SaveChanged(["a.x"]);
        }

        store.SetGroupFile("b.json", "{corrupt");
        first.GetSetting("a.x")!.SetPendingValue(SettingValue.I64(1));
        first.GetSetting("b.y")!.SetPendingValue(SettingValue.I64(2));
        first.ApplyChanges();

        _ = Assert.Throws<PersistenceSettingsException>(() => first.SaveChanged(["a.x", "b.y"]));

        // Rollback preserved other's a.json (99). Resetting first to defaults and saving must NOT delete other's
        // a.json.
        store.RemoveGroupFile("b.json");
        first.ResetAllToDefaults();
        first.Save();

        await Assert.That(store.TryGetGroupFile("a.json", out byte[]? bytes)).IsTrue();
        JsonObject aJson = JsonNode.Parse(bytes!)!.AsObject();
        await Assert.That(aJson["a.x"]?.GetValue<long>()).IsEqualTo(99L);
    }

    [Test, Property("Card", "TEST-SETTING-STORE-CONTRACT")]
    public async Task MemorySettingsStoreSerializesConcurrentSyncAndAsyncWritersWithoutLostUpdates()
    {
        MemorySettingsStore store = new();
        const int workerCount = 12;
        Task[] tasks = new Task[workerCount];

        for (int index = 0; index < workerCount; index++)
        {
            int id = index;
            tasks[index] = Task.Run(async () =>
            {
                string key = Invariant($"app.k{id}");
                using SettingsManager manager = new(store);
                SettingsRegistrar registrar = new(manager);
                registrar.RegisterI64Setting(key, Invariant($"K{id}"), "app", 0);
                manager.GetSetting(key)!.SetPendingValue(SettingValue.I64(id + 1));
                manager.ApplyChanges();

                if ((id & 1) == 0)
                {
                    manager.SaveChanged([key]);
                }
                else
                {
                    await manager.SaveChangedAsync([key]);
                }
            });
        }

        await Task.WhenAll(tasks);

        using SettingsManager verify = new(store);
        SettingsRegistrar verifyReg = new(verify);
        for (int index = 0; index < workerCount; index++)
        {
            verifyReg.RegisterI64Setting(Invariant($"app.k{index}"), Invariant($"K{index}"), "app", 0);
        }

        IReadOnlyList<SettingsLoadWarning> warnings = verify.Load();
        await Assert.That(warnings).IsEmpty();
        for (int index = 0; index < workerCount; index++)
        {
            await Assert.That(verify.GetI64Setting(Invariant($"app.k{index}"))).IsEqualTo(index + 1);
        }
    }

    [Test]
    public async Task MemorySettingsStoreDefensiveCopiesAndDirectHelpersIsolateCallerBuffers()
    {
        MemorySettingsStore store = new();

        byte[] groupInput = Encoding.UTF8.GetBytes("""{"app.k": 1}""");
        store.SetGroupFile("app.json", groupInput);
        groupInput[0] = (byte)'X';

        await Assert.That(store.TryGetGroupFile("app.json", out byte[]? readBack)).IsTrue();
        await Assert.That(readBack![0]).IsEqualTo((byte)'{');
        readBack[0] = (byte)'Z';
        SettingsStoreReadResult readAgain = store.ReadGroupFile("app.json", 1024);
        await Assert.That(readAgain.Bytes![0]).IsEqualTo((byte)'{');

        byte[] manifestInput = Encoding.UTF8.GetBytes("app.json\n");
        store.SetOwnedManifest(manifestInput);
        manifestInput[0] = (byte)'X';
        byte[]? manifestRead = store.GetOwnedManifest();
        await Assert.That(manifestRead![0]).IsEqualTo((byte)'a');
        manifestRead[0] = (byte)'Z';
        await Assert.That(store.GetOwnedManifest()![0]).IsEqualTo((byte)'a');

        byte[] extInput = Encoding.UTF8.GetBytes("""{"Name": "A", "Retries": 1}""");
        store.SetExternalConfig("sub/cfg.json", extInput);
        extInput[0] = (byte)'X';
        await Assert.That(store.TryReadExternalConfig("sub/cfg.json", 1024, out SettingsStoreReadResult extRead,
            out string? extErr)).IsTrue();
        await Assert.That(extErr).IsNull();
        await Assert.That(extRead.Bytes![0]).IsEqualTo((byte)'{');

        await Assert.That(store.RemoveGroupFile("app.json")).IsTrue();
        await Assert.That(store.RemoveGroupFile("app.json")).IsFalse();
    }

    #endregion

    #region External configuration loading through non-filesystem stores

    [Test, Property("Card", "TEST-SETTING-STORE-CONTRACT")]
    public async Task MemorySettingsStoreServesConfinedExternalConfigsAndNeverTouchesDisk()
    {
        MemorySettingsStore store = new("mem-root");
        store.SetExternalConfig("configs/reader.json", """{"Name": "InMemoryReader", "Retries": 3}""");
        store.SetExternalConfig("configs/big.json", Invariant($"{{\"Name\": \"{new string('a', 2000)}\", \"Retries\": 1}}"));
        store.SetExternalConfig("configs/deep.json", "[[[[[1]]]]]");

        SettingsLimitValues limits = SettingsLimitValues.Default with
        {
            MaxFileSize = LimitValue.Of(1024),
            MaxJsonDepth = LimitValue.Of(4),
        };
        using SettingsManager manager = new(store, limits);
        SettingsRegistrar registrar = new(manager);
        registrar.RegisterStringSetting("reader.config", "Config", "reader", string.Empty);

        // Valid relative path loads via ReadOnly view (without boxing).
        manager.GetSetting("reader.config")!.SetPendingValue(SettingValue.String("configs/reader.json"));
        manager.ApplyChanges();

        bool loaded = manager.ReadOnly.TryLoadReferencedJsonConfig(
            "reader.config",
            StoreTestJsonContext.Default.SampleExternalConfig,
            out SampleExternalConfig? config,
            out SettingsLoadWarning? warning);
        await Assert.That(loaded).IsTrue();
        await Assert.That(warning).IsNull();
        await Assert.That(config!.Name).IsEqualTo("InMemoryReader");
        await Assert.That(config.Retries).IsEqualTo(3);

        // Traversal and rooted paths fail closed.
        manager.GetSetting("reader.config")!.SetPendingValue(SettingValue.String("../outside.json"));
        manager.ApplyChanges();
        bool escaped = manager.ReadOnly.TryLoadReferencedJsonConfig(
            "reader.config",
            StoreTestJsonContext.Default.SampleExternalConfig,
            out _,
            out SettingsLoadWarning? escapeWarning);
        await Assert.That(escaped).IsFalse();
        await Assert.That(escapeWarning!.Value.Kind).IsEqualTo(SettingsLoadWarningKind.ExternalConfigUnavailable);
        await Assert.That(escapeWarning.Value.Message).Contains("outside the allowed base directory");

        // Missing config fails closed without touching disk.
        manager.GetSetting("reader.config")!.SetPendingValue(SettingValue.String("configs/missing.json"));
        manager.ApplyChanges();
        bool missing = manager.ReadOnly.TryLoadReferencedJsonConfig(
            "reader.config",
            StoreTestJsonContext.Default.SampleExternalConfig,
            out _,
            out SettingsLoadWarning? missingWarning);
        await Assert.That(missing).IsFalse();
        await Assert.That(missingWarning!.Value.Kind).IsEqualTo(SettingsLoadWarningKind.ExternalConfigUnavailable);
        await Assert.That(missingWarning.Value.Message).Contains("not found");

        // Size and depth limits apply to store-served external configs.
        manager.GetSetting("reader.config")!.SetPendingValue(SettingValue.String("configs/big.json"));
        manager.ApplyChanges();
        bool tooBig = manager.ReadOnly.TryLoadReferencedJsonConfig(
            "reader.config",
            StoreTestJsonContext.Default.SampleExternalConfig,
            out _,
            out SettingsLoadWarning? bigWarning);
        await Assert.That(tooBig).IsFalse();
        await Assert.That(bigWarning!.Value.Message).Contains(SettingsLimits.MaxFileSize.Key);

        manager.GetSetting("reader.config")!.SetPendingValue(SettingValue.String("configs/deep.json"));
        manager.ApplyChanges();
        bool tooDeep = manager.ReadOnly.TryLoadReferencedJsonConfig(
            "reader.config",
            StoreTestJsonContext.Default.SampleExternalConfig,
            out _,
            out SettingsLoadWarning? deepWarning);
        await Assert.That(tooDeep).IsFalse();
        await Assert.That(deepWarning!.Value.Message).Contains(SettingsLimits.MaxJsonDepth.Key);

        // SetExternalConfig itself rejects traversal and rooted paths.
        _ = Assert.Throws<ArgumentException>(() => store.SetExternalConfig("../escape.json", "{}"));
        _ = Assert.Throws<ArgumentException>(() => store.SetExternalConfig("/abs.json", "{}"));
    }

    [Test]
    public async Task MemorySettingsStoreExternalPathNormalizationHandlesValidAndInvalidForms()
    {
        MemorySettingsStore store = new();
        store.SetExternalConfig(@"configs\nested\..\reader.json", """{"Name": "Normalized", "Retries": 2}""");

        await Assert.That(store.TryReadExternalConfig(
            "configs/./sub/../reader.json",
            4096,
            out SettingsStoreReadResult found,
            out string? error)).IsTrue();
        await Assert.That(error).IsNull();
        await Assert.That(found.Kind).IsEqualTo(SettingsStoreReadKind.Found);

        string[] invalidPaths = ["", "   ", "a\nb.json", "C:foo.json", "foo:ads.json", ".", "a/.."];
        foreach (string badPath in invalidPaths)
        {
            _ = Assert.Throws<ArgumentException>(() => store.SetExternalConfig(badPath, "{}"));
            await Assert.That(store.TryReadExternalConfig(badPath, 4096, out _, out string? badError)).IsTrue();
            await Assert.That(badError).IsNotNull();
        }
    }

    #endregion

    #region FileSettingsStore contract and filename validation

    [Test, Property("Card", "TEST-SETTING-STORE-CONTRACT")]
    public async Task FileSettingsStoreIsLazyBoundedValidatesFileNamesAndCleansOnlyOwnTempFiles()
    {
        using SettingsTempFolder parent = new();
        string nestedFolder = parent.Combine("lazy-folder");
        FileSettingsStore store = new(nestedFolder, TestLayout.Default);

        // Construction and reads do not create the directory.
        await Assert.That(Directory.Exists(nestedFolder)).IsFalse();
        await Assert.That(store.ListGroupFiles()).IsEmpty();
        await Assert.That(store.GroupFileExists("app.json")).IsFalse();
        await Assert.That(store.ReadGroupFile("app.json", 1024).Kind).IsEqualTo(SettingsStoreReadKind.NotFound);
        await Assert.That(store.ReadOwnedManifest(1024).Kind).IsEqualTo(SettingsStoreReadKind.NotFound);
        await Assert.That(Directory.Exists(nestedFolder)).IsFalse();

        // Manager wired via FileSettingsStore exposes Layout and StoragePath identically to path+layout constructor.
        using (SettingsManager manager = new(store))
        {
            await Assert.That(manager.Store).IsSameReferenceAs(store);
            await Assert.That(manager.StoragePath).IsEqualTo(nestedFolder);
            await Assert.That(manager.Layout).IsSameReferenceAs(TestLayout.Default);

            SettingsRegistrar registrar = new(manager);
            registrar.RegisterStringSetting("app.name", "Name", "app", "default");
            manager.GetSetting("app.name")!.SetPendingValue(SettingValue.String("persisted"));
            manager.ApplyChanges();
            manager.Save();
        }

        // Bounded read returns TooLarge when cap is smaller than file size.
        SettingsStoreReadResult found = store.ReadGroupFile("app.json", 4096);
        await Assert.That(found.Kind).IsEqualTo(SettingsStoreReadKind.Found);
        SettingsStoreReadResult tooLarge = store.ReadGroupFile("app.json", 4);
        await Assert.That(tooLarge.Kind).IsEqualTo(SettingsStoreReadKind.TooLarge);

        // CleanupTempFiles deletes only 32-hex *.json.<id>.tmp leftovers, preserving foreign .tmp files.
        string ownTemp = Path.Combine(nestedFolder, "app.json.0123456789abcdef0123456789abcdef.tmp");
        string foreignTemp = Path.Combine(nestedFolder, "notes.json.tmp");
        File.WriteAllText(ownTemp, "leftover");
        File.WriteAllText(foreignTemp, "user");

        ISettingsStoreLock writeLock = store.AcquireWriteLock(LimitValue.Of(500));
        try
        {
            writeLock.CleanupTempFiles();
            writeLock.Commit();
        }
        finally
        {
            writeLock.Dispose();
            writeLock.Dispose();
        }

        await Assert.That(File.Exists(ownTemp)).IsFalse();
        await Assert.That(File.Exists(foreignTemp)).IsTrue();
        _ = Assert.Throws<ObjectDisposedException>(() => writeLock.ListGroupFiles());

        // Invalid group file names are refused on both stores.
        MemorySettingsStore memoryStore = new();
        string[] invalidNames =
        [
            "",
            "   ",
            ".json",
            "app.txt",
            "../app.json",
            "sub/app.json",
            "sub\\app.json",
            "a\0.json",
        ];
        foreach (string bad in invalidNames)
        {
            _ = Assert.Throws<ArgumentException>(() => store.GroupFileExists(bad));
            _ = Assert.Throws<ArgumentException>(() => store.ReadGroupFile(bad, 1024));
            _ = Assert.Throws<ArgumentException>(() => memoryStore.GroupFileExists(bad));
            _ = Assert.Throws<ArgumentException>(() => memoryStore.SetGroupFile(bad, "{}"));
        }
    }

    [Test]
    [Arguments("a\nforeign.json")]
    [Arguments("a\r.json")]
    [Arguments("a\t.json")]
    [Arguments("a\x1b.json")]
    [Arguments("a\u0085.json")]
    [Arguments("C:app.json")]
    public async Task ValidateGroupFileNameRejectsControlCharactersAndDriveColons(string badName)
    {
        MemorySettingsStore memoryStore = new();
        using SettingsTempFolder folder = new();
        FileSettingsStore fileStore = new(folder.Path, TestLayout.Default);

        _ = Assert.Throws<ArgumentException>(() => memoryStore.GroupFileExists(badName));
        _ = Assert.Throws<ArgumentException>(() => memoryStore.SetGroupFile(badName, "{}"));
        _ = Assert.Throws<ArgumentException>(() => fileStore.GroupFileExists(badName));
        _ = Assert.Throws<ArgumentException>(() => fileStore.ReadGroupFile(badName, 1024));
        await Assert.That(fileStore.ListGroupFiles()).IsEmpty();
    }

    [Test]
    public async Task FileSettingsStoreWithEmptyOrInvalidStoragePathNeverReadsOutsideStorage()
    {
        FileSettingsStore empty = new(string.Empty, TestLayout.Default);
        await Assert.That(empty.GroupFileExists("app.json")).IsFalse();
        await Assert.That(empty.ListGroupFiles()).IsEmpty();
        await Assert.That(empty.ReadGroupFile("app.json", 1024).Kind).IsEqualTo(SettingsStoreReadKind.NotFound);
        await Assert.That(empty.ReadOwnedManifest(1024).Kind).IsEqualTo(SettingsStoreReadKind.NotFound);

        FileSettingsStore invalid = new("bad\0folder", TestLayout.Default);
        _ = Assert.Throws<PersistenceSettingsException>(() => invalid.ReadGroupFile("app.json", 1024));
        _ = Assert.Throws<PersistenceSettingsException>(() => invalid.ReadOwnedManifest(1024));
    }

    [Test]
    public async Task FileSettingsStoreGuardsAsyncCancelAndMissingDelete()
    {
        using SettingsTempFolder folder = new();
        FileSettingsStore store = new(folder.Path, TestLayout.Default);

        _ = Assert.Throws<ArgumentNullException>(
            () => _ = new FileSettingsStore(null!, TestLayout.Default)); // null under test
        _ = Assert.Throws<ArgumentNullException>(
            () => _ = new FileSettingsStore(folder.Path, null!)); // null under test
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => store.ReadGroupFile("app.json", 0));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => store.ReadOwnedManifest(-1));

        using CancellationTokenSource canceled = new();
        canceled.Cancel();
        _ = await Assert.ThrowsAsync<OperationCanceledException>(
            async () => await store.AcquireWriteLockAsync(LimitValue.Of(200), canceled.Token));

        using ISettingsStoreLock writeLock = await store.AcquireWriteLockAsync(LimitValue.Of(200));
        writeLock.DeleteGroupFile("missing.json");
        writeLock.Commit();
        await Assert.That(store.GroupFileExists("missing.json")).IsFalse();
    }

    #endregion

    #region Custom store pluggability, defense-in-depth, and fault isolation

    [Test, Property("Card", "TEST-SETTING-STORE-CONTRACT")]
    public async Task CustomStoreWorksWithNullStorageLabelSkipsVanishedFilesAndMapsIoFailures()
    {
        CustomFaultingStore custom = new();
        using SettingsManager manager = new(custom);
        await Assert.That(manager.StoragePath).IsNull();
        await Assert.That(manager.Layout).IsNull();

        SettingsRegistrar registrar = new(manager);
        registrar.RegisterStringSetting("app.v", "V", "app", "default");
        registrar.RegisterStringSetting("reader.cfg", "Cfg", "reader", "external.json");

        // Vanished file reported by ListGroupFiles but returning NotFound on ReadGroupFile produces zero warnings.
        custom.VanishOnRead = true;
        IReadOnlyList<SettingsLoadWarning> vanishWarnings = manager.Load();
        await Assert.That(vanishWarnings).IsEmpty();
        custom.VanishOnRead = false;

        // Save, SaveChanged, SaveChangedAsync, and Unset work even when StorageLabel is null.
        manager.GetSetting("app.v")!.SetPendingValue(SettingValue.String("custom"));
        manager.ApplyChanges();
        manager.Save();
        await Assert.That(custom.Inner.GroupFileExists("app.json")).IsTrue();

        // Custom store without TryReadExternalConfig fails closed with ExternalConfigUnavailable.
        bool externalLoaded = manager.ReadOnly.TryLoadReferencedJsonConfig(
            "reader.cfg",
            StoreTestJsonContext.Default.SampleExternalConfig,
            out _,
            out SettingsLoadWarning? unsupportedWarning);
        await Assert.That(externalLoaded).IsFalse();
        await Assert.That(unsupportedWarning!.Value.Kind).IsEqualTo(SettingsLoadWarningKind.ExternalConfigUnavailable);
        await Assert.That(unsupportedWarning.Value.Message).Contains("does not support loading external configuration");

        // I/O and access-denied faults map cleanly to PersistenceSettingsException.
        custom.NextFailure = new IOException("simulated disk failure");
        _ = Assert.Throws<PersistenceSettingsException>(() => manager.Load());

        custom.NextFailure = new UnauthorizedAccessException("simulated denial");
        _ = Assert.Throws<PersistenceSettingsException>(manager.Save);

        custom.NextFailure = new IOException("simulated async failure");
        _ = await Assert.ThrowsAsync<PersistenceSettingsException>(
            async () => await manager.SaveChangedAsync(["app.v"]));

        // A GroupFileExists I/O fault during no-op pre-check (e.g. Unset) also maps cleanly to
        // PersistenceSettingsException rather than escaping raw.
        custom.NextFailure = new IOException("simulated existence failure");
        _ = Assert.Throws<PersistenceSettingsException>(() => manager.Unset("app.v"));

        custom.NextFailure = null;
        await Assert.That(manager.Unset("app.v")).IsTrue();
        await Assert.That(custom.Inner.GroupFileExists("app.json")).IsFalse();
    }

    [Test]
    public async Task SettingsManagerEnforcesMaxFileSizeWhenCustomStoreIgnoresMaxBytes()
    {
        UnboundedCustomStore custom = new();
        string bigGroup = Invariant($"{{\"app.v\": \"{new string('x', 1500)}\"}}");
        custom.Inner.SetGroupFile("app.json", bigGroup);

        SettingsLimitValues tight = SettingsLimitValues.Default with
        {
            MaxFileSize = LimitValue.Of(1024),
        };
        using SettingsManager manager = new(custom, tight);
        SettingsRegistrar registrar = new(manager);
        registrar.RegisterStringSetting("app.v", "V", "app", "default");

        IReadOnlyList<SettingsLoadWarning> warnings = manager.Load();
        await Assert.That(warnings.Any(w => w.Kind == SettingsLoadWarningKind.FileTooLarge
            && w.Message.Contains(SettingsLimits.MaxFileSize.Key, StringComparison.Ordinal))).IsTrue();

        manager.GetSetting("app.v")!.SetPendingValue(SettingValue.String("new"));
        manager.ApplyChanges();

        PersistenceSettingsException? saveError = Assert.Throws<PersistenceSettingsException>(manager.Save);
        await Assert.That(saveError!.Message).Contains(SettingsLimits.MaxFileSize.Key);

        PersistenceSettingsException? mergeError = Assert.Throws<PersistenceSettingsException>(
            () => manager.SaveChanged(["app.v"]));
        await Assert.That(mergeError!.Message).Contains(SettingsLimits.MaxFileSize.Key);

        // Oversized manifest returned as Found also aborts Save naming settings.maxFileSize.
        custom.Inner.RemoveGroupFile("app.json");
        custom.Inner.SetOwnedManifest(Encoding.UTF8.GetBytes(new string('a', 1500)));
        PersistenceSettingsException? manifestError = Assert.Throws<PersistenceSettingsException>(manager.Save);
        await Assert.That(manifestError!.Message).Contains(SettingsLimits.MaxFileSize.Key);
    }

    [Test]
    public async Task CustomStoreExternalConfigMapsIoErrorsRejectsNullRootAndEnforcesSizeDefenseInDepth()
    {
        ExternalConfigCustomStore custom = new();
        SettingsLimitValues tight = SettingsLimitValues.Default with
        {
            MaxFileSize = LimitValue.Of(1024),
        };
        using SettingsManager manager = new(custom, tight);
        SettingsRegistrar registrar = new(manager);
        registrar.RegisterStringSetting("reader.cfg", "Cfg", "reader", "cfg.json");

        custom.NextFailure = new IOException("simulated read failure");
        bool ioLoaded = manager.ReadOnly.TryLoadReferencedJsonConfig(
            "reader.cfg",
            StoreTestJsonContext.Default.SampleExternalConfig,
            out _,
            out SettingsLoadWarning? ioWarning);
        await Assert.That(ioLoaded).IsFalse();
        await Assert.That(ioWarning!.Value.Message).Contains("Failed to read");

        custom.NextFailure = new UnauthorizedAccessException("simulated access denial");
        bool deniedLoaded = manager.ReadOnly.TryLoadReferencedJsonConfig(
            "reader.cfg",
            StoreTestJsonContext.Default.SampleExternalConfig,
            out _,
            out SettingsLoadWarning? deniedWarning);
        await Assert.That(deniedLoaded).IsFalse();
        await Assert.That(deniedWarning!.Value.Message).Contains("Access denied");

        custom.NextFailure = null;
        custom.Payload = Encoding.UTF8.GetBytes("null");
        bool nullLoaded = manager.ReadOnly.TryLoadReferencedJsonConfig(
            "reader.cfg",
            StoreTestJsonContext.Default.SampleExternalConfig,
            out _,
            out SettingsLoadWarning? nullWarning);
        await Assert.That(nullLoaded).IsFalse();
        await Assert.That(nullWarning!.Value.Message).Contains("null result");

        custom.Payload = Encoding.UTF8.GetBytes(Invariant($"{{\"Name\": \"{new string('a', 1500)}\", \"Retries\": 1}}"));
        bool bigLoaded = manager.ReadOnly.TryLoadReferencedJsonConfig(
            "reader.cfg",
            StoreTestJsonContext.Default.SampleExternalConfig,
            out _,
            out SettingsLoadWarning? bigWarning);
        await Assert.That(bigLoaded).IsFalse();
        await Assert.That(bigWarning!.Value.Message).Contains(SettingsLimits.MaxFileSize.Key);
    }

    [Test]
    public async Task SettingsManagerAndFactoryRejectNullStore()
    {
        _ = Assert.Throws<ArgumentNullException>(
            () => _ = new SettingsManager((ISettingsStore)null!)); // null under test
        _ = Assert.Throws<ArgumentNullException>(
            () => _ = new SettingsManager((ISettingsStore)null!, SettingsLimitValues.Default)); // null under test
        _ = Assert.Throws<ArgumentNullException>(
            () => _ = SettingsManagerFactory.Create((ISettingsStore)null!)); // null under test
        await Assert.That(SettingsLimitValues.Default).IsNotNull();
    }

    #endregion

    #region Test helpers

    /// <summary>Sample external configuration payload for store-backed referenced config tests.</summary>
    internal sealed class SampleExternalConfig
    {
        /// <summary>Display name.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>Retry count.</summary>
        public int Retries { get; set; }
    }

    /// <summary>Source-generated AOT JSON context for <see cref="SampleExternalConfig"/>.</summary>
    [JsonSerializable(typeof(SampleExternalConfig))]
    internal sealed partial class StoreTestJsonContext : JsonSerializerContext;

    /// <summary>Custom store with null <see cref="StorageLabel"/> and injectable faults.</summary>
    private sealed class CustomFaultingStore : ISettingsStore
    {
        /// <summary>Underlying in-memory store.</summary>
        internal MemorySettingsStore Inner { get; } = new(storageLabel: null);

        /// <summary>When <see langword="true"/>, <see cref="ListGroupFiles"/> includes a file that vanishes on
        /// read.</summary>
        internal bool VanishOnRead { get; set; }

        /// <summary>Optional exception thrown on the next read or lock acquisition.</summary>
        internal Exception? NextFailure { get; set; }

        /// <inheritdoc/>
        public string? StorageLabel => null;

        /// <inheritdoc/>
        public bool GroupFileExists(string fileName)
        {
            _ThrowIfFault();
            return Inner.GroupFileExists(fileName);
        }

        /// <inheritdoc/>
        public IReadOnlyList<string> ListGroupFiles()
        {
            _ThrowIfFault();
            if (VanishOnRead)
            {
                return ["vanished.json"];
            }

            return Inner.ListGroupFiles();
        }

        /// <inheritdoc/>
        public SettingsStoreReadResult ReadGroupFile(string fileName, long maxBytes)
        {
            _ThrowIfFault();
            if (VanishOnRead && string.Equals(fileName, "vanished.json", StringComparison.OrdinalIgnoreCase))
            {
                return SettingsStoreReadResult.NotFound;
            }

            return Inner.ReadGroupFile(fileName, maxBytes);
        }

        /// <inheritdoc/>
        public SettingsStoreReadResult ReadOwnedManifest(long maxBytes)
        {
            _ThrowIfFault();
            return Inner.ReadOwnedManifest(maxBytes);
        }

        /// <inheritdoc/>
        public ISettingsStoreLock AcquireWriteLock(LimitValue timeout)
        {
            _ThrowIfFault();
            return Inner.AcquireWriteLock(timeout);
        }

        /// <inheritdoc/>
        public ValueTask<ISettingsStoreLock> AcquireWriteLockAsync(
            LimitValue timeout,
            CancellationToken cancellationToken = default)
        {
            _ThrowIfFault();
            return Inner.AcquireWriteLockAsync(timeout, cancellationToken);
        }

        /// <summary>Throws <see cref="NextFailure"/> when configured.</summary>
        private void _ThrowIfFault()
        {
            if (NextFailure is not null)
            {
                throw NextFailure;
            }
        }
    }

    /// <summary>Custom store that ignores <c>maxBytes</c> to verify defense-in-depth size enforcement.</summary>
    private sealed class UnboundedCustomStore : ISettingsStore
    {
        /// <summary>Underlying in-memory store.</summary>
        internal MemorySettingsStore Inner { get; } = new("unbounded-custom");

        /// <inheritdoc/>
        public string? StorageLabel => Inner.StorageLabel;

        /// <inheritdoc/>
        public bool GroupFileExists(string fileName) => Inner.GroupFileExists(fileName);

        /// <inheritdoc/>
        public IReadOnlyList<string> ListGroupFiles() => Inner.ListGroupFiles();

        /// <inheritdoc/>
        public SettingsStoreReadResult ReadGroupFile(string fileName, long maxBytes) =>
            Inner.ReadGroupFile(fileName, long.MaxValue);

        /// <inheritdoc/>
        public SettingsStoreReadResult ReadOwnedManifest(long maxBytes) =>
            Inner.ReadOwnedManifest(long.MaxValue);

        /// <inheritdoc/>
        public ISettingsStoreLock AcquireWriteLock(LimitValue timeout) =>
            new UnboundedLock(Inner.AcquireWriteLock(timeout));

        /// <inheritdoc/>
        public async ValueTask<ISettingsStoreLock> AcquireWriteLockAsync(
            LimitValue timeout,
            CancellationToken cancellationToken = default) =>
            new UnboundedLock(await Inner.AcquireWriteLockAsync(timeout, cancellationToken).ConfigureAwait(false));

        /// <summary>Lock wrapper forwarding reads with <see cref="long.MaxValue"/>.</summary>
        private sealed class UnboundedLock(ISettingsStoreLock inner) : ISettingsStoreLock
        {
            /// <inheritdoc/>
            public IReadOnlyList<string> ListGroupFiles() => inner.ListGroupFiles();

            /// <inheritdoc/>
            public SettingsStoreReadResult ReadGroupFile(string fileName, long maxBytes) =>
                inner.ReadGroupFile(fileName, long.MaxValue);

            /// <inheritdoc/>
            public SettingsStoreReadResult ReadOwnedManifest(long maxBytes) =>
                inner.ReadOwnedManifest(long.MaxValue);

            /// <inheritdoc/>
            public void WriteGroupFile(string fileName, ReadOnlyMemory<byte> utf8Json) =>
                inner.WriteGroupFile(fileName, utf8Json);

            /// <inheritdoc/>
            public void DeleteGroupFile(string fileName) => inner.DeleteGroupFile(fileName);

            /// <inheritdoc/>
            public void WriteOwnedManifest(ReadOnlyMemory<byte> utf8Content) =>
                inner.WriteOwnedManifest(utf8Content);

            /// <inheritdoc/>
            public void CleanupTempFiles() => inner.CleanupTempFiles();

            /// <inheritdoc/>
            public void Commit() => inner.Commit();

            /// <inheritdoc/>
            public void Dispose() => inner.Dispose();
        }
    }

    /// <summary>Custom store serving programmable external config payloads and faults.</summary>
    private sealed class ExternalConfigCustomStore : ISettingsStore
    {
        /// <summary>Underlying in-memory store.</summary>
        private readonly MemorySettingsStore _Inner = new("ext-custom");

        /// <summary>Optional exception thrown by <see cref="TryReadExternalConfig"/>.</summary>
        internal Exception? NextFailure { get; set; }

        /// <summary>Raw payload returned as <see cref="SettingsStoreReadKind.Found"/> ignoring
        /// <c>maxBytes</c>.</summary>
        internal byte[] Payload { get; set; } = [];

        /// <inheritdoc/>
        public string? StorageLabel => _Inner.StorageLabel;

        /// <inheritdoc/>
        public bool GroupFileExists(string fileName) => _Inner.GroupFileExists(fileName);

        /// <inheritdoc/>
        public IReadOnlyList<string> ListGroupFiles() => _Inner.ListGroupFiles();

        /// <inheritdoc/>
        public SettingsStoreReadResult ReadGroupFile(string fileName, long maxBytes) =>
            _Inner.ReadGroupFile(fileName, maxBytes);

        /// <inheritdoc/>
        public SettingsStoreReadResult ReadOwnedManifest(long maxBytes) =>
            _Inner.ReadOwnedManifest(maxBytes);

        /// <inheritdoc/>
        public bool TryReadExternalConfig(
            string path,
            long maxBytes,
            out SettingsStoreReadResult result,
            out string? error)
        {
            if (NextFailure is not null)
            {
                throw NextFailure;
            }

            result = SettingsStoreReadResult.Found(Payload);
            error = null;
            return true;
        }

        /// <inheritdoc/>
        public ISettingsStoreLock AcquireWriteLock(LimitValue timeout) => _Inner.AcquireWriteLock(timeout);

        /// <inheritdoc/>
        public ValueTask<ISettingsStoreLock> AcquireWriteLockAsync(
            LimitValue timeout,
            CancellationToken cancellationToken = default) =>
            _Inner.AcquireWriteLockAsync(timeout, cancellationToken);
    }

    #endregion
}
