// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core.Tests.FieldModel;

/// <summary>Compares three independent public read paths against the list model for every seed.</summary>
internal sealed class RandomScriptTests
{
    #region Seeded reference comparison

    /// <summary>Reproducible case identifiers visible in the test runner.</summary>
    public static IEnumerable<int> Seeds() => Enumerable.Range(1, 300);

    [Test]
    [MethodDataSource(nameof(Seeds))]
    public async Task ScriptMatchesReference(int seed)
    {
        FieldScript[] script = FieldScript.Generate(new Random(seed), 48);
        ReferenceTree reference = new(script);
        using SettingsManager settings = new();
        StackBuilder builder = new(settings, new FrameInterfaceRegistry());
        ScriptProtocol protocol = new(script);
        ProtocolId id = builder.RegisterProtocol(protocol);
        protocol.RegisterFields(builder, id);
        using Stack stack = builder.Build();
        Frame frame = Frame.Create(0, Timestamp.FromSecs(1), new byte[1], LinkType.Ethernet, FrameInterfaceId.Invalid,
            stack.FrameInterfaceRegistry).Value;
        ParseOptions options = new(firstProtocol: id);
        if (!Packet.TryParse(0, stack, frame, in options, out Packet? packet, out ParseFailure failure))
        {
            throw new InvalidOperationException(failure.ToString());
        }

        packet.MaterializeAll();
        List<ReferenceTree.Entry> flat = [];
        List<ReferenceTree.Entry> dfs = [];
        foreach (Field field in packet.IterFieldsFlat(materialize: true))
        {
            _Collect(field, protocol, flat);
        }

        foreach (Field field in packet.IterFieldsDfs(materialize: true))
        {
            _Collect(field, protocol, dfs);
        }

        await Assert.That(packet.ErrorCount).IsEqualTo(0);
        await Assert.That(flat.SequenceEqual(reference.Flat)).IsTrue();
        await Assert.That(dfs.SequenceEqual(reference.Dfs())).IsTrue();
        for (int i = 0; i < protocol.Ids.Length; i++)
        {
            FieldLookupCookie cookie = FieldLookupCookie.Start;
            List<ReferenceTree.Entry> matches = [];
            while (packet.TryGetNextField(protocol.Ids[i], ref cookie, out Field match, materialize: true))
            {
                _Collect(match, protocol, matches);
            }

            await Assert.That(matches.SequenceEqual(reference.Flat.Where(entry => entry.Slot == i))).IsTrue();
        }
    }

    #endregion

    #region Snapshot collection

    /// <summary>Excludes packet metadata and compares parent tokens as well as visit order.</summary>
    private static void _Collect(Field field, ScriptProtocol protocol, List<ReferenceTree.Entry> output)
    {
        int slot = Array.IndexOf(protocol.Ids, field.FieldId);
        if (slot < 0)
        {
            return;
        }

        if (!field.Value.Data.TryGetAsU64(out ulong token) || !field.TryGetParent(out Field parent))
        {
            throw new InvalidOperationException("Missing script field value or parent.");
        }

        int parentToken = Array.IndexOf(protocol.Ids, parent.FieldId) >= 0 && parent.Value.Data.TryGetAsU64(
            out ulong value)
            ? (int)value
            : 0;
        string? customText = field.CustomText.IsNull
            ? null
            : field.CustomText.AsString;
        output.Add(new(slot, (int)token, parentToken, customText));
    }

    #endregion
}
