// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core.Tests.FieldModel;

#region Operation generation

/// <summary>One write against the root (zero) or a previously created node, named by its unique numeric
/// value.</summary>
internal readonly record struct FieldScript(int Anchor, int Kind, int Slot, int Token)
{
    /// <summary>Generates valid append, prepend, sibling and deferred writes against a deterministic tree.</summary>
    internal static FieldScript[] Generate(Random random, int maxOperations)
    {
        FieldScript[] script = new FieldScript[random.Next(4, maxOperations + 1)];
        List<int> parents = [0];
        for (int i = 0; i < script.Length; i++)
        {
            int anchor = parents[random.Next(parents.Count)];
            int kind = random.Next(4);
            if (anchor == 0 && kind == 2)
            {
                kind = 0;
            }

            int slot = kind == 3
                ? random.Next(6, 8)
                : random.Next(6);
            script[i] = new(anchor, kind, slot, i + 1);
            if (kind != 3)
            {
                parents.Add(i + 1);
            }
        }

        return script;
    }
}

#endregion

#region Script replay protocol

/// <summary>Replays writes through public writable cursors. Every node carries a unique token so a wrong link is
/// observable.</summary>
internal sealed class ScriptProtocol(FieldScript[] script) : IProtocol
{
    /// <summary>Six ordinary fields and two deferred container fields.</summary>
    internal FieldId[] Ids { get; } = new FieldId[8];

    /// <inheritdoc/>
    public string Name => "fieldscript";

    /// <inheritdoc/>
    public string UiName => "Field script";

    /// <inheritdoc/>
    public void RegisterFields(StackBuilder builder, ProtocolId protocolId)
    {
        for (int i = 0; i < Ids.Length; i++)
        {
            Ids[i] = builder.RegisterField(protocolId, Invariant($"fieldscript.item{i}"), "Script item", FieldType.U64);
        }
    }

    /// <inheritdoc/>
    public ParseResult Parse(in MutField parentField, ReadOnlyMemory<byte> data, in ParseContext context)
    {
        foreach (FieldScript op in script)
        {
            MutField target = parentField;
            if (op.Anchor != 0)
            {
                bool found = false;
                foreach (MutField child in parentField.Descendants(materialize: false))
                {
                    if (Array.IndexOf(Ids, child.FieldId) >= 0 && child.Value.Data.TryGetAsU64(out ulong token) && token
                        == (ulong)op.Anchor)
                    {
                        target = child;
                        found = true;
                        break;
                    }
                }

                if (!found)
                {
                    throw new InvalidOperationException(Invariant($"Missing anchor {op.Anchor}."));
                }
            }

            FieldId id = Ids[op.Slot];
            FieldValue value = FieldValue.NewU64((ulong)op.Token);
            string text = Invariant($"token {op.Token}");
            switch (op.Kind)
            {
                case 0:
                    target.AppendWithCustomText(id, value, text);
                    break;
                case 1:
                    target.PrependWithCustomText(id, value, text);
                    break;
                case 2:
                    target.InsertAfterWithCustomText(id, value, text);
                    break;
                default:
                    target.AppendLazyWithCustomText(id, value, text, _Populate);
                    break;
            }
        }

        return data.Length;
    }

    /// <summary>Emits one identifiable leaf when a deferred container is opened.</summary>
    private ParseResult _Populate(in LazyContext context)
    {
        MutField container = context.Container;
        if (!container.Value.Data.TryGetAsU64(out ulong token))
        {
            throw new InvalidOperationException("Missing deferred token.");
        }

        container.Append(Ids[0], FieldValue.NewU64(1_000 + token));
        return 0;
    }
}

#endregion
