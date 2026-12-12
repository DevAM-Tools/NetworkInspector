// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing.Tests;

/// <summary>Standalone consent stores (<see cref="MemoryLicenseConsentStore"/>, <see cref="FileLicenseConsentStore"/>)
/// and <see cref="LicenseConsentGate"/> state transitions, concurrency, and symlink safety.</summary>
internal sealed class LicenseConsentTests
{
    /// <summary>A valid sample inventory.</summary>
    private static LicenseInventory _SampleInventory() =>
        new([new LicenseEntry(LicenseEntryKind.Component, "Lib", "1.0.0", "MIT", "Copyright (c) Dev", "MIT text",
            "https://example.org/lib", null)]);

    [Test]
    public async Task EmptyInventoryStartsClosedUntilExplicitlyAccepted()
    {
        MemoryLicenseConsentStore store = new();
        LicenseConsentGate gate = new(LicenseInventory.Empty, store);

        await Assert.That(gate.State).IsEqualTo(LicenseConsentState.Closed);
        await Assert.That(gate.IsAccepted).IsFalse();

        bool ok = gate.TryAccept(gate.Hash!, out LicenseConsentOutcome? outcome, out LicenseConsentFailure? failure);

        await Assert.That(ok).IsTrue();
        await Assert.That(failure).IsNull();
        await Assert.That(outcome!.State).IsEqualTo(LicenseConsentState.Accepted);
        await Assert.That(outcome.OpenedNow).IsTrue();
        await Assert.That(gate.IsAccepted).IsTrue();
    }

    [Test, Property("Card", "TEST-LICENSING-CONSENT-GATE")]
    public async Task WriteFailureTransitionsToAcceptedThisRunOnlyAndPromotesOnRefresh()
    {
        MemoryLicenseConsentStore store = new() { SimulatedWriteFailure = "Disk full." };
        LicenseInventory inventory = _SampleInventory();
        LicenseConsentGate gate = new(inventory, store);
        int openedCount = 0;
        gate.Opened += (_, _) => Interlocked.Increment(ref openedCount);

        bool accepted = gate.TryAccept(gate.Hash!, out LicenseConsentOutcome? outcome, out _);

        await Assert.That(accepted).IsTrue();
        await Assert.That(outcome!.State).IsEqualTo(LicenseConsentState.AcceptedThisRunOnly);
        await Assert.That(outcome.MarkerProblem).IsEqualTo("Disk full.");
        await Assert.That(outcome.OpenedNow).IsTrue();
        await Assert.That(Volatile.Read(ref openedCount)).IsEqualTo(1);

        // Fresh gate starts Closed because nothing was persisted.
        LicenseConsentGate fresh = new(inventory, store);
        await Assert.That(fresh.State).IsEqualTo(LicenseConsentState.Closed);

        // Another process persists the marker; Refresh promotes AcceptedThisRunOnly to Accepted without firing Opened
        // twice.
        store.SimulatedWriteFailure = null;
        await Assert.That(store.TryWriteMarker(gate.Hash!, LicenseConsentGate.FormatMarkerContent(gate.Hash!), out _))
            .IsTrue();
        bool promoted = gate.Refresh();

        await Assert.That(promoted).IsTrue();
        await Assert.That(gate.State).IsEqualTo(LicenseConsentState.Accepted);
        await Assert.That(gate.MarkerProblem).IsNull();
        await Assert.That(Volatile.Read(ref openedCount)).IsEqualTo(1);
    }

    [Test]
    public async Task BrokenGateRefusesEveryAcceptance()
    {
        MemoryLicenseConsentStore store = new();
        LicenseConsentGate gate = LicenseConsentGate.CreateBroken("Resource missing.", store);

        await Assert.That(gate.Hash).IsNull();
        await Assert.That(gate.Inventory).IsNull();
        bool accepted = gate.TryAccept(LicenseHash.Compute(LicenseInventory.Empty.Entries),
            out LicenseConsentOutcome? outcome, out LicenseConsentFailure? failure);

        await Assert.That(accepted).IsFalse();
        await Assert.That(outcome).IsNull();
        await Assert.That(failure!.Code).IsEqualTo(LicenseConsentFailureCode.InventoryBroken);
        await Assert.That(gate.State).IsEqualTo(LicenseConsentState.Broken);
        await Assert.That(gate.Refresh()).IsFalse();
    }

    [Test]
    public async Task InvalidAndMismatchedHashesAreRefused()
    {
        MemoryLicenseConsentStore store = new();
        LicenseConsentGate gate = new(_SampleInventory(), store);

        bool invalid = gate.TryAccept("NOT-A-HASH", out _, out LicenseConsentFailure? invalidFailure);
        bool mismatch = gate.TryAccept(new string('0', 64), out _, out LicenseConsentFailure? mismatchFailure);

        await Assert.That(invalid).IsFalse();
        await Assert.That(invalidFailure!.Code).IsEqualTo(LicenseConsentFailureCode.InvalidHash);
        await Assert.That(mismatch).IsFalse();
        await Assert.That(mismatchFailure!.Code).IsEqualTo(LicenseConsentFailureCode.HashMismatch);
        await Assert.That(gate.State).IsEqualTo(LicenseConsentState.Closed);
    }

    [Test, Property("Card", "TEST-LICENSING-CONSENT-GATE")]
    public async Task OpenedEventAndStoreIoRunOutsideInternalLocks()
    {
        ReentrantCheckStore store = new();
        LicenseConsentGate gate = new(_SampleInventory(), store);
        store.Gate = gate;
        bool readStateInsideEvent = false;
        gate.Opened += (_, _) =>
        {
            // Probe gate.State from a second thread: System.Threading.Lock is re-entrant on the owning thread,
            // so only a distinct thread proves the lock is not held during Opened dispatch.
            readStateInsideEvent = _TryReadStateFromOtherThread(gate, out LicenseConsentState state)
                && state == LicenseConsentState.Accepted;
        };

        bool ok = gate.TryAccept(gate.Hash!, out _, out _);

        await Assert.That(ok).IsTrue();
        await Assert.That(store.CheckedStateInsideWrite).IsTrue();
        await Assert.That(readStateInsideEvent).IsTrue();
    }

    [Test]
    public async Task RefreshOpenedNotificationRunsOutsideInternalLocks()
    {
        MemoryLicenseConsentStore store = new();
        LicenseConsentGate gate = new(_SampleInventory(), store);
        string hash = gate.Hash!;
        bool readStateOnOtherThread = false;
        gate.Opened += (_, _) =>
        {
            readStateOnOtherThread = _TryReadStateFromOtherThread(gate, out LicenseConsentState state)
                && state == LicenseConsentState.Accepted;
        };

        _ = store.TryWriteMarker(hash, LicenseConsentGate.FormatMarkerContent(hash), out _);
        bool refreshed = gate.Refresh();

        await Assert.That(refreshed).IsTrue();
        await Assert.That(readStateOnOtherThread).IsTrue();
    }

    [Test, Property("Card", "TEST-LICENSING-CONSENT-GATE")]
    public async Task ThrowingOpenedObserverDoesNotSkipLaterObserversOrAbortAcceptOrRefresh()
    {
        MemoryLicenseConsentStore acceptStore = new();
        LicenseConsentGate acceptGate = new(_SampleInventory(), acceptStore);
        int secondAcceptCalls = 0;
        acceptGate.Opened += (_, _) => throw new InvalidOperationException("first observer boom");
        acceptGate.Opened += (_, _) => secondAcceptCalls++;

        bool accepted = acceptGate.TryAccept(acceptGate.Hash!, out LicenseConsentOutcome? outcome, out _);
        bool acceptedAgain = acceptGate.TryAccept(acceptGate.Hash!, out LicenseConsentOutcome? repeatOutcome, out _);

        await Assert.That(accepted).IsTrue();
        await Assert.That(outcome!.State).IsEqualTo(LicenseConsentState.Accepted);
        await Assert.That(outcome.OpenedNow).IsTrue();
        await Assert.That(acceptedAgain).IsTrue();
        await Assert.That(repeatOutcome!.OpenedNow).IsFalse();
        await Assert.That(secondAcceptCalls).IsEqualTo(1);

        MemoryLicenseConsentStore refreshStore = new();
        LicenseConsentGate refreshGate = new(_SampleInventory(), refreshStore);
        int secondRefreshCalls = 0;
        refreshGate.Opened += (_, _) => throw new InvalidOperationException("refresh observer boom");
        refreshGate.Opened += (_, _) => secondRefreshCalls++;
        _ = refreshStore.TryWriteMarker(
            refreshGate.Hash!,
            LicenseConsentGate.FormatMarkerContent(refreshGate.Hash!),
            out _);

        bool refreshed = refreshGate.Refresh();

        await Assert.That(refreshed).IsTrue();
        await Assert.That(refreshGate.State).IsEqualTo(LicenseConsentState.Accepted);
        await Assert.That(secondRefreshCalls).IsEqualTo(1);
    }

    [Test, Property("Card", "TEST-LICENSING-FILE-STORE")]
    public async Task RelativeConsentRootIsNormalizedAtConstruction()
    {
        string relative = Path.Combine("consent-rel-check", "nested");
        string expectedRoot = Path.GetFullPath(relative);
        string hash = LicenseHash.Compute(_SampleInventory().Entries);

        FileLicenseConsentStore store = new(relative);

        await Assert.That(Path.IsPathFullyQualified(store.RootFolder)).IsTrue();
        await Assert.That(store.RootFolder).IsEqualTo(expectedRoot);
        await Assert.That(Path.IsPathFullyQualified(store.MarkerPath(hash))).IsTrue();
        await Assert.That(store.MarkerPath(hash)).StartsWith(expectedRoot);
    }

    [Test, Property("Card", "TEST-LICENSING-CONSENT-GATE")]
    public async Task LosingConcurrentWriteDoesNotOverwriteAcceptedMarkerProblem()
    {
        using RacyWriteStore store = new();
        LicenseConsentGate gate = new(_SampleInventory(), store);

        Task<bool> first = Task.Run(() => gate.TryAccept(gate.Hash!, out _, out _));
        Task<bool> second = Task.Run(() => gate.TryAccept(gate.Hash!, out _, out _));
        bool[] results = await Task.WhenAll(first, second);

        await Assert.That(results.All(static item => item)).IsTrue();
        await Assert.That(gate.State).IsEqualTo(LicenseConsentState.Accepted);
        await Assert.That(gate.MarkerProblem).IsNull();
    }

    [Test]
    public async Task FileStorePersistsReplacesDamagedAndPreservesOtherFiles()
    {
        DirectoryInfo folder = TestRunTemp.CreateFolder("consent-file");
        try
        {
            FileLicenseConsentStore store = new(folder.FullName);
            string hash = LicenseHash.Compute(_SampleInventory().Entries);
            string foreign = Path.Join(folder.FullName, "notes.txt");
            await File.WriteAllTextAsync(foreign, "keep me");

            // Damaged marker is detected at startup and replaced on accept.
            await File.WriteAllTextAsync(store.MarkerPath(hash), new string('x', 200));
            LicenseConsentGate gate = new(_SampleInventory(), store);
            await Assert.That(gate.State).IsEqualTo(LicenseConsentState.Closed);
            await Assert.That(gate.InitialMarkerDamaged).IsTrue();

            bool accepted = gate.TryAccept(hash, out LicenseConsentOutcome? outcome, out _);

            await Assert.That(accepted).IsTrue();
            await Assert.That(outcome!.State).IsEqualTo(LicenseConsentState.Accepted);
            await Assert.That(await File.ReadAllTextAsync(store.MarkerPath(hash)))
                .IsEqualTo(string.Create(CultureInfo.InvariantCulture, $"sha256 {hash}\n"));
            await Assert.That(await File.ReadAllTextAsync(foreign)).IsEqualTo("keep me");
            await Assert.That(Directory.GetFiles(folder.FullName, "*.tmp")).IsEmpty();
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Test, Property("Card", "TEST-LICENSING-FILE-STORE")]
    public async Task FileStoreRefusesDirectoryJunctionAsRootFolder()
    {
        DirectoryInfo temp = TestRunTemp.CreateFolder("consent-link");
        string linkRoot = Path.Join(temp.FullName, "linked");
        try
        {
            string realTarget = Path.Join(temp.FullName, "real");
            _ = Directory.CreateDirectory(realTarget);
            await Assert.That(DirectoryLinkHelper.TryCreate(linkRoot, realTarget)).IsTrue();

            string hash = LicenseHash.Compute(_SampleInventory().Entries);
            foreach (string candidate in new[] { linkRoot, linkRoot + Path.DirectorySeparatorChar })
            {
                FileLicenseConsentStore store = new(candidate);
                bool wrote = store.TryWriteMarker(hash, LicenseConsentGate.FormatMarkerContent(hash),
                    out string? writeProblem);
                bool read = store.TryReadMarker(hash, LicenseConsentGate.MaxMarkerBytes, out _,
                    out string? readProblem);

                await Assert.That(wrote).IsFalse();
                await Assert.That(writeProblem!).Contains("symbolic link");
                await Assert.That(read).IsFalse();
                await Assert.That(readProblem!).Contains("symbolic link");
            }

            await Assert.That(Directory.GetFiles(realTarget)).IsEmpty();
        }
        finally
        {
            if (Directory.Exists(linkRoot))
            {
                Directory.Delete(linkRoot, recursive: false);
            }

            temp.Delete(recursive: true);
        }
    }

    [Test, Property("Card", "TEST-LICENSING-CONSENT-GATE")]
    public async Task GateRecordsInitialMarkerWarningOnUnreadableStorage()
    {
        UnreadableStore store = new();
        LicenseConsentGate gate = new(_SampleInventory(), store);

        await Assert.That(gate.State).IsEqualTo(LicenseConsentState.Closed);
        await Assert.That(gate.InitialMarkerWarning).IsEqualTo("Marker storage unreadable.");
    }

    /// <summary>Store whose reads always return a storage error to verify startup warning recording.</summary>
    private sealed class UnreadableStore : ILicenseConsentStore
    {
        public string StorageLabel => "unreadable";

        public bool TryReadMarker(string hash, int maxBytes, out LicenseMarkerReadResult result,
            [NotNullWhen(false)] out string? problem)
        {
            _ = hash;
            _ = maxBytes;
            result = LicenseMarkerReadResult.NotFound;
            problem = "Marker storage unreadable.";
            return false;
        }

        public bool TryWriteMarker(string hash, ReadOnlySpan<byte> content, [NotNullWhen(false)] out string? problem)
        {
            _ = hash;
            _ = content;
            problem = "Marker storage unreadable.";
            return false;
        }
    }

    [Test]
    public async Task FileStoreHandlesIntMaxValueAndExactByteBoundaries()
    {
        DirectoryInfo folder = TestRunTemp.CreateFolder("consent-bounds");
        try
        {
            FileLicenseConsentStore store = new(folder.FullName);
            string hash = LicenseHash.Compute(_SampleInventory().Entries);

            // Missing marker with int.MaxValue must neither overflow nor allocate.
            bool missingOk = store.TryReadMarker(hash, int.MaxValue, out LicenseMarkerReadResult missing, out _);
            await Assert.That(missingOk).IsTrue();
            await Assert.That(missing.Kind).IsEqualTo(LicenseMarkerReadKind.NotFound);

            byte[] content = LicenseConsentGate.FormatMarkerContent(hash);
            await Assert.That(store.TryWriteMarker(hash, content, out _)).IsTrue();

            // Valid 72-byte marker succeeds at int.MaxValue and exact length, and returns TooLarge at length - 1.
            bool maxOk = store.TryReadMarker(hash, int.MaxValue, out LicenseMarkerReadResult maxRead, out _);
            bool exactOk = store.TryReadMarker(hash, content.Length, out LicenseMarkerReadResult exactRead, out _);
            bool smallOk = store.TryReadMarker(hash, content.Length - 1, out LicenseMarkerReadResult smallRead, out _);

            await Assert.That(maxOk).IsTrue();
            await Assert.That(maxRead.Kind).IsEqualTo(LicenseMarkerReadKind.Found);
            await Assert.That(LicenseConsentGate.IsValidMarkerContent(hash, maxRead.Bytes!)).IsTrue();
            await Assert.That(exactOk).IsTrue();
            await Assert.That(exactRead.Kind).IsEqualTo(LicenseMarkerReadKind.Found);
            await Assert.That(smallOk).IsTrue();
            await Assert.That(smallRead.Kind).IsEqualTo(LicenseMarkerReadKind.TooLarge);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    /// <summary>Store that queries <see cref="LicenseConsentGate.State"/> during write to prove no lock is
    /// held.</summary>
    private sealed class ReentrantCheckStore : ILicenseConsentStore
    {
        private readonly MemoryLicenseConsentStore _Inner = new();
        internal LicenseConsentGate? Gate { get; set; }
        internal bool CheckedStateInsideWrite { get; private set; }
        public string StorageLabel => _Inner.StorageLabel;

        public bool TryReadMarker(string hash, int maxBytes, out LicenseMarkerReadResult result,
            [NotNullWhen(false)] out string? problem) =>
            _Inner.TryReadMarker(hash, maxBytes, out result, out problem);

        public bool TryWriteMarker(string hash, ReadOnlySpan<byte> content, [NotNullWhen(false)] out string? problem)
        {
            if (Gate is not null)
            {
                // Probe from a second thread so holding a re-entrant Lock during store I/O would time out.
                CheckedStateInsideWrite = _TryReadStateFromOtherThread(Gate, out LicenseConsentState state)
                    && state == LicenseConsentState.Closed;
            }

            return _Inner.TryWriteMarker(hash, content, out problem);
        }
    }

    /// <summary>Reads <see cref="LicenseConsentGate.State"/> on a dedicated worker thread with a bounded wait so
    /// re-entrant locks held on the calling thread are caught.</summary>
    private static bool _TryReadStateFromOtherThread(LicenseConsentGate gate, out LicenseConsentState state)
    {
        LicenseConsentState captured = default;
        using ManualResetEventSlim done = new(false);
        Thread worker = new(() =>
        {
            captured = gate.State;
            done.Set();
        })
        {
            IsBackground = true,
        };
        worker.Start();
        bool completed = done.Wait(TimeSpan.FromSeconds(2));
        state = captured;
        return completed;
    }

    /// <summary>Store whose first concurrent write succeeds while the second fails after the first finishes, testing
    /// that a late failure never sets <see cref="LicenseConsentGate.MarkerProblem"/> on an accepted gate.</summary>
    private sealed class RacyWriteStore : ILicenseConsentStore, IDisposable
    {
        private readonly Barrier _Entered = new(2);
        private readonly ManualResetEventSlim _WinnerFinished = new(false);
        private int _Calls;
        public string StorageLabel => "racy";

        public void Dispose()
        {
            _Entered.Dispose();
            _WinnerFinished.Dispose();
        }

        public bool TryReadMarker(string hash, int maxBytes, out LicenseMarkerReadResult result,
            [NotNullWhen(false)] out string? problem)
        {
            _ = hash;
            _ = maxBytes;
            result = LicenseMarkerReadResult.NotFound;
            problem = null;
            return true;
        }

        public bool TryWriteMarker(string hash, ReadOnlySpan<byte> content, [NotNullWhen(false)] out string? problem)
        {
            _ = hash;
            _ = content;
            int id = Interlocked.Increment(ref _Calls);
            _Entered.SignalAndWait();
            if (id == 1)
            {
                problem = null;
                _WinnerFinished.Set();
                return true;
            }

            _WinnerFinished.Wait();
            Thread.Sleep(25);
            problem = "Late transient failure";
            return false;
        }
    }
}
