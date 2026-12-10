// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing.Tests;

/// <summary>Requirement-trace test cards for the standalone licensing library and offline build collector.</summary>
internal sealed class LicensingSpecCardTests
{
    private static LicenseEntry _Entry(string name = "Lib", string version = "1.0.0",
        LicenseEntryKind kind = LicenseEntryKind.Component) =>
        new(kind, name, version, "MIT", "Copyright (c) Dev", "MIT text", "https://example.org/lib", null);

    [Test, Property("Card", "TEST-LICENSING-STANDALONE")]
    public async Task StandaloneBoundaryHasOnlyRuntimeReferencesAndNoInternalsVisibleTo()
    {
        string[] foreign = [.. typeof(LicenseInventory).Assembly.GetReferencedAssemblies()
            .Select(static reference => reference.Name ?? string.Empty)
            .Where(static name => !(name == "System" || name.StartsWith("System.", StringComparison.Ordinal)
                || name == "netstandard" || name == "mscorlib"))];
        string[] runtimeFriends = [.. typeof(LicenseInventory).Assembly
            .GetCustomAttributes<InternalsVisibleToAttribute>()
            .Select(static attribute => attribute.AssemblyName)];
        string[] buildFriends = [.. typeof(LicenseBuildCli).Assembly
            .GetCustomAttributes<InternalsVisibleToAttribute>()
            .Select(static attribute => attribute.AssemblyName)];
        long defaultBound = LicenseInventory.DefaultMaxInventoryBytes;

        await Assert.That(foreign).IsEmpty();
        await Assert.That(runtimeFriends).IsEmpty();
        await Assert.That(buildFriends).IsEmpty();
        await Assert.That(defaultBound).IsEqualTo(16L * 1024 * 1024);
    }

    [Test, Property("Card", "TEST-LICENSING-ENTRY-MODEL")]
    public async Task EntryModelEnforcesScalarBoundsControlBidiAndWebLinks()
    {
        string scalar256 = string.Concat(Enumerable.Repeat("\uD83D\uDE00", 256));
        bool valid = LicenseInventory.TryCreate([_Entry(scalar256) with { Text = "Line 1\r\n\tLine 2\n" }],
            out _, out string? validProblem);
        bool blankName = LicenseInventory.TryCreate([_Entry("   ")], out _, out string? blankProblem);
        bool bidiHolder = LicenseInventory.TryCreate([_Entry() with { Holder = "Bad\u202EHolder" }], out _,
            out string? bidiProblem);
        bool userInfoLink = LicenseInventory.TryCreate(
            [_Entry() with { Link = "https://user:pass@example.org/x" }], out _, out string? linkProblem);

        await Assert.That(valid).IsTrue().Because(validProblem ?? string.Empty);
        await Assert.That(blankName).IsFalse();
        await Assert.That(blankProblem!).Contains("name");
        await Assert.That(bidiHolder).IsFalse();
        await Assert.That(bidiProblem!).Contains("holder");
        await Assert.That(userInfoLink).IsFalse();
        await Assert.That(linkProblem!).Contains("link");
    }

    [Test, Property("Card", "TEST-LICENSING-INVENTORY-SET")]
    public async Task InventorySetSortsInUtf8ScalarOrderAndQueriesStructuredViews()
    {
        LicenseInventory left = new([_Entry("\uD83D\uDE00"), _Entry("\uE000") with { License = "Apache-2.0" }]);
        LicenseInventory right = new([_Entry("\uE000") with { License = "Apache-2.0" }, _Entry("Alpha")]);

        LicenseInventory merged = left.Merge(right);

        await Assert.That(merged.Entries.Select(static entry => entry.Name))
            .IsEquivalentTo(["Alpha", "\uE000", "\uD83D\uDE00"], CollectionOrdering.Matching);
        await Assert.That(merged.Summary()).IsEquivalentTo(
            [new LicenseSummaryItem("MIT", 2), new LicenseSummaryItem("Apache-2.0", 1)],
            CollectionOrdering.Matching);
        await Assert.That(merged.EntriesByKind(LicenseEntryKind.Component).Count).IsEqualTo(3);
        await Assert.That(merged.Filter("apache").Select(static entry => entry.Name))
            .IsEquivalentTo(["\uE000"], CollectionOrdering.Matching);
        await Assert.That(merged.Filter("   ").Count).IsEqualTo(3);
        await Assert.That(merged.Filter("MIT text")).IsEmpty();
    }

    [Test, Property("Card", "TEST-LICENSING-JSON-CODEC")]
    public async Task JsonCodecRoundTripsEnforcesBoundsAndSanitizesUntrustedErrors()
    {
        LicenseInventory source = new([_Entry("Z"), _Entry("A")]);
        using MemoryStream outStream = new();
        source.Write(outStream);
        byte[] bytes = outStream.ToArray();

        using NonSeekableStream exact = new(bytes);
        using NonSeekableStream over = new(bytes);
        bool ok = LicenseInventory.TryRead(exact, bytes.Length, out LicenseInventory? parsed, out _);
        bool tooBig = LicenseInventory.TryRead(over, bytes.Length - 1, out _, out string? bigProblem);

        string evilJson = "{\"formatVersion\":1,\"entries\":[{\"kind\":\"component\",\"name\":\"L\",\"version\":\"1\","
            + "\"license\":\"MIT\",\"holder\":\"H\",\"text\":\"T\",\"link\":null,\"requiredBy\":null,\""
            + new string('k', 260) + "\\u001b\\u202e\":1}]}";
        using MemoryStream evilStream = new(Encoding.UTF8.GetBytes(evilJson));
        bool evilOk = LicenseInventory.TryRead(evilStream, 100_000, out _, out string? evilProblem);

        await Assert.That(ok).IsTrue();
        await Assert.That(parsed!.Entries).IsEquivalentTo(source.Entries, CollectionOrdering.Matching);
        await Assert.That(tooBig).IsFalse();
        await Assert.That(bigProblem!).Contains("is larger than");
        await Assert.That(over.BytesConsumed).IsEqualTo(bytes.Length);
        await Assert.That(evilOk).IsFalse();
        string evilDetail = evilProblem!["The license inventory is not valid JSON: ".Length..];
        await Assert.That(evilDetail.EnumerateRunes().Count()).IsLessThanOrEqualTo(200);
        await Assert.That(evilDetail).DoesNotContain("\u001B");
        await Assert.That(evilDetail).DoesNotContain("\u202E");
    }

    [Test, Property("Card", "TEST-LICENSING-HASH")]
    public async Task HashValidatesFormatsNormalizesAndMatchesUtf8ScalarOrder()
    {
        LicenseEntry first = _Entry("\uE000", "1.0") with { Text = "Line 1  \r\nLine 2\t\r\n\r\n" };
        LicenseEntry second = _Entry("\uD83D\uDE00", "1.0") with { Text = "Other" };

        string hashA = LicenseHash.Compute([second, first]);
        string hashB = LicenseHash.Compute([
            first with { Text = "Line 1\nLine 2", Link = "https://other.example", RequiredBy = "Host" },
            second,
        ]);

        await Assert.That(LicenseHash.IsValid(hashA)).IsTrue();
        await Assert.That(hashB).IsEqualTo(hashA);
        await Assert.That(LicenseHash.TryFormatShort(hashA, out string? shortHash)).IsTrue();
        await Assert.That(shortHash!).StartsWith("sha256 ");
        await Assert.That(LicenseHash.KindName(LicenseEntryKind.PluginDependency)).IsEqualTo("pluginDependency");
        await Assert.That(LicenseHash.Compute([_Entry("ab", "c")])).IsNotEqualTo(LicenseHash.Compute([_Entry("a", "bc")]));
        await Assert.That(() => LicenseHash.Compute([_Entry() with { Name = null! }])).Throws<ArgumentException>();
    }

    [Test, Property("Card", "TEST-LICENSING-CONSENT-STORE")]
    public async Task MemoryConsentStoreHandlesMultiHashBoundsAndFailureSimulation()
    {
        MemoryLicenseConsentStore store = new();
        string hashA = new('a', 64);
        string hashB = new('b', 64);
        byte[] payloadA = LicenseConsentGate.FormatMarkerContent(hashA);

        await Assert.That(store.TryWriteMarker(hashA, payloadA, out _)).IsTrue();
        await Assert.That(store.TryReadMarker(hashA, LicenseConsentGate.MaxMarkerBytes,
            out LicenseMarkerReadResult readA, out _)).IsTrue();
        await Assert.That(readA.Kind).IsEqualTo(LicenseMarkerReadKind.Found);
        await Assert.That(store.TryReadMarker(hashB, LicenseConsentGate.MaxMarkerBytes,
            out LicenseMarkerReadResult readB, out _)).IsTrue();
        await Assert.That(readB.Kind).IsEqualTo(LicenseMarkerReadKind.NotFound);

        store.SetRawMarker(hashB, new byte[200]);
        await Assert.That(store.TryReadMarker(hashB, LicenseConsentGate.MaxMarkerBytes,
            out LicenseMarkerReadResult bigB, out _)).IsTrue();
        await Assert.That(bigB.Kind).IsEqualTo(LicenseMarkerReadKind.TooLarge);

        store.SimulatedWriteFailure = "Read-only";
        await Assert.That(store.TryWriteMarker(hashB, payloadA, out string? problem)).IsFalse();
        await Assert.That(problem).IsEqualTo("Read-only");
    }

    [Test, Property("Card", "TEST-LICENSING-FILE-STORE")]
    public async Task FileConsentStoreWritesAtomicallyPreservesForeignFilesAndRefusesLinks()
    {
        DirectoryInfo folder = TestRunTemp.CreateFolder("card-file-store");
        try
        {
            FileLicenseConsentStore store = new(folder.FullName);
            string hash = LicenseHash.Compute([_Entry()]);
            string foreign = Path.Join(folder.FullName, "foreign.txt");
            await File.WriteAllTextAsync(foreign, "untouched");
            await File.WriteAllTextAsync(store.MarkerPath(hash), "corrupt");

            bool wrote = store.TryWriteMarker(hash, LicenseConsentGate.FormatMarkerContent(hash), out string? problem);
            bool read = store.TryReadMarker(hash, LicenseConsentGate.MaxMarkerBytes, out LicenseMarkerReadResult res,
                out _);

            await Assert.That(wrote).IsTrue().Because(problem ?? string.Empty);
            await Assert.That(read).IsTrue();
            await Assert.That(res.Kind).IsEqualTo(LicenseMarkerReadKind.Found);
            await Assert.That(LicenseConsentGate.IsValidMarkerContent(hash, res.Bytes!)).IsTrue();
            await Assert.That(await File.ReadAllTextAsync(foreign)).IsEqualTo("untouched");
            await Assert.That(Directory.GetFiles(folder.FullName, "*.tmp")).IsEmpty();
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Test, Property("Card", "TEST-LICENSING-CONSENT-GATE")]
    public async Task ConsentGateHandlesAllStatesPromotionAndBrokenRefusal()
    {
        MemoryLicenseConsentStore store = new() { SimulatedWriteFailure = "Blocked" };
        LicenseConsentGate emptyGate = new(LicenseInventory.Empty, new MemoryLicenseConsentStore());
        LicenseConsentGate gate = new(new([_Entry()]), store);
        LicenseConsentGate broken = LicenseConsentGate.CreateBroken("Damaged resource", store);

        await Assert.That(emptyGate.State).IsEqualTo(LicenseConsentState.Closed);
        await Assert.That(gate.TryAccept(gate.Hash!, out LicenseConsentOutcome? thisRun, out _)).IsTrue();
        await Assert.That(thisRun!.State).IsEqualTo(LicenseConsentState.AcceptedThisRunOnly);

        store.SimulatedWriteFailure = null;
        await Assert.That(gate.TryAccept(gate.Hash!, out LicenseConsentOutcome? promoted, out _)).IsTrue();
        await Assert.That(promoted!.State).IsEqualTo(LicenseConsentState.Accepted);
        await Assert.That(gate.MarkerProblem).IsNull();

        await Assert.That(broken.Hash).IsNull();
        await Assert.That(broken.Inventory).IsNull();
        await Assert.That(broken.TryAccept(gate.Hash!, out _, out LicenseConsentFailure? failure)).IsFalse();
        await Assert.That(failure!.Code).IsEqualTo(LicenseConsentFailureCode.InventoryBroken);
    }

    [Test, Property("Card", "TEST-LICENSING-BUILD-CLOSURE")]
    public async Task BuildClosureProducesDeterministicRequiredByAndAppOnlyRuntimes()
    {
        using CollectorWorld first = new();
        first.Package("Root", "1.0.0", "<license type=\"expression\">MIT</license><copyright>C</copyright>",
            dependencies: ["Zeta", "Alpha"]).Direct("Root");
        first.Package("Zeta", "1.0.0", "<license type=\"expression\">MIT</license><copyright>C</copyright>",
            dependencies: ["Leaf"])
            .Package("Alpha", "1.0.0", "<license type=\"expression\">MIT</license><copyright>C</copyright>",
                dependencies: ["Leaf"])
            .Package("Leaf", "1.0.0", "<license type=\"expression\">MIT</license><copyright>C</copyright>");

        using CollectorWorld second = new();
        second.Package("Root", "1.0.0", "<license type=\"expression\">MIT</license><copyright>C</copyright>",
            dependencies: ["Alpha", "Zeta"]).Direct("Root");
        second.Package("Alpha", "1.0.0", "<license type=\"expression\">MIT</license><copyright>C</copyright>",
            dependencies: ["Leaf"])
            .Package("Zeta", "1.0.0", "<license type=\"expression\">MIT</license><copyright>C</copyright>",
                dependencies: ["Leaf"])
            .Package("Leaf", "1.0.0", "<license type=\"expression\">MIT</license><copyright>C</copyright>");

        RuntimeFrameworkArg runtime = new("Microsoft.NETCore.App", "10.0");
        CollectorRun appA = first.Run(LicenseEntryKind.Application, runtime);
        CollectorRun appB = second.Run(LicenseEntryKind.Application, runtime);
        CollectorRun libRun = first.Run(LicenseEntryKind.Component, runtime);

        await Assert.That(appA.ExitCode).IsEqualTo(0).Because(appA.Errors);
        await Assert.That(appB.ExitCode).IsEqualTo(0).Because(appB.Errors);
        await Assert.That(appA.Inventory!.Entries).IsEquivalentTo(appB.Inventory!.Entries, CollectionOrdering.Matching);
        await Assert.That(appA.Inventory.EntriesByKind(LicenseEntryKind.Runtime).Count).IsEqualTo(1);
        await Assert.That(libRun.Inventory!.EntriesByKind(LicenseEntryKind.Runtime)).IsEmpty();
    }

    [Test, Property("Card", "TEST-LICENSING-BUILD-FACTS")]
    public async Task BuildFactsIgnoreNestedNuspecElementsAndUnsafeLinks()
    {
        using CollectorWorld world = new();
        string xml = "<license type=\"expression\">MIT</license><copyright>Real Holder</copyright>"
            + "<projectUrl>https://user:secret@example.org</projectUrl>"
            + "<dependencies><group><license type=\"expression\">GPL-3.0</license>"
            + "<copyright>Fake</copyright></group></dependencies>";
        world.Package("Checked", "1.0.0", xml).Direct("Checked");

        CollectorRun run = world.Run();

        await Assert.That(run.ExitCode).IsEqualTo(0).Because(run.Errors);
        LicenseEntry entry = run.Inventory!.Entries.Single(static item => item.Name == "Checked");
        await Assert.That(entry.License).IsEqualTo("MIT");
        await Assert.That(entry.Holder).IsEqualTo("Real Holder");
        await Assert.That(entry.Link).IsNull();
    }

    [Test, Property("Card", "TEST-LICENSING-NOTICES-TEXT")]
    public async Task NoticesTextFormatsDeterministicallyAndCollectorWritesNoticesFile()
    {
        using CollectorWorld world = new();
        string noticesPath = Path.Join(world.Root, "obj", LicenseInventory.NoticesFileName);
        world.NoticesOutputFile = noticesPath;
        world.Package("WithNotice", "1.0.0",
            "<license type=\"expression\">Apache-2.0</license><copyright>Copyright (c) Notice Org</copyright>")
            .Direct("WithNotice");
        await File.WriteAllTextAsync(Path.Join(world.PackageFolder("WithNotice", "1.0.0"), "NOTICE"),
            "Required Apache 2.0 NOTICE attribution.");

        CollectorRun run = world.Run();

        await Assert.That(run.ExitCode).IsEqualTo(0).Because(run.Errors);
        string diskText = await File.ReadAllTextAsync(noticesPath);
        await Assert.That(diskText).IsEqualTo(run.Inventory!.FormatNoticesText());
        await Assert.That(diskText).DoesNotContain("\r");
        await Assert.That(diskText).Contains("Inventory hash: sha256 " + LicenseHash.Compute(run.Inventory.Entries));
        await Assert.That(diskText).Contains("Copyright (c) Notice Org");
        await Assert.That(diskText).Contains("Required Apache 2.0 NOTICE attribution.");
        await Assert.That(diskText).DoesNotContain("[yyyy]");
    }

    [Test, Property("Card", "TEST-LICENSING-BUILD-OVERRIDES")]
    public async Task BuildOverridesRefuseBlankAndNoOpEntriesAndPinVersions()
    {
        using CollectorWorld bad = new();
        bad.OverridesJson = """
            {"formatVersion":1,"overrides":[{"name":"P","version":"1.0.0","license":null,"holder":null,"textFile":null,"link":null}]}
            """;
        CollectorRun badRun = bad.Run();

        using CollectorWorld pinned = new();
        pinned.Package("NeedHolder", "2.0.0", "<license type=\"expression\">MIT</license>").Direct("NeedHolder");
        pinned.OverridesJson = """
            {"formatVersion":1,"overrides":[{"name":"NeedHolder","version":"1.0.0","license":null,"holder":"Old","textFile":null,"link":null}]}
            """;
        CollectorRun mismatchRun = pinned.Run();

        await Assert.That(badRun.ExitCode).IsEqualTo(1);
        await Assert.That(badRun.Errors).Contains("NILIC003");
        await Assert.That(mismatchRun.ExitCode).IsEqualTo(1);
        await Assert.That(mismatchRun.Errors).Contains("NILIC001");
    }

    [Test, Property("Card", "TEST-LICENSING-BUILD-CONFINEMENT")]
    public async Task BuildConfinementRefusesEscapesBlankTextAndWithholdsPackageInputsOnFailure()
    {
        using CollectorWorld world = new();
        string inputsFile = Path.Join(world.Root, "obj", "inputs.txt");
        world.PackageInputsFile = inputsFile;
        world.Package("Esc", "1.0.0", "<license type=\"file\">../outside.txt</license><copyright>C</copyright>")
            .Direct("Esc");

        CollectorRun run = world.Run();

        await Assert.That(run.ExitCode).IsEqualTo(1);
        await Assert.That(run.Errors).Contains("NILIC002");
        await Assert.That(File.Exists(inputsFile)).IsFalse();
    }

    [Test, Property("Card", "TEST-LICENSING-AGENT-GUIDE")]
    public async Task AgentGuideExistsIsLinkedAndWorkedCallsSucceed()
    {
        string guidePath = Path.Join(FixtureBuild.RepositoryRoot, "docs", "agents", "licensing.md");
        string agentsPath = Path.Join(FixtureBuild.RepositoryRoot, "docs", "agents.md");

        await Assert.That(File.Exists(guidePath)).IsTrue();
        await Assert.That(await File.ReadAllTextAsync(agentsPath)).Contains("agents/licensing.md");

        // Worked call 1: create, summarize, filter, hash.
        bool created = LicenseInventory.TryCreate([_Entry()], out LicenseInventory? inventory, out _);
        await Assert.That(created).IsTrue();
        await Assert.That(inventory!.Summary().Single().License).IsEqualTo("MIT");
        await Assert.That(inventory.Filter("mit").Count).IsEqualTo(1);
        string hash = LicenseHash.Compute(inventory.Entries);
        await Assert.That(LicenseHash.TryFormatShort(hash, out string? shortHash)).IsTrue();
        await Assert.That(shortHash!).StartsWith("sha256 ");

        // Worked call 2: standalone consent gate.
        LicenseConsentGate gate = new(inventory, new MemoryLicenseConsentStore());
        await Assert.That(gate.State).IsEqualTo(LicenseConsentState.Closed);
        await Assert.That(gate.TryAccept(gate.Hash!, out LicenseConsentOutcome? outcome, out _)).IsTrue();
        await Assert.That(outcome!.State).IsEqualTo(LicenseConsentState.Accepted);
        await Assert.That(gate.IsAccepted).IsTrue();

        // Worked call 3: invoke build collector CLI in-process.
        using CollectorWorld world = new();
        CollectorRun cliRun = world.Run();
        await Assert.That(cliRun.ExitCode).IsEqualTo(0).Because(cliRun.Errors);
        await Assert.That(cliRun.Inventory).IsNotNull();
    }
}
