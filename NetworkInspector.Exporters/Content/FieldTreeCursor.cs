// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Exporters.Content;

/// <summary>Visits each materialized descendant on entry and exit, using the packet's own parent and sibling
/// links.</summary>
internal struct FieldTreeCursor(Field root)
{
    internal Field Node { get; private set; } = root;
    internal int Depth { get; private set; }
    internal bool Leaving { get; private set; }
    internal bool ClosedChildren { get; private set; }
    internal bool FirstSibling { get; private set; }

    internal bool MoveNext(int maximumDepth = int.MaxValue)
    {
        if (!Leaving)
        {
            if (Depth < maximumDepth && Node.TryGetFirstChild(out Field child, materialize: true))
            {
                Node = child;
                Depth++;
                FirstSibling = true;
                return true;
            }
            Leaving = true;
            ClosedChildren = false;
            return Depth > 0;
        }

        if (Node.TryGetNext(out Field sibling))
        {
            Node = sibling;
            Leaving = false;
            FirstSibling = false;
            return true;
        }

        Depth--;
        if (Depth <= 0 || !Node.TryGetParent(out Field parent))
        {
            return false;
        }
        Node = parent;
        ClosedChildren = true;
        return true;
    }
}
