// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Filter.Eval;

#region Contract

/// <summary>
/// A test applied to one transformed field value.
/// <para>
/// Implementations are structs (readonly, except <see cref="CapturePredicate"/>, which records the value it sees) and
/// are
/// passed to <see cref="FilterEvalContext.AnyValueMatches{TPredicate}"/> by <c>ref</c> through a generic type
/// parameter,
/// so the runtime specializes the walk per predicate and the test inlines without boxing or a
/// delegate call. A class or an interface-typed argument would put a virtual call (and a heap object) on the per-value
/// path of every packet.
/// </para>
/// <para>
/// Implementations hold no shared mutable state apart from <see cref="CapturePredicate"/> (a per-call stack value), so
/// they are as thread-safe as the data they reference; a <see cref="MatchesPredicate"/> shares an immutable,
/// thread-safe
/// <see cref="Regex"/>.
/// </para>
/// </summary>
internal interface IValuePredicate
{
    /// <summary>Tests one value.</summary>
    bool Test(in FieldValueData value);
}

#endregion

#region Predicates

/// <summary>A colon literal can denote bytes, an address, or an EUI-64. Prepare alternate readings once for aliases of
/// mixed field types.</summary>
internal readonly struct BoundLiteral
{
    private readonly FieldValueData _Value;
    private readonly FieldValueData _Alternate;
    private readonly FieldValueData _Alternate2;

    public BoundLiteral(FieldValueData value)
    {
        _Value = value;
        if (value.TryGetAsMacAddress(out MacAddress mac))
        {
            _Alternate = FieldValueData.NewBytes(mac.ToBytesArray());
        }
        else if (value.TryGetAsBytes(out ReadOnlyMemory<byte> bytes) && bytes.Length == 8)
        {
            // Eight two-digit groups are also an 8-byte big-endian EUI-64 and eight IPv6 hextets (each byte
            // zero-extended to a 16-bit hextet).
            ReadOnlySpan<byte> groups = bytes.Span;
            ulong high = 0;
            ulong low = 0;
            for (int i = 0; i < 4; i++)
            {
                high = (high << 16) | groups[i];
                low = (low << 16) | groups[i + 4];
            }
            _Alternate = FieldValueData.NewIPv6(new IPv6Address(high, low));
            _Alternate2 = FieldValueData.NewEui64(new Eui64(BinaryPrimitives.ReadUInt64BigEndian(groups)));
        }
    }

    /// <summary>Selects the reading that matches the actual transformed operand.</summary>
    public FieldValueData For(FieldType type)
    {
        if (_Alternate.Type != FieldType.None && _Alternate.Type == type)
        {
            return _Alternate;
        }

        if (_Alternate2.Type != FieldType.None && _Alternate2.Type == type)
        {
            return _Alternate2;
        }

        return _Value;
    }
}

/// <summary>Relational or equality comparison against a literal.</summary>
internal readonly struct ComparePredicate(CompareOp op, FieldValueData literal) : IValuePredicate
{
    private readonly CompareOp _Op = op;
    private readonly BoundLiteral _Literal = new(literal);

    /// <inheritdoc />
    public bool Test(in FieldValueData value) => FilterCompare.Apply(value, _Op, _Literal.For(value.Type));
}

/// <summary>Membership in an explicit value set.</summary>
internal readonly struct SetPredicate(FieldValueData[] values) : IValuePredicate
{
    private readonly BoundLiteral[] _Values = Array.ConvertAll(values, static value => new BoundLiteral(value));

    /// <inheritdoc />
    public bool Test(in FieldValueData value)
    {
        // Linear scan through FilterCompare, so membership follows exactly the coercion rules of "==" (cross-type
        // numbers,
        // booleans against 0/1). A hash set would need a hash consistent with that cross-type equality; literal sets in
        // filter expressions are short, so the scan is the simple and correct choice.
        foreach (BoundLiteral candidate in _Values)
        {
            if (FilterCompare.Compare(value, candidate.For(value.Type)) == 0)
            {
                return true;
            }
        }
        return false;
    }
}

/// <summary>Membership in an inclusive range.</summary>
internal readonly struct RangePredicate(FieldValueData low, FieldValueData high) : IValuePredicate
{
    private readonly BoundLiteral _Low = new(low);
    private readonly BoundLiteral _High = new(high);

    /// <inheritdoc />
    public bool Test(in FieldValueData value) =>
        FilterCompare.Compare(value, _Low.For(value.Type)) >= 0 && FilterCompare.Compare(value, _High.For(value.Type))
            <= 0;
}

/// <summary>Ordinal substring test on string values.</summary>
internal readonly struct ContainsPredicate(string needle) : IValuePredicate
{
    private readonly string _Needle = needle;

    /// <inheritdoc />
    public bool Test(in FieldValueData value) =>
        value.Type == FieldType.String
        && value.TryGetAsString(out string text)
        && text.Contains(_Needle, StringComparison.Ordinal);
}

/// <summary>
/// Regular-expression test on string values. A <see cref="RegexMatchTimeoutException"/> from a backtracking pattern is
/// not
/// handled here; <see cref="FilterRuntime.Matches"/> catches it once around the whole value walk.
/// </summary>
internal readonly struct MatchesPredicate(Regex regex) : IValuePredicate
{
    private readonly Regex _Regex = regex;

    /// <inheritdoc />
    public bool Test(in FieldValueData value) =>
        value.Type == FieldType.String
        && value.TryGetAsString(out string text)
        && _Regex.IsMatch(text);
}

/// <summary>
/// Captures the first value it sees and always reports a match, which ends the value walk after one value. Used by
/// flank to take a single sample per packet. Mutable struct: pass it by <c>ref</c>, a copy would lose the capture.
/// </summary>
internal struct CapturePredicate : IValuePredicate
{
    /// <summary>The captured value; only meaningful when <see cref="HasValue"/> is set.</summary>
    public FieldValueData Captured;

    /// <summary>Whether a value was captured.</summary>
    public bool HasValue;

    /// <inheritdoc />
    public bool Test(in FieldValueData value)
    {
        Captured = value;
        HasValue = true;
        return true;
    }
}

#endregion
