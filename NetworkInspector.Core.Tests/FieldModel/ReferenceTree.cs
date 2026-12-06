// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core.Tests.FieldModel;

/// <summary>Independent list-based model of tree position, creation order and deferred child creation.</summary>
internal sealed class ReferenceTree
{
    #region Model types and state

    /// <summary>A snapshot entry comparing identity, value, parent and custom text.</summary>
    internal readonly record struct Entry(int Slot, int Token, int Parent, string? Text);

    /// <summary>Ordered children belong to the node. They never share the packet's storage or traversal code.</summary>
    private sealed record Node(Entry Entry)
    {
        /// <summary>Direct child nodes in tree order.</summary>
        internal List<Node> Children { get; } = [];
    }

    /// <summary>Synthetic root node.</summary>
    private readonly Node _Root = new(default);

    /// <summary>Flat list of entries in creation order.</summary>
    private readonly List<Entry> _Created = [];

    #endregion

    #region Script execution

    /// <summary>Applies all writes, then opens deferred containers in registration order.</summary>
    internal ReferenceTree(FieldScript[] script)
    {
        Dictionary<int, Node> nodes = new() { [0] = _Root };
        List<Node> pending = [];
        foreach (FieldScript op in script)
        {
            Node anchor = nodes[op.Anchor];
            Node parent = op.Kind == 2
                ? nodes[anchor.Entry.Parent]
                : anchor;
            Node node = new(new Entry(op.Slot, op.Token, parent.Entry.Token, Invariant($"token {op.Token}")));
            nodes.Add(op.Token, node);
            int index = op.Kind switch
            {
                1 => 0,
                2 => parent.Children.IndexOf(anchor) + 1,
                _ => parent.Children.Count,
            };
            parent.Children.Insert(index, node);
            _Created.Add(node.Entry);
            if (op.Kind == 3)
            {
                pending.Add(node);
            }
        }

        foreach (Node node in pending)
        {
            Node leaf = new(new Entry(0, 1_000 + node.Entry.Token, node.Entry.Token, null));
            node.Children.Add(leaf);
            _Created.Add(leaf.Entry);
        }
    }

    #endregion

    #region Traversal

    /// <summary>All fields in creation order.</summary>
    internal List<Entry> Flat => _Created;

    /// <summary>Preorder traversal of the visible children, with the synthetic root omitted.</summary>
    internal IEnumerable<Entry> Dfs() => _Visit(_Root);

    /// <summary>Recursively yields descendants of <paramref name="parent"/> in pre-order.</summary>
    private static IEnumerable<Entry> _Visit(Node parent)
    {
        foreach (Node node in parent.Children)
        {
            yield return node.Entry;
            foreach (Entry descendant in _Visit(node))
            {
                yield return descendant;
            }
        }
    }

    #endregion
}
