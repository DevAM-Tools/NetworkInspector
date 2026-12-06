// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing.Tests;

/// <summary>The inventory: order and duplicates, the entry rules, the JSON form, the bounded read, and the embedded
/// read.</summary>
internal sealed class LicenseInventoryTests
{
    #region Helpers

    /// <summary>A valid entry.</summary>
    private static LicenseEntry _Entry(string name = "Lib", string version = "1.0", LicenseEntryKind kind = LicenseEntryKind
        .Component) =>
        new(kind, name, version, "MIT", "Copyright (c) Someone", "MIT text", "https://example.org/lib", null);

    /// <summary>The JSON of an inventory.</summary>
    private static byte[] _Json(LicenseInventory inventory)
    {
        using MemoryStream stream = new();
        inventory.Write(stream);
        return stream.ToArray();
    }

    /// <summary>One JSON entry object with the given member text replacing the default text member.</summary>
    private static string _EntryJson(string extra = "", string kind = "\"component\"", string name = "\"Lib\"") =>
        "{\"kind\":" + kind + ",\"name\":" + name + ",\"version\":\"1.0\",\"license\":\"MIT\",\"holder\":\"H\",\"text\":\"T\","
        + "\"link\":null,\"requiredBy\":null" + extra + "}";

    /// <summary>Reads a JSON text with a large bound.</summary>
    private static bool _TryRead(string json, out LicenseInventory? inventory, out string? problem)
    {
        using MemoryStream stream = new(Encoding.UTF8.GetBytes(json));
        return LicenseInventory.TryRead(stream, 1_000_000, out inventory, out problem);
    }

    #endregion

    #region Construction

    [Test]
    public async Task EntriesCannotChangeAfterValidation()
    {
        LicenseInventory inventory = new([_Entry()]);
        IList<LicenseEntry> view = (IList<LicenseEntry>)inventory.Entries;
        await Assert.That(() => { view[0] = _Entry("Other"); }).Throws<NotSupportedException>();
        await Assert.That(inventory.Entries[0].Name).IsEqualTo("Lib");
    }

    [Test]
    public async Task TryReadReportsTheIndexOfANullEntry()
    {
        bool read = _TryRead("{\"formatVersion\":1,\"entries\":[null]}", out LicenseInventory? inventory, out string? problem);
        await Assert.That(read).IsFalse();
        await Assert.That(inventory).IsNull();
        await Assert.That(problem).IsEqualTo("Entry 0: an entry is required.");
    }

    [Test]
    public async Task TheConstructorSortsAndRemovesDuplicates()
    {
        LicenseInventory inventory = new([
            _Entry("Zeta"), _Entry("Alpha", kind: LicenseEntryKind.Runtime), _Entry("Alpha"), _Entry("Zeta"), _Entry("Alpha", "0.9"),
        ]);

        string[] order = [.. inventory.Entries.Select(static entry => entry.Kind + "/" + entry.Name + "/" + entry
            .Version)];

        await Assert.That(order).IsEquivalentTo(
            ["Component/Alpha/0.9", "Component/Alpha/1.0", "Component/Zeta/1.0", "Runtime/Alpha/1.0"], CollectionOrdering.Matching);
    }

    [Test]
    [Arguments("name", 256, true)]
    [Arguments("name", 257, false)]
    [Arguments("name", 0, false)]
    [Arguments("version", 128, true)]
    [Arguments("version", 129, false)]
    [Arguments("version", 0, false)]
    [Arguments("license", 1024, true)]
    [Arguments("license", 1025, false)]
    [Arguments("license", 0, false)]
    [Arguments("holder", 1024, true)]
    [Arguments("holder", 1025, false)]
    [Arguments("holder", 0, false)]
    [Arguments("text", 1, true)]
    [Arguments("text", 0, false)]
    [Arguments("link", 2048, true)]
    [Arguments("link", 2049, false)]
    [Arguments("link", -1, false)]
    [Arguments("requiredBy", 256, true)]
    [Arguments("requiredBy", 257, false)]
    [Arguments("requiredBy", 0, false)]
    [Arguments("kind", 99, false)]
    public async Task TheConstructorNamesTheIndexOfAnInvalidEntry(string member, int length, bool accepted)
    {
        string value = new('x', Math.Max(0, length));
        LicenseEntry entry = member switch
        {
            "name" => _Entry() with { Name = value },
            "version" => _Entry() with { Version = value },
            "license" => _Entry() with { License = value },
            "holder" => _Entry() with { Holder = value },
            "text" => _Entry() with { Text = value },
            "link" => _Entry() with
            {
                Link = length < 0
                    ? "ftp://example.org/file"
                    : "https://example.org/" + new string('x', length - "https://example.org/".Length),
            },
            "requiredBy" => _Entry() with { RequiredBy = value },
            _ => _Entry() with { Kind = (LicenseEntryKind)length },
        };

        string? message = null;
        try
        {
            _ = new LicenseInventory([_Entry("First"), entry]);
        }
        catch (ArgumentException exception)
        {
            message = exception.Message;
        }

        await Assert.That(message is null).IsEqualTo(accepted);
        if (!accepted)
        {
            await Assert.That(message!).StartsWith("Entry 1: " + (member == "requiredBy" ? "requiredBy" : member));
        }
    }

    [Test]
    public async Task TheConstructorRefusesNullAndANullEntry()
    {
        await Assert.That(() => new LicenseInventory(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => new LicenseInventory([_Entry(), null!])).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task MergeIsTheSetUnion()
    {
        LicenseInventory left = new([_Entry("A"), _Entry("B")]);
        LicenseInventory right = new([_Entry("B"), _Entry("C")]);

        LicenseInventory merged = left.Merge(right);

        await Assert.That(merged.Entries.Select(static entry => entry.Name)).IsEquivalentTo(["A", "B", "C"],
            CollectionOrdering.Matching);
        await Assert.That(() => left.Merge(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task EmptyHasNoEntries()
    {
        await Assert.That(LicenseInventory.Empty.Entries).IsEmpty();
    }

    #endregion

    #region Writing

    [Test]
    public async Task WriteThenTryReadGivesAnEqualInventory()
    {
        LicenseInventory inventory = new([_Entry("A"), _Entry("B", kind: LicenseEntryKind
            .PluginDependency) with { RequiredBy = "Plugin.X", Link = null }]);
        using MemoryStream stream = new(_Json(inventory));

        bool read = LicenseInventory.TryRead(stream, 1_000_000, out LicenseInventory? back, out string? problem);

        await Assert.That(read).IsTrue();
        await Assert.That(problem).IsNull();
        await Assert.That(back!.Entries).IsEquivalentTo(inventory.Entries, CollectionOrdering.Matching);
    }

    [Test]
    public async Task WriteOfEqualSetsGivesEqualBytes()
    {
        byte[] first = _Json(new LicenseInventory([_Entry("A"), _Entry("B")]));
        byte[] second = _Json(new LicenseInventory([_Entry("B"), _Entry("A"), _Entry("A")]));

        await Assert.That(second.SequenceEqual(first)).IsTrue();
    }

    [Test]
    public async Task WriteUsesLfAndTwoSpaces()
    {
        string json = Encoding.UTF8.GetString(_Json(new LicenseInventory([_Entry()])));

        await Assert.That(json).DoesNotContain("\r");
        await Assert.That(json).StartsWith("{\n  \"formatVersion\": 1,\n  \"entries\": [\n    {\n      \"kind\": \"component\",");
        await Assert.That(json).Contains("\"requiredBy\": null");
        await Assert.That(() => LicenseInventory.Empty.Write(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task TheKindNamesAreCamelCaseInJson()
    {
        string json = Encoding.UTF8.GetString(_Json(new LicenseInventory([
            _Entry("A", kind: LicenseEntryKind.Application), _Entry("B", kind: LicenseEntryKind.PluginDependency),
            _Entry("C", kind: LicenseEntryKind.Runtime), _Entry("D", kind: LicenseEntryKind.Asset), _Entry("E",
                kind: LicenseEntryKind.Plugin),
        ])));

        foreach (string name in new[] { "application", "pluginDependency", "runtime", "asset", "plugin" })
        {
            await Assert.That(json).Contains("\"kind\": \"" + name + "\"");
        }
    }

    #endregion

    #region Reading

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task TryReadAtTheSizeBoundAcceptsAndOneByteMoreRefuses(bool seekable)
    {
        byte[] json = _Json(new LicenseInventory([_Entry()]));
        Stream atBound = seekable
            ? new MemoryStream(json)
            : new NonSeekableStream(json);
        Stream overBound = seekable
            ? new MemoryStream(json)
            : new NonSeekableStream(json);

        bool accepted = LicenseInventory.TryRead(atBound, json.Length, out _, out string? atProblem);
        bool refused = !LicenseInventory.TryRead(overBound, json.Length - 1, out _, out string? overProblem);
        await atBound.DisposeAsync();
        await overBound.DisposeAsync();

        await Assert.That(accepted).IsTrue();
        await Assert.That(atProblem).IsNull();
        await Assert.That(refused).IsTrue();
        await Assert.That(overProblem).IsEqualTo(Invariant($"The license inventory is larger than {json.Length - 1} bytes."));
    }

    [Test]
    public async Task TryReadGrowsItsBufferForALargeNonSeekableStream()
    {
        // 300 KB is beyond the first pooled buffer of 80 KB, so the read grows it several times; the bound still holds
        // exactly.
        LicenseInventory inventory = new([_Entry() with { Text = new string('t', 300_000) }]);
        byte[] json = _Json(inventory);

        bool unbounded = LicenseInventory.TryRead(new NonSeekableStream(json), long.MaxValue,
            out LicenseInventory? read, out _);
        bool atBound = LicenseInventory.TryRead(new NonSeekableStream(json), json.Length, out _, out _);
        bool overBound = LicenseInventory.TryRead(new NonSeekableStream(json), json.Length - 1, out _,
            out string? problem);

        await Assert.That(unbounded).IsTrue();
        await Assert.That(read!.Entries[0].Text.Length).IsEqualTo(300_000);
        await Assert.That(atBound).IsTrue();
        await Assert.That(overBound).IsFalse();
        await Assert.That(problem).IsEqualTo(Invariant($"The license inventory is larger than {json.Length - 1} bytes."));
    }

    [Test]
    public async Task NonSeekableOverflowConsumesOneProbeByte()
    {
        using NonSeekableStream stream = new(new byte[30]);
        bool read = LicenseInventory.TryRead(stream, 12, out _, out _);
        await Assert.That(read).IsFalse();
        await Assert.That(stream.BytesConsumed).IsEqualTo(13);
    }

    [Test]
    public async Task AReadFailureReturnsEveryRentalAfterGrowth()
    {
        CountingPool pool = new();
        using FailingReadStream stream = new();
        await Assert.That(() => LicenseInventory.TryReadBounded(stream, 200_000, pool, out _, out _))
            .Throws<IOException>();
        await Assert.That(pool.Rentals).IsEqualTo(2);
        await Assert.That(pool.Outstanding.Count).IsEqualTo(0);
    }

    private sealed class CountingPool : System.Buffers.ArrayPool<byte>
    {
        internal int Rentals { get; private set; }
        internal HashSet<byte[]> Outstanding { get; } = [];
        public override byte[] Rent(int minimumLength)
        {
            byte[] buffer = new byte[minimumLength];
            Outstanding.Add(buffer);
            Rentals++;
            return buffer;
        }

        public override void Return(byte[] array, bool clearArray = false)
        {
            if (!Outstanding.Remove(array))
            {
                throw new InvalidOperationException("Unexpected return.");
            }
        }
    }

    private sealed class FailingReadStream : MemoryStream
    {
        private bool _First = true;
        public override bool CanSeek => false;
        public override int Read(byte[] buffer, int offset, int count)
        {
            if (!_First)
            {
                throw new IOException("Read failed.");
            }

            _First = false;
            return count;
        }
    }

    [Test]
    public async Task ANullFactCountsAsEmpty()
    {
        await Assert.That(() => new LicenseInventory([_Entry() with { Name = null! }])).Throws<ArgumentException>()
            .WithMessageContaining("Entry 0: name must have 1 to 256 characters.");
        await Assert.That(() => new LicenseInventory([_Entry() with { Text = null! }])).Throws<ArgumentException>()
            .WithMessageContaining("Entry 0: text must not be empty.");
    }

    [Test]
    public async Task TryReadRefusesAnotherFormatVersion()
    {
        bool read = _TryRead("{\"formatVersion\":2,\"entries\":[]}", out _, out string? problem);

        await Assert.That(read).IsFalse();
        await Assert.That(problem).IsEqualTo("The license inventory has format version 2; this version reads 1.");
    }

    [Test]
    public async Task TryReadRefusesAnUnknownMember()
    {
        bool read = _TryRead("{\"formatVersion\":1,\"entries\":[" + _EntryJson(",\"extra\":1") + "]}", out _, out string? problem);

        await Assert.That(read).IsFalse();
        await Assert.That(problem!).StartsWith("The license inventory is not valid JSON: ");
    }

    [Test]
    public async Task TryReadRefusesAMissingMember()
    {
        bool read = _TryRead("{\"formatVersion\":1,\"entries\":[{\"kind\":\"component\",\"name\":\"Lib\"}]}", out _, out string? problem);
        bool readWithoutEntries = _TryRead("{\"formatVersion\":1}", out _, out string? problemWithoutEntries);

        await Assert.That(read).IsFalse();
        await Assert.That(problem!).StartsWith("The license inventory is not valid JSON: ");
        await Assert.That(readWithoutEntries).IsFalse();
        await Assert.That(problemWithoutEntries!).StartsWith("The license inventory is not valid JSON: ");
    }

    [Test]
    public async Task TryReadRefusesNullInAFactMember()
    {
        bool read = _TryRead("{\"formatVersion\":1,\"entries\":[" + _EntryJson(name: "null") + "]}", out _, out string? problem);

        await Assert.That(read).IsFalse();
        await Assert.That(problem!).StartsWith("The license inventory is not valid JSON: ");
    }

    [Test]
    public async Task TryReadRefusesInvalidJsonWithTheReaderMessage()
    {
        bool read = _TryRead("{\"formatVersion\":1,", out _, out string? problem);
        bool readNull = _TryRead("null", out _, out string? nullProblem);

        await Assert.That(read).IsFalse();
        await Assert.That(problem!.Length).IsGreaterThan("The license inventory is not valid JSON: ".Length);
        await Assert.That(readNull).IsFalse();
        await Assert.That(nullProblem!).StartsWith("The license inventory is not valid JSON: ");
    }

    [Test]
    [Arguments("\"library\"")]
    [Arguments("\"Component\"")]
    [Arguments("1")]
    public async Task TryReadRefusesAnUnknownKind(string kind)
    {
        bool read = _TryRead("{\"formatVersion\":1,\"entries\":[" + _EntryJson(kind: kind) + "]}", out _, out string? problem);

        await Assert.That(read).IsFalse();
        await Assert.That(problem!).StartsWith("The license inventory is not valid JSON: ");
    }

    [Test]
    public async Task TryReadNamesTheEntryThatBreaksARule()
    {
        bool read = _TryRead("{\"formatVersion\":1,\"entries\":[" + _EntryJson(name: "\"\"") + "]}", out _, out string? problem);

        await Assert.That(read).IsFalse();
        await Assert.That(problem).IsEqualTo("Entry 0: name must have 1 to 256 characters.");
    }

    [Test]
    public async Task TryReadRefusesDeepNestingAndTheOptionsBoundTheDepthAtEight()
    {
        // The schema refuses nesting by type before a reader reaches the depth bound, so the bound itself is checked on
        // the options.
        string deep = new string('[', 10) + new string(']', 10);
        bool read = _TryRead("{\"formatVersion\":1,\"entries\":" + deep + "}", out _, out string? problem);
        System.Text.Json.JsonSerializerOptions options = LicenseJsonContext.Default.Options;

        await Assert.That(read).IsFalse();
        await Assert.That(problem!).StartsWith("The license inventory is not valid JSON: ");
        await Assert.That(options.MaxDepth).IsEqualTo(8);
        await Assert.That(options.UnmappedMemberHandling).IsEqualTo(System.Text.Json.Serialization
            .JsonUnmappedMemberHandling.Disallow);
        await Assert.That(options.RespectNullableAnnotations).IsTrue();
        await Assert.That(options.RespectRequiredConstructorParameters).IsTrue();
    }

    [Test]
    public async Task TryReadRefusesAMaxBytesBelowOne()
    {
        using MemoryStream stream = new([]);

        await Assert.That(() => LicenseInventory.TryRead(stream, 0, out _, out _))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => LicenseInventory.TryRead(null!, 1, out _, out _)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task TryReadEmbeddedReportsAnAssemblyWithoutInventory()
    {
        bool read = LicenseInventory.TryReadEmbedded(typeof(object).Assembly, 1_000, out LicenseInventory? inventory,
            out string? problem);

        await Assert.That(read).IsFalse();
        await Assert.That(inventory).IsNull();
        await Assert.That(problem).IsEqualTo("The assembly System.Private.CoreLib has no embedded license inventory.");
        await Assert.That(() => LicenseInventory.TryReadEmbedded(null!, 1, out _, out _))
            .Throws<ArgumentNullException>();
    }

    #endregion
}
