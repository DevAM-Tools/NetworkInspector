// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Filter;

/// <summary>
/// A tree-free filter. It latches each value test while the field is produced and answers after the parse.
/// </summary>
/// <remarks>
/// <para>
/// This is not a <see cref="Filter"/>. Resetting or matching one does not change the other.
/// <see cref="IsMatch"/> is the boolean tree for non-flank observers. When <see cref="HasFlank"/> is
/// true, reading <see cref="IsMatch"/> throws — call <see cref="TryReadMatch"/> instead. Read
/// <see cref="TryReadMatch"/> also for a stored regex failure, before the next parse: the next
/// <see cref="BeginPacket"/> clears the bits and the failure, and keeps the flank sample.
/// <see cref="ResetState"/> also clears the flank sample.
/// </para>
/// <para>
/// A flank is one leaf of the boolean tree. Its hit is decided when the frame is committed (first
/// <see cref="TryReadMatch"/> or the next <see cref="BeginPacket"/>), so terms around it
/// (<c>udp.srcport == 53 &amp;&amp; flank(…)</c>, <c>!flank(…)</c>) take part in the verdict exactly as in a
/// field-tree <see cref="Filter"/> of the same expression.
/// </para>
/// <para>
/// <see cref="AlwaysMatch"/> is immutable and safe to share. Every other instance is single-threaded.
/// Do not pass one mutable instance into two overlapping parses.
/// </para>
/// </remarks>
public sealed class FilterObserver : IFieldObserver, IParseDemandSource
{
    #region Fields

    private readonly int[][] _LeafIndexes;
    private readonly Leaf[] _Leaves;
    private readonly BitNode[] _Nodes;
    private readonly int _Root;
    private readonly FlankRuntime? _Flank;
    private readonly int _WhenRoot;
    private readonly int _FlankLeaf;
    private readonly int[] _FlankRank;
    private readonly int[] _SlotByFieldId;

    private FieldWatch? _ExtractionWatch;
    private ParseDemand? _ParseDemand;
    private FilterError? _Failure;
    private int _SampleRank;
    /// <summary>True before the first packet and after reset or commit so an initial <see cref="BeginPacket"/> or
    /// pre-packet <see cref="TryReadMatch"/> never commits an uninitialized frame.</summary>
    private bool _FlankCommitted = true;

    private FieldValueData _Sample;
    private PacketId _PacketId;
    private Timestamp _Timestamp;

    #endregion

    #region Construction

    private FilterObserver()
    {
        Expression = string.Empty;
        IsAlwaysMatch = true;
        Watch = FieldWatch.None;
        _ExtractionWatch = FieldWatch.None;
        _ParseDemand = ParseDemand.FramesOnly;
        _LeafIndexes = [];
        _Leaves = [];
        _Nodes = [];
        _FlankRank = [];
        _SlotByFieldId = [];
        _WhenRoot = -1;
        _FlankLeaf = -1;
    }

    /// <summary>Creates a compiled observer; <paramref name="flankLeaf"/> is the flank's leaf index, or -1 without a
    /// flank.</summary>
    internal FilterObserver(
        string expression,
        IStack stack,
        FieldWatch watch,
        int[][] leafIndexes,
        Leaf[] leaves,
        BitNode[] nodes,
        int root,
        FlankRuntime? flank,
        int whenRoot,
        int flankLeaf,
        int[] flankRank,
        int[] slotByFieldId)
    {
        _FlankLeaf = flankLeaf;
        Expression = expression;
        Stack = stack;
        Watch = watch;
        _LeafIndexes = leafIndexes;
        _Leaves = leaves;
        _Nodes = nodes;
        _Root = root;
        _Flank = flank;
        _WhenRoot = whenRoot;
        _FlankRank = flankRank;
        _SlotByFieldId = slotByFieldId;
        HasFlank = flank is not null;
    }

    /// <summary>The observer for an empty expression. It matches every frame and watches nothing.</summary>
    public static FilterObserver AlwaysMatch { get; } = new();

    #endregion

    #region Properties

    /// <summary>The expression this observer was compiled from. Empty for <see cref="AlwaysMatch"/>.</summary>
    public string Expression { get; }

    /// <summary>Whether this is the shared always-match observer.</summary>
    public bool IsAlwaysMatch { get; }

    /// <summary>The stack the expression was bound to. Null for <see cref="AlwaysMatch"/>.</summary>
    public IStack? Stack { get; }

    /// <summary>Fields the parse must deliver. <see cref="FieldWatch.None"/> for <see cref="AlwaysMatch"/>.</summary>
    public FieldWatch Watch { get; }

    /// <summary>
    /// Whether the expression contains a <c>flank(…)</c>. The verdict then depends on the tracker commit:
    /// use <see cref="TryReadMatch"/>, not <see cref="IsMatch"/>.
    /// </summary>
    public bool HasFlank { get; }

    /// <summary>
    /// Boolean tree after the parse. Not defined for flank observers — call <see cref="TryReadMatch"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">When <see cref="HasFlank"/> is true.</exception>
    public bool IsMatch
    {
        get
        {
            if (HasFlank)
            {
                throw new InvalidOperationException(
                    "FilterObserver.IsMatch is not defined for flank filters. Call TryReadMatch.");
            }

            return TryReadMatch(out bool matched, out _) && matched;
        }
    }

    #endregion

    #region Public API

    /// <summary>Clears the per-frame bits, a stored regex failure, and the flank sample.</summary>
    public void ResetState()
    {
        if (IsAlwaysMatch)
        {
            return;
        }

        _ClearFrame();
        _FlankCommitted = true;
        _Flank?.Reset();
    }

    /// <inheritdoc />
    public void BeginPacket(PacketId id, Timestamp timestamp)
    {
        if (IsAlwaysMatch)
        {
            return;
        }

        // A frame the caller did not read still has to update flank state. Commit it
        // before the per-frame bits and the sample slot are cleared. The commit uses the id and timestamp of the frame
        // that is ending, so it must run before they are overwritten below.
        if (HasFlank && !_FlankCommitted && _Failure is null)
        {
            _ = _Eval(_Root);
        }
        _PacketId = id;
        _Timestamp = timestamp;
        _ClearFrame();
    }

    /// <inheritdoc />
    public void OnField(in FieldVisit visit)
    {
        if (_Failure is not null || IsAlwaysMatch)
        {
            return;
        }

        // Flank samples must still be captured even when the boolean tree is already decided.
        _CaptureFlank(visit.FieldId, visit.Value.Data);

        int slot = _Slot(visit.FieldId);
        if (slot < 0)
        {
            return;
        }

        // Per observed value: a dense slot table maps the field id to the leaves that test it (no dictionary lookup, no
        // allocation). A leaf latches on its first passing occurrence; later occurrences of that leaf are skipped.
        // Leaves
        // are a struct array accessed by ref so the large struct is not copied per value.
        int[] indexes = _LeafIndexes[slot];
        FieldValueData data = visit.Value.Data;
        for (int i = 0; i < indexes.Length; i++)
        {
            ref Leaf leaf = ref _Leaves[indexes[i]];
            if (leaf.Hit || leaf.Failure is not null)
            {
                continue;
            }

            leaf.Hit = _Test(ref leaf, data);
        }
    }

    /// <inheritdoc />
    public void EndPacket(PacketId id, bool complete)
    {
        if (!complete && !IsAlwaysMatch)
        {
            _Failure = FilterError.Runtime("Incomplete field observation.");
            _SampleRank = 0;
            _FlankCommitted = true;
        }
    }

    /// <summary>
    /// Reads the verdict of the whole boolean tree for the current frame, or a stored regex failure.
    /// For an observer without a flank this agrees with <see cref="IsMatch"/>. With a flank, the first call
    /// commits the frame to the tracker and sets the flank leaf; further calls for the same frame return the
    /// same verdict. Call it before the next parse.
    /// </summary>
    public bool TryReadMatch(out bool matched, out FilterError? failure)
    {
        if (IsAlwaysMatch)
        {
            matched = true;
            failure = null;
            return true;
        }

        if (_Failure is FilterError stored)
        {
            matched = false;
            failure = stored;
            return false;
        }

        matched = _Eval(_Root);
        failure = _Failure;
        if (failure is not null)
        {
            matched = false;
            return false;
        }
        return true;
    }

    #endregion

    #region Public API

    /// <summary>
    /// The watch a parse without field tree needs so that this observer sees every value the field-tree filter of the
    /// same expression sees: <see cref="FieldWatch.ForExtraction"/> over the observed fields.
    /// <para>
    /// <see cref="FieldWatch.Accepts"/> matches strictly the observed field ids (no sibling callbacks), while
    /// <see cref="FieldWatch"/> expands every lazy container that could produce an observed field (same protocol,
    /// declared produced group, or undeclared extension container). A protocol-local container can stay closed when
    /// the expression asks only for fields of another protocol. For example, an HTTP header filter can leave a JSON
    /// body's details unopened.
    /// </para>
    /// <para>
    /// Built once on first read and kept. The field is filled on the compiling or first-reading thread; a filter
    /// observer is
    /// single-threaded per parse, and a race could only build two equal watches (accepted, no lock for a one-time
    /// value).
    /// </para>
    /// </summary>
    /// <value><see cref="FieldWatch.None"/> for an observer that watches nothing.</value>
    public FieldWatch ExtractionWatch
    {
        get
        {
            _ExtractionWatch ??= _CreateExtractionWatch();
            return _ExtractionWatch.Value;
        }
    }

    /// <summary>
    /// The parse need of this filter: a parse without field tree (depth Packet) that delivers the observed fields
    /// through
    /// <see cref="ExtractionWatch"/>. An always-match filter watches nothing and demands nothing
    /// (<see cref="ParseDemand.FramesOnly"/>), so it adds no parse work. Place the demand first in a plan, so that this
    /// observer's verdict exists when the exporter's packet is committed. Built once on first read (same single-thread
    /// rule as
    /// <see cref="ExtractionWatch"/>).
    /// </summary>
    public ParseDemand ParseDemand
    {
        get
        {
            if (_ParseDemand is null)
            {
                // Compiled constants still need a verdict for each frame (for example !root rejects every frame).
                _ParseDemand = ParseDemand.Fields(new ParseObserver { Observer = this, Watch = ExtractionWatch });
            }

            return _ParseDemand.Value;
        }
    }

    #endregion

    #region Helpers

    private FieldWatch _CreateExtractionWatch()
    {
        IStack? stack = Stack;
        if (stack is null || IsAlwaysMatch)
        {
            return FieldWatch.None;
        }

        // The observed fields: every field id that owns a leaf slot. The bound by the stack's field count keeps a slot
        // table
        // that is longer than the stack (never the case for a compiled filter) from reaching the field-table lookup.
        List<FieldId> observed = [];
        for (int raw = 0; raw < _SlotByFieldId.Length && raw < stack.FieldCount; raw++)
        {
            if (_SlotByFieldId[raw] >= 0)
            {
                observed.Add(new FieldId(raw));
            }
        }

        return observed.Count == 0
            ? FieldWatch.None
            : FieldWatch.ForExtraction(stack, [.. observed]);
    }

    private void _ClearFrame()
    {
        _Failure = null;
        _SampleRank = 0;
        _FlankCommitted = false;
        _Sample = default;
        for (int i = 0; i < _Leaves.Length; i++)
        {
            _Leaves[i].Hit = false;
            _Leaves[i].Failure = null;
        }
    }

    private void _CaptureFlank(FieldId fieldId, in FieldValueData data)
    {
        if (_Flank is null || _SampleRank == 1)
        {
            return;
        }

        int raw = fieldId.Value;
        if ((uint)raw >= (uint)_FlankRank.Length)
        {
            return;
        }

        int rank = _FlankRank[raw];
        if (rank > 0 && (_SampleRank == 0 || rank < _SampleRank))
        {
            _Sample = data;
            _SampleRank = rank;
        }
    }

    /// <summary>
    /// Feeds the frame's sample to the tracker once and stores the outcome in the flank leaf. A frame without
    /// a sample, or whose <c>when:</c> gate is false, is invisible to the tracker and leaves the leaf false.
    /// <see cref="_ClearFrame"/> resets the leaf, so it never leaks into the next frame.
    /// </summary>
    private void _CommitFlank()
    {
        if (_FlankCommitted || _Flank is null)
        {
            return;
        }

        _FlankCommitted = true;
        bool fired = false;
        if ((_WhenRoot < 0 || _Eval(_WhenRoot)) && _Failure is null && _SampleRank > 0
            && _Flank.Accessor.TryRead(_Sample, out FieldValueData sample, out _Failure))
        {
            fired = _Flank.Advance(sample, _Timestamp.AsNanos, _PacketId.Value);
        }

        _Leaves[_FlankLeaf].Hit = fired;
    }

    private static bool _Test(ref Leaf leaf, in FieldValueData data)
    {
        FieldValueData input = data;
        if (leaf.Accessor is not null && !leaf.Accessor.TryRead(data, out input, out leaf.Failure))
        {
            return false;
        }

        // The same comparison and predicate code as the field-tree filter runs here (stack-allocated predicate structs,
        // no
        // allocation), so an observer and a Filter of one expression cannot disagree. The null-forgiving operators
        // below
        // rely on the observer compiler setting exactly the member that belongs to leaf.Kind.
        // A regex timeout is stored instead of thrown: OnField runs inside the parse, and the failure is delivered by
        // TryReadMatch; later occurrences of this leaf cannot supersede its first fault.
        try
        {
            switch (leaf.Kind)
            {
                case LeafKind.Compare:
                case LeafKind.Transform:
                    return leaf.Compare.Test(input);
                case LeafKind.Set:
                    return leaf.Set.Test(input);
                case LeafKind.Range:
                    return leaf.Range.Test(input);
                case LeafKind.Presence:
                    return true;
                case LeafKind.Contains:
                    ContainsPredicate contains = new(leaf.Needle!);
                    return contains.Test(input);
                case LeafKind.Matches:
                    MatchesPredicate matches = new(leaf.Regex!);
                    return matches.Test(input);
                default:
                    return false;
            }
        }
        catch (RegexMatchTimeoutException ex)
        {
            leaf.Failure = FilterLimits.TimeoutError(ex);
            return false;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int _Slot(FieldId fieldId)
    {
        int raw = fieldId.Value;
        return (uint)raw < (uint)_SlotByFieldId.Length
            ? _SlotByFieldId[raw]
            : -1;
    }

    /// <summary>
    /// Evaluates the boolean tree over the latched leaf bits. The nodes are a flat array indexed by node id, so the
    /// verdict needs no allocation and no tree objects; the recursion depth is the expression depth. The default arm is
    /// <see cref="BitOp.Const"/>.
    /// </summary>
    private bool _Eval(int index)
    {
        if (_Failure is not null)
        {
            return false;
        }
        ref BitNode node = ref _Nodes[index];
        return node.Op switch
        {
            BitOp.Leaf => _ReadLeaf(node.LeafIndex),
            BitOp.Not => !_Eval(node.Left),
            BitOp.And => _Eval(node.Left) && _Eval(node.Right),
            BitOp.Or => _Eval(node.Left) || _Eval(node.Right),
            _ => node.LeafIndex != 0,
        };
    }

    /// <summary>Commits state and surfaces occurrence faults only for leaves reached by the boolean
    /// expression.</summary>
    private bool _ReadLeaf(int index)
    {
        if (index == _FlankLeaf)
        {
            _CommitFlank();
        }
        else
        {
            _Failure = _Leaves[index].Failure;
        }
        return _Leaves[index].Hit;
    }

    #endregion
}

/// <summary>What a latched leaf tests.</summary>
internal enum LeafKind : byte
{
    /// <summary>A comparison against a literal.</summary>
    Compare = 0,

    /// <summary>Membership in a set.</summary>
    Set = 1,

    /// <summary>An inclusive range.</summary>
    Range = 2,

    /// <summary>The field was produced.</summary>
    Presence = 3,

    /// <summary>An ordinal substring.</summary>
    Contains = 4,

    /// <summary>A regular expression.</summary>
    Matches = 5,

    /// <summary>Slice or length, then a comparison.</summary>
    Transform = 6,

    /// <summary>The flank tracker fired for this frame. Written at commit, never by
    /// <see cref="FilterObserver.OnField"/>.</summary>
    Flank = 7,
}

/// <summary>One value test. <see cref="Hit"/> is set during the parse and cleared per frame.</summary>
internal struct Leaf
{
    /// <summary>Whether any occurrence passed.</summary>
    public bool Hit;

    /// <summary>The first evaluation fault before a successful occurrence, delivered when this leaf is read.</summary>
    public FilterError? Failure;

    /// <summary>Which test to run.</summary>
    public LeafKind Kind;

    /// <summary>Bound comparison and membership predicates, prepared once at compilation.</summary>
    public ComparePredicate Compare;
    public SetPredicate Set;
    public RangePredicate Range;

    /// <summary>Substring needle.</summary>
    public string? Needle;

    /// <summary>Compiled pattern. The timeout is the one from compile options.</summary>
    public Regex? Regex;

    /// <summary>Slice or length transform. The slice buffer is only valid until the test returns.</summary>
    public ValueAccessor? Accessor;
}

/// <summary>Boolean node over latched leaves.</summary>
internal enum BitOp : byte
{
    /// <summary>A leaf hit.</summary>
    Leaf = 0,

    /// <summary>Negation.</summary>
    Not = 1,

    /// <summary>
    /// Conjunction. Evaluated after the parse for the final verdict; during the parse the
    /// observer may stop further leaf tests once the root is permanently decided.
    /// </summary>
    And = 2,

    /// <summary>Disjunction. Evaluated after the parse; permanent true can stop further leaf tests.</summary>
    Or = 3,

    /// <summary>A constant. <see cref="BitNode.LeafIndex"/> is 1 for true.</summary>
    Const = 4,
}

/// <summary>One boolean node. Indexes are into the node or leaf array.</summary>
internal struct BitNode
{
    /// <summary>The operator.</summary>
    public BitOp Op;

    /// <summary>Left child, or the operand of a negation.</summary>
    public int Left;

    /// <summary>Right child.</summary>
    public int Right;

    /// <summary>Leaf index, or 1 when <see cref="Op"/> is <see cref="BitOp.Const"/> and the constant is true.</summary>
    public int LeafIndex;
}
