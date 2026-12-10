// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core.Fields;

/// <summary>
/// Writable cursor for building the field tree. A field's value and custom text are final when appended.
/// Occupies exactly 16 bytes (Packet reference 8 B + index 2 B + padding 2 B + field id 4 B).
/// Keeping it at 16 bytes or less lets ABIs that return 16-byte structs in two registers (System V x64, Arm64) return a
/// cursor from every <c>Append</c> / <c>Prepend</c> / <c>InsertAfter</c> call without a hidden return buffer; Windows
/// x64 returns only
/// up to 8 bytes in registers and still uses a return buffer there. The <see cref="FieldId"/> is cached in the cursor
/// so that
/// building a child does not have to look it up again in the packet's field storage.
/// <para>
/// The <see cref="ParseContext"/> is not embedded in the cursor; it is threaded explicitly as an
/// <c>in</c> parameter only on the dispatch methods (<c>TryCallNextProtocol*</c>). The
/// field-building methods (Append/Prepend/InsertAfter variants) do not take a context —
/// presence recording happens eagerly via <see cref="ParseContext"/> in <c>Parse</c>, never
/// during field construction.
/// The same cursor type serves both eager parsing (in <c>Parse</c>, with a context for
/// dispatch) and lazy population (in a <see cref="LazyPopulator"/>, where no context is
/// supplied; callbacks must keep dispatch and index updates on the parse path).
/// </para>
/// <para>
/// This is a ref struct — cannot be stored in collections or captured by a closure, so a lazy populator receives its
/// parent cursor as a parameter; it cannot capture one.
/// </para>
/// <para>
/// <b>Thread-safety:</b> a cursor is a stack-only value used by the thread that parses the packet (or, after the packet
/// is
/// sealed, by the thread running a lazy populator, which the packet guarantees is exclusive per container). It adds no
/// synchronization of its own; the packet's append and materialization paths provide it.
/// </para>
/// <para>
/// <b>Misuse:</b> <c>default(MutField)</c> has a null packet; <see cref="IsValid"/> is false and most members throw
/// <see cref="NullReferenceException"/> on it. Check <see cref="IsValid"/> when a cursor may come from a
/// <c>default</c>.
/// The formatting members are the exception: they never throw and give the empty line for such a cursor.
/// </para>
/// <para>
/// <b>Display line:</b> <see cref="ToString()"/> and
/// <see cref="TryFormat(Span{char}, out int, ReadOnlySpan{char}, IFormatProvider?)"/>
/// give the same default display line as <see cref="Field"/> for the field as built so far (the custom text alone when
/// set,
/// else the UI name for a field without a value, else UI name, <c>": "</c>, and the value's default string).
/// </para>
/// </summary>
[CustomTextLadders]
public readonly ref partial struct MutField : ISpanFormattable, IUtf8SpanFormattable
{
    #region Cursor identity and construction

    /// <summary>The owning packet. Null only for <c>default(MutField)</c>.</summary>
    public readonly Packet Packet { get; }

    /// <summary>
    /// Index of this field in the packet's field storage (a <see cref="ushort"/>, like every tree link in the storage).
    /// <c>0</c> is the synthetic root. <see cref="FieldBody.SkipStorageIndex"/> is returned by appends on a
    /// <see cref="FieldTreeMode.Skip"/> packet, where no tree exists. <see cref="FieldBody.NullIndex"/> means "no
    /// field".
    /// </summary>
    internal readonly ushort StorageIndex { get; }

    /// <summary>The registered field id, including on tree-free cursors.</summary>
    public readonly FieldId FieldId { get; }

    /// <summary>Builds a cursor for a stored field or a field emitted during a Skip parse.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal MutField(Packet packet, ushort index, FieldId fieldId)
    {
        Packet = packet;
        StorageIndex = index;
        FieldId = fieldId;
    }

    #endregion

    #region Reading values, buffers, and tree shape

    /// <summary>
    /// Whether this field reference points to a valid packet and index. False only for <c>default(MutField)</c> or a
    /// cursor
    /// whose index is <see cref="FieldBody.NullIndex"/>; the skip-tree index counts as valid.
    /// </summary>
    /// <remarks>
    /// Sync: <c>FieldDisplayLine</c> repeats the condition for the cursors it formats (no packet, or the null index).
    /// </remarks>
    public readonly bool IsValid
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Packet is not null && StorageIndex != FieldBody.NullIndex;
    }

    /// <summary>False when the owning packet was parsed with <see cref="FieldTreeMode.Skip"/>.</summary>
    public readonly bool HasFieldTree
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Packet.HasFieldTree;
    }

    /// <summary>Returns <see cref="StorageIndex"/> when backed by a stored slot, or throws for non-root Skip
    /// cursors.</summary>
    /// <exception cref="InvalidOperationException">Skip mode and <see cref="StorageIndex"/> is not 0.</exception>
    private ushort _ReadableIndex
    {
        get
        {
            if (!HasFieldTree && StorageIndex != 0)
            {
                ThrowHelpers.ThrowSkipFieldTreeValue();
            }
            return StorageIndex;
        }
    }

    /// <summary>Gets the field's metadata from the stack registry (a registry lookup by <see cref="FieldId"/>, not a
    /// stored reference).</summary>
    public readonly FieldInfo? FieldInfo => Packet.Stack.GetField(FieldId);

    /// <summary>Whether this parser has any consumer for field output. A retained tree, parse hooks or
    /// an active field consumer requires fields. Dispatch, validation, effects and index recording remain parser
    /// work.</summary>
    public readonly bool HasFieldConsumers => Packet.HasFieldConsumers;

    /// <summary>Whether details of an ordinary container are needed in this parse. A retained tree keeps them;
    /// a tree-free parser emits them for a matching cache or observer selection.</summary>
    /// <param name="id">The id of the container whose details would otherwise be deferred.</param>
    public readonly bool WantsFieldContents(FieldId id) => Packet.HasFieldTree || Packet.WantsSkipContents(id);

    /// <summary>
    /// The field's value, as a reference to the field's own storage (see <see cref="Field.Value"/> for what a reference
    /// saves
    /// over a copy).
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The packet was parsed with <see cref="FieldTreeMode.Skip"/> and this cursor denotes a field below the root.
    /// The callback receives its input in <see cref="LazyContext.Input"/>.
    /// </exception>
    public readonly ref readonly FieldValue Value
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            return ref Packet.GetFieldRef(_ReadableIndex).Value;
        }
    }

    /// <summary>
    /// Optional custom display text (check <see cref="LazyString.IsNull"/> for absence), as a reference to the field's
    /// own
    /// storage.
    /// </summary>
    /// <remarks>
    /// Reading this property never evaluates a deferred text. The string is built once however it is read (see
    /// <see cref="LazyString"/>); evaluating through the reference (<c>field.CustomText.AsString</c>) additionally
    /// replaces the
    /// deferred object in the packet's storage by its string, which a copy (<c>LazyString text = field.CustomText;</c>)
    /// does not.
    /// </remarks>
    /// <exception cref="InvalidOperationException">Same condition as <see cref="Value"/>.</exception>
    public readonly ref readonly LazyString CustomText
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            return ref Packet.GetFieldRef(_ReadableIndex).CustomText;
        }
    }

    /// <summary>
    /// Stores owned bytes on the packet for nested parse and effect keys, or names why it could not. This is the only
    /// way to
    /// attach a buffer; it is safe for every protocol because it carries no limit that a caller could leave out or
    /// loosen.
    /// </summary>
    /// <param name="buffer">
    /// Reassembled, decoded, unmasked, or inflated bytes that outlive this parse (not a pooled or stack buffer); the
    /// packet keeps
    /// the memory itself, no copy.
    /// </param>
    /// <param name="bound">The stored slice to hand to the nested parse; empty when the method returns
    /// <see langword="false"/>.</param>
    /// <param name="failure">
    /// <see cref="BufferBindFailure.TableFull"/> when the packet holds 255 buffers,
    /// <see cref="BufferBindFailure.Sealed"/> after
    /// Seal, else <see cref="BufferBindFailure.None"/>.
    /// </param>
    /// <returns><see langword="true"/> when the buffer was stored; a refused bind changes nothing.</returns>
    /// <remarks>
    /// <para>The packet decides only whether a slot is free (255, the effect-layer key packs the index in bits 63–56).
    /// It does not
    /// know the calling protocol and has no byte limit. A protocol that derives bytes from untrusted input, where one
    /// packet can
    /// complete many messages, applies its own per-packet total: read <see cref="BoundBytes"/>, refuse when
    /// <c>BoundBytes + buffer.Length</c> would pass the protocol's setting, and name that setting in the error. Bytes
    /// that a
    /// bounded reassembly buffer already held (a TCP PDU, an IP datagram) need no such total.</para>
    /// <para>Pass the returned slice, not <paramref name="buffer"/>, to the nested parse; an empty
    /// <paramref name="bound"/> means
    /// "do not nest-parse". Thread-safety: one writer until the packet is sealed.</para>
    /// <para>Invariant: bind the same buffers in the same order on every parse of a packet, whatever the parse mode
    /// (field
    /// tree, skip, index, consumers). The buffer index is part of every later <see cref="TryGetEffectLayerKey"/>, so a
    /// bind
    /// that only one mode makes shifts the keys of all layers parsed after it, and a replay finds another layer's
    /// record or
    /// none. Never make a bind depend on <see cref="HasFieldTree"/>, <see cref="WantsFieldContents"/>, or an
    /// index.</para>
    /// </remarks>
    /// <seealso cref="BoundBytes"/>
    /// <seealso cref="BufferBindFailure"/>
    /// <seealso cref="TryGetEffectLayerKey"/>
    public readonly bool TryBindBuffer(ReadOnlyMemory<byte> buffer, out ReadOnlyMemory<byte> bound,
        out BufferBindFailure failure)
        => Packet.TryBindBuffer(buffer, out bound, out failure);

    /// <summary>
    /// Number of bytes bound to the packet so far through <see cref="TryBindBuffer"/>, whichever protocol bound them; 0
    /// for a
    /// packet that has bound nothing, and again 0 for every parse of a recycled packet.
    /// </summary>
    /// <remarks>
    /// A protocol compares it with its own per-packet setting before it binds derived bytes. The sum counts the bytes
    /// of every
    /// protocol together, so the total a setting bounds is the memory the packet pins when that protocol binds.
    /// </remarks>
    /// <seealso cref="TryBindBuffer"/>
    public readonly ulong BoundBytes => Packet.AdditionalBufferBytes;

    /// <summary>
    /// Packs the location of <paramref name="data"/> inside this packet's buffers into an
    /// effect-store layer key. Returns <see langword="false"/> when <paramref name="data"/> is
    /// not a slice of a packet buffer or the packed index/offset does not fit.
    /// </summary>
    /// <param name="data">A slice of the frame or of a buffer bound with <see cref="TryBindBuffer"/>, typically the
    /// <c>data</c> argument of Parse.</param>
    /// <param name="key">The packed layer key (buffer index in bits 63–56, byte offset in bits 55–0) on success; 0 on a
    /// miss.</param>
    /// <returns><see langword="true"/> when <paramref name="data"/> is a packable packet slice.</returns>
    /// <remarks>
    /// The key is stable across the first parse and every replay only while every protocol binds mode-independently
    /// (see the
    /// invariant on <see cref="TryBindBuffer"/>).
    /// </remarks>
    /// <seealso cref="TryBindBuffer"/>
    public readonly bool TryGetEffectLayerKey(ReadOnlyMemory<byte> data, out ulong key)
        => Packet.TryGetEffectLayerKey(data, out key);

    /// <summary>
    /// True only when this cursor is valid and its storage index is 0.
    /// A default cursor is not the root.
    /// </summary>
    public readonly bool IsRoot
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Packet is not null && StorageIndex == 0;
    }

    /// <summary>
    /// Whether this field has child fields.
    /// When <paramref name="materialize"/> is <see langword="true"/>, lazy children are populated first.
    /// When <see langword="false"/>, an unmaterialized lazy container reports no children.
    /// </summary>
    /// <param name="materialize">Whether to materialize lazy children before checking.</param>
    /// <returns>
    /// <see langword="true"/> when at least one child is linked; always <see langword="false"/> on a
    /// <see cref="FieldTreeMode.Skip"/> packet.
    /// </returns>
    /// <remarks>
    /// Calls <see cref="Packet.PrepareChildRead"/> when <paramref name="materialize"/> is <see langword="true"/>, which
    /// populates a pending container and joins the packet writer if another thread is finishing an expansion on a
    /// sealed packet.
    /// Cost: one flag test and one slot read, plus a populator run when <paramref name="materialize"/> is true and the
    /// field is lazy.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly bool HasChildren(bool materialize)
    {
        // A skip packet keeps no tree, so there is never a child to report.
        if (!HasFieldTree)
        {
            return false;
        }

        // Populate a lazy container first when asked; otherwise its link list is still empty and the answer would be a
        // false "no children". A direct read of a new child can also depend on its outer populator.
        if (materialize)
        {
            Packet.PrepareChildRead(StorageIndex);
        }
        return Packet.GetFieldRef(StorageIndex).FirstChildIndex != FieldBody.NullIndex;
    }

    /// <summary>
    /// Number of direct children.
    /// When <paramref name="materialize"/> is <see langword="true"/>, lazy children are populated first.
    /// When <see langword="false"/>, an unmaterialized lazy container reports zero children.
    /// </summary>
    /// <param name="materialize">Whether to materialize lazy children before counting.</param>
    /// <returns>The number of direct children; 0 on a <see cref="FieldTreeMode.Skip"/> packet. Saturates at
    /// <see cref="ushort.MaxValue"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly ushort ChildCount(bool materialize)
    {
        // A skip packet keeps no tree.
        if (!HasFieldTree)
        {
            return 0;
        }

        // Same materialize-before-read rule as HasChildren: a lazy container counts zero until it is populated.
        if (materialize)
        {
            Packet.PrepareChildRead(StorageIndex);
        }
        return Packet.GetFieldRef(StorageIndex).ChildCount;
    }

    /// <summary>
    /// Whether this field is lazy (has deferred children that need materialization).
    /// Internal so the lazy mechanism stays transparent to external consumers.
    /// </summary>
    internal readonly bool NeedsLazyMaterialization
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Packet.GetFieldRef(StorageIndex).IsLazyPending;
    }

    #endregion

    #region Default string representation

    // The default display line of the field being built, by the same rule as Field.ToString: FieldDisplayLine builds it
    // for both
    // cursors. Read deferred texts after their formatter state is complete, as the first read freezes the result.

    /// <summary>
    /// Returns the default display line of this field as built so far (see <see cref="Field.ToString()"/> for the rule
    /// and for
    /// the line of a field id that the stack does not know).
    /// </summary>
    /// <returns>
    /// The line. Never throws: a default (invalid) cursor gives the empty string; a cursor of a
    /// <see cref="FieldTreeMode.Skip"/>
    /// packet other than its root, which keeps no value or text, gives the label alone (also inside a populator); a
    /// deferred text
    /// whose formatter threw shows <see cref="LazyString.FormatFailedText"/>. Allocates the result string; use
    /// <see cref="TryFormat(Span{char}, out int, ReadOnlySpan{char}, IFormatProvider?)"/> to avoid it.
    /// </returns>
    /// <remarks>
    /// Reading builds a deferred custom text and freezes it for every copy (see <see cref="LazyString"/>), so a text
    /// that the
    /// dissector completes later in the parse must not be read before then, also not by a debugger or a log line. The
    /// line is not
    /// escaped (see <see cref="Field.ToString()"/>).
    /// </remarks>
    /// <seealso cref="Field.ToString()"/>
    public readonly override string ToString() => FieldDisplayLine.GetLine(Packet, StorageIndex, FieldId);

    /// <summary>Returns <see cref="ToString()"/>; both arguments are ignored (every field has exactly one default
    /// line).</summary>
    /// <param name="format">Ignored.</param>
    /// <param name="formatProvider">Ignored; numbers use the invariant culture.</param>
    /// <returns>The same line as <see cref="ToString()"/>.</returns>
    public readonly string ToString(string? format, IFormatProvider? formatProvider) => ToString();

    /// <summary>Formats the default display line into a character span; reports failure when it does not fit.</summary>
    /// <param name="destination">Target span.</param>
    /// <param name="charsWritten">Characters written; 0 when the method returns <see langword="false"/>.</param>
    /// <param name="format">Ignored.</param>
    /// <param name="provider">Ignored; numbers use the invariant culture.</param>
    /// <returns>
    /// <see langword="false"/> when <paramref name="destination"/> is too small. A default (invalid) cursor gives the
    /// empty line
    /// (true, 0 written); a non-root cursor of a skip-tree packet gives the label alone.
    /// </returns>
    /// <remarks>Perf: writes straight into <paramref name="destination"/>; no allocation.</remarks>
    public readonly bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format,
        IFormatProvider? provider)
        => FieldDisplayLine.TryFormat(Packet, StorageIndex, FieldId, destination, out charsWritten);

    /// <summary>Formats the default display line as UTF-8; same cases and failure contract as the character
    /// overload.</summary>
    /// <param name="utf8Destination">Target span.</param>
    /// <param name="bytesWritten">Bytes written; 0 when the method returns <see langword="false"/>.</param>
    /// <param name="format">Ignored.</param>
    /// <param name="provider">Ignored; numbers use the invariant culture.</param>
    /// <returns><see langword="false"/> when <paramref name="utf8Destination"/> is too small.</returns>
    public readonly bool TryFormat(Span<byte> utf8Destination, out int bytesWritten, ReadOnlySpan<char> format,
        IFormatProvider? provider)
        => FieldDisplayLine.TryFormat(Packet, StorageIndex, FieldId, utf8Destination, out bytesWritten);

    #endregion

    #region Packet Info

    /// <summary>
    /// Sets the one-line summary of the whole packet (the text a packet list shows), replacing the summary set so far.
    /// </summary>
    /// <param name="info">The deferred summary text; evaluated on the first read of <see cref="PacketInfo"/>.</param>
    /// <remarks>
    /// Valid while the packet is parsed. The packet reads the summary once, when the root protocol appends its
    /// <c>packet.info</c> field after the dissectors returned; changes after sealing throw
    /// <see cref="InvalidOperationException"/>.
    /// The summary is held beside the field tree, so it works on a <see cref="FieldTreeMode.Skip"/> packet too. Cost:
    /// one field write.
    /// </remarks>
    public readonly void SetPacketInfo(LazyString info) => Packet.SetInfo(info);

    /// <summary>Adds text after the summary set so far, so each protocol of the stack can contribute its part in parse
    /// order.</summary>
    /// <param name="suffix">The deferred text to add after the current summary; becomes the summary when none is
    /// set.</param>
    /// <remarks>
    /// Same timing and tree-mode behavior as <see cref="SetPacketInfo"/>. When a summary is already set, both texts are
    /// evaluated at once and joined into a plain string (see <see cref="LazyString.Append"/>); a deferred text is only
    /// kept
    /// deferred while it is the sole part.
    /// </remarks>
    public readonly void AppendToPacketInfo(LazyString suffix) => Packet.AppendToInfo(suffix);

    /// <summary>Adds text before the summary set so far, so an outer protocol can lead with its part.</summary>
    /// <param name="prefix">The deferred text to add before the current summary; becomes the summary when none is
    /// set.</param>
    /// <remarks>Same timing, tree-mode behavior, and evaluation rule as <see cref="AppendToPacketInfo"/>.</remarks>
    public readonly void PrependToPacketInfo(LazyString prefix) => Packet.PrependToInfo(prefix);

    /// <summary>The packet summary built so far. Reading evaluates the deferred text and freezes it (see
    /// <see cref="LazyString"/>).</summary>
    public readonly string PacketInfo => Packet.Info;

    #endregion

    #region Adding fields

    /// <summary>Appends a field as the last child of this field.</summary>
    /// <param name="fieldId">The registered field; an id of another stack is not detected.</param>
    /// <param name="value">The value to store; copied into the packet.</param>
    /// <returns>
    /// The cursor of the new field. In a parse without a field tree (<see cref="FieldTreeMode.Skip"/>) no field is
    /// stored: the
    /// cursor then has <see cref="FieldBody.SkipStorageIndex"/> as its storage index, still serves as the parent of
    /// further
    /// appends, and reads of its value throw (see <see cref="Value"/>). Field observers and the value cache still see
    /// the field.
    /// </returns>
    /// <exception cref="FieldAppendException">
    /// The packet holds the maximum number of fields: 65 533 including the root; one more slot stays free for the error
    /// field
    /// that records this failure.
    /// </exception>
    /// <remarks>
    /// Cost: no allocation; one slot write and the link writes. Parse thread only before the packet is sealed; a lazy
    /// populator
    /// appends under the claim the packet gives it.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly MutField Append(FieldId fieldId, FieldValue value)
        => new(Packet, Packet.AppendChild(StorageIndex, fieldId, value), fieldId);

    /// <summary>Appends a field as the last child of this field, with custom display text.</summary>
    /// <param name="fieldId">The registered field; an id of another stack is not detected.</param>
    /// <param name="value">The value to store; copied into the packet.</param>
    /// <param name="customText">
    /// The text shown for the field instead of the default line; a default (absent) text means "no custom text".
    /// A deferred text is evaluated on first read, and a text that a dissector completes after the append must not be
    /// read before.
    /// </param>
    /// <returns>The cursor of the new field; see <see cref="Append(FieldId, FieldValue)"/> for the cursor in Skip
    /// mode.</returns>
    /// <exception cref="FieldAppendException">The packet holds the maximum number of fields.</exception>
    /// <remarks>
    /// The text is attached before the field becomes visible, so field observers and the value cache see it. Build the
    /// text only
    /// when <see cref="WantsCustomText"/> is true, or use a typed overload, which does so.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly MutField AppendWithCustomText(FieldId fieldId, FieldValue value, LazyString customText)
        => new(Packet, Packet.AppendChildWithCustomText(StorageIndex, fieldId, value, customText), fieldId);

    /// <summary>Prepends a field as the first child of this field (before all existing children).</summary>
    /// <param name="fieldId">The registered field; an id of another stack is not detected.</param>
    /// <param name="value">The value to store; copied into the packet.</param>
    /// <returns>The cursor of the new field; see <see cref="Append(FieldId, FieldValue)"/> for the cursor in Skip
    /// mode.</returns>
    /// <exception cref="FieldAppendException">The packet holds the maximum number of fields.</exception>
    /// <remarks>Same cost and threading as <see cref="Append(FieldId, FieldValue)"/>.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly MutField Prepend(FieldId fieldId, FieldValue value)
        => new(Packet, Packet.PrependChild(StorageIndex, fieldId, value), fieldId);

    /// <summary>Prepends a field as the first child of this field, with custom display text.</summary>
    /// <param name="fieldId">The registered field; an id of another stack is not detected.</param>
    /// <param name="value">The value to store; copied into the packet.</param>
    /// <param name="customText">The text shown for the field instead of the default line; default means "no custom
    /// text".</param>
    /// <returns>The cursor of the new field; see <see cref="Append(FieldId, FieldValue)"/> for the cursor in Skip
    /// mode.</returns>
    /// <exception cref="FieldAppendException">The packet holds the maximum number of fields.</exception>
    /// <remarks>See <see cref="AppendWithCustomText(FieldId, FieldValue, LazyString)"/> for the text rules.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly MutField PrependWithCustomText(FieldId fieldId, FieldValue value, LazyString customText)
        => new(Packet, Packet.PrependChildWithCustomText(StorageIndex, fieldId, value, customText), fieldId);

    /// <summary>Inserts a field right after this field, as its next sibling.</summary>
    /// <param name="fieldId">The registered field; an id of another stack is not detected.</param>
    /// <param name="value">The value to store; copied into the packet.</param>
    /// <returns>The cursor of the new field; see <see cref="Append(FieldId, FieldValue)"/> for the cursor in Skip
    /// mode.</returns>
    /// <exception cref="FieldAppendException">This field is the root (it has no siblings), or the packet holds the
    /// maximum number of fields.</exception>
    /// <remarks>Same cost and threading as <see cref="Append(FieldId, FieldValue)"/>.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly MutField InsertAfter(FieldId fieldId, FieldValue value)
        => new(Packet, Packet.InsertAfter(StorageIndex, fieldId, value), fieldId);

    /// <summary>Inserts a field right after this field, as its next sibling, with custom display text.</summary>
    /// <param name="fieldId">The registered field; an id of another stack is not detected.</param>
    /// <param name="value">The value to store; copied into the packet.</param>
    /// <param name="customText">The text shown for the field instead of the default line; default means "no custom
    /// text".</param>
    /// <returns>The cursor of the new field; see <see cref="Append(FieldId, FieldValue)"/> for the cursor in Skip
    /// mode.</returns>
    /// <exception cref="FieldAppendException">This field is the root, or the packet holds the maximum number of
    /// fields.</exception>
    /// <remarks>See <see cref="AppendWithCustomText(FieldId, FieldValue, LazyString)"/> for the text rules.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly MutField InsertAfterWithCustomText(FieldId fieldId, FieldValue value, LazyString customText)
        => new(Packet, Packet.InsertAfterWithCustomText(StorageIndex, fieldId, value, customText), fieldId);

    #region Typed custom text overloads

    // The typed AppendWithCustomText / PrependWithCustomText / InsertAfterWithCustomText overloads and their Lazy forms
    // (81 overloads, 1 to 9 text parts across eager, short-lazy, and explicit-input-lazy families) are generated by
    // NetworkInspector.Generators (MutFieldLadderGenerator, triggered by [CustomTextLadders] on this struct) into
    // MutField.CustomTextLadders.g.cs. They all follow one pattern:
    //  1. Ask the packet whether anyone will read custom text for this field (a field tree stores it, an attached value
    // cache records display text, or an observer of the parse asked for display text through
    // ParseObserver.DisplayText).
    //     If not (a Skip parse without a display-text cache or observer), append WITHOUT text and return;
    //     the arguments are never captured, so nothing is allocated for text nobody reads.
    //  2. Otherwise capture the arguments as a value tuple and defer the formatting with LazyString.FormatLazy, so
    //     the text
    //     is built only when it is first read. The formatter is a static lambda (no closure over locals, so no per-call
    //     delegate allocation); the arguments are joined without separators using the invariant culture.
    // The arity ladders (one overload per argument count) exist instead of a params array or a string.Format call
    // because a
    // params array allocates on every call and boxes value-type arguments before formatting is even needed, which would
    // defeat step 1 on the hot path. A new arity or a change of the pattern is made once, in the template of the
    // generator.
    // Sync: NetworkInspector.Generators/MutFieldLadderGenerator.cs (the template and the XML documentation of the
    // overloads).

    /// <summary>
    /// Whether custom display text or custom representation should be built for
    /// <paramref name="fieldId"/>. True when a field tree will store it, an attached value cache records display text
    /// for
    /// the field, or an observer of the parse asked for display text (<c>ParseObserver.DisplayText</c>).
    /// </summary>
    /// <param name="fieldId">The field whose text the caller is about to build.</param>
    /// <returns>
    /// <see langword="true"/> when somebody reads the text; <see langword="false"/> when building it would be wasted
    /// work.
    /// </returns>
    /// <remarks>
    /// Use it to guard an expensive text that is built by hand. The typed overloads of the <c>...WithCustomText</c>
    /// members
    /// ask it themselves. Parse thread only; the answer holds for the running parse.
    /// </remarks>
    public readonly bool WantsCustomText(FieldId fieldId) => Packet.WantsCustomText(fieldId);

    #endregion

    #endregion

    #region Lazy containers

    /// <summary>Inserts a deferred container as the last child.</summary>
    /// <param name="fieldId">The registered field id.</param>
    /// <param name="value">The published container value and default callback input.</param>
    /// <param name="populator">The callback that builds the children when requested.</param>
    /// <returns>The cursor on the new container.</returns>
    /// <exception cref="FieldAppendException">The callback is null, capacity is exhausted or this insertion is outside
    /// the writer's claim.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly MutField AppendLazy(
        FieldId fieldId, FieldValue value, LazyPopulator populator)
        => Packet.InsertLazy(Packet.InsertKind.AppendLazy, StorageIndex, fieldId, in value, default, populator,
            in value, null, useContainerValue: true);

    /// <summary>Inserts a deferred container as the last child.</summary>
    /// <param name="fieldId">The registered field id.</param>
    /// <param name="value">The published container value.</param>
    /// <param name="populator">The callback that builds the children when requested.</param>
    /// <param name="input">The separate value passed to the callback in Build and Skip.</param>
    /// <param name="shared">Optional shared data for the callback.</param>
    /// <returns>The cursor on the new container.</returns>
    /// <exception cref="FieldAppendException">The callback is null, capacity is exhausted or this insertion is outside
    /// the writer's claim.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly MutField AppendLazy(
        FieldId fieldId, FieldValue value, LazyPopulator populator, in FieldValue input, object? shared)
        => Packet.InsertLazy(Packet.InsertKind.AppendLazy, StorageIndex, fieldId, in value, default, populator,
            in input, shared);

    /// <summary>Inserts a deferred container as the last child with custom display text.</summary>
    /// <param name="fieldId">The registered field id.</param>
    /// <param name="value">The published container value and default callback input.</param>
    /// <param name="customText">The display text stored with the field.</param>
    /// <param name="populator">The callback that builds the children when requested.</param>
    /// <returns>The cursor on the new container.</returns>
    /// <exception cref="FieldAppendException">The callback is null, capacity is exhausted or this insertion is outside
    /// the writer's claim.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly MutField AppendLazyWithCustomText(
        FieldId fieldId, FieldValue value, LazyString customText, LazyPopulator populator)
        => Packet.InsertLazy(Packet.InsertKind.AppendLazy, StorageIndex, fieldId, in value, customText, populator,
            in value, null, useContainerValue: true);

    /// <summary>Inserts a deferred container as the last child with custom display text.</summary>
    /// <param name="fieldId">The registered field id.</param>
    /// <param name="value">The published container value.</param>
    /// <param name="customText">The display text stored with the field.</param>
    /// <param name="populator">The callback that builds the children when requested.</param>
    /// <param name="input">The separate value passed to the callback in Build and Skip.</param>
    /// <param name="shared">Optional shared data for the callback.</param>
    /// <returns>The cursor on the new container.</returns>
    /// <exception cref="FieldAppendException">The callback is null, capacity is exhausted or this insertion is outside
    /// the writer's claim.</exception>
    public readonly MutField AppendLazyWithCustomText(
        FieldId fieldId, FieldValue value, LazyString customText, LazyPopulator populator, in FieldValue input,
            object? shared)
        => Packet.InsertLazy(Packet.InsertKind.AppendLazy, StorageIndex, fieldId, in value, customText, populator,
            in input, shared);

    /// <summary>Inserts a deferred container as the first child.</summary>
    /// <param name="fieldId">The registered field id.</param>
    /// <param name="value">The published container value and default callback input.</param>
    /// <param name="populator">The callback that builds the children when requested.</param>
    /// <returns>The cursor on the new container.</returns>
    /// <exception cref="FieldAppendException">The callback is null, capacity is exhausted or this insertion is outside
    /// the writer's claim.</exception>
    public readonly MutField PrependLazy(
        FieldId fieldId, FieldValue value, LazyPopulator populator)
        => Packet.InsertLazy(Packet.InsertKind.PrependLazy, StorageIndex, fieldId, in value, default, populator,
            in value, null, useContainerValue: true);

    /// <summary>Inserts a deferred container as the first child.</summary>
    /// <param name="fieldId">The registered field id.</param>
    /// <param name="value">The published container value.</param>
    /// <param name="populator">The callback that builds the children when requested.</param>
    /// <param name="input">The separate value passed to the callback in Build and Skip.</param>
    /// <param name="shared">Optional shared data for the callback.</param>
    /// <returns>The cursor on the new container.</returns>
    /// <exception cref="FieldAppendException">The callback is null, capacity is exhausted or this insertion is outside
    /// the writer's claim.</exception>
    public readonly MutField PrependLazy(
        FieldId fieldId, FieldValue value, LazyPopulator populator, in FieldValue input, object? shared)
        => Packet.InsertLazy(Packet.InsertKind.PrependLazy, StorageIndex, fieldId, in value, default, populator,
            in input, shared);

    /// <summary>Inserts a deferred container as the first child with custom display text.</summary>
    /// <param name="fieldId">The registered field id.</param>
    /// <param name="value">The published container value and default callback input.</param>
    /// <param name="customText">The display text stored with the field.</param>
    /// <param name="populator">The callback that builds the children when requested.</param>
    /// <returns>The cursor on the new container.</returns>
    /// <exception cref="FieldAppendException">The callback is null, capacity is exhausted or this insertion is outside
    /// the writer's claim.</exception>
    public readonly MutField PrependLazyWithCustomText(
        FieldId fieldId, FieldValue value, LazyString customText, LazyPopulator populator)
        => Packet.InsertLazy(Packet.InsertKind.PrependLazy, StorageIndex, fieldId, in value, customText, populator,
            in value, null, useContainerValue: true);

    /// <summary>Inserts a deferred container as the first child with custom display text.</summary>
    /// <param name="fieldId">The registered field id.</param>
    /// <param name="value">The published container value.</param>
    /// <param name="customText">The display text stored with the field.</param>
    /// <param name="populator">The callback that builds the children when requested.</param>
    /// <param name="input">The separate value passed to the callback in Build and Skip.</param>
    /// <param name="shared">Optional shared data for the callback.</param>
    /// <returns>The cursor on the new container.</returns>
    /// <exception cref="FieldAppendException">The callback is null, capacity is exhausted or this insertion is outside
    /// the writer's claim.</exception>
    public readonly MutField PrependLazyWithCustomText(
        FieldId fieldId, FieldValue value, LazyString customText, LazyPopulator populator, in FieldValue input,
            object? shared)
        => Packet.InsertLazy(Packet.InsertKind.PrependLazy, StorageIndex, fieldId, in value, customText, populator,
            in input, shared);

    /// <summary>Inserts a deferred container as the next sibling.</summary>
    /// <param name="fieldId">The registered field id.</param>
    /// <param name="value">The published container value and default callback input.</param>
    /// <param name="populator">The callback that builds the children when requested.</param>
    /// <returns>The cursor on the new container.</returns>
    /// <exception cref="FieldAppendException">The callback is null, capacity is exhausted or this insertion is outside
    /// the writer's claim.</exception>
    public readonly MutField InsertAfterLazy(
        FieldId fieldId, FieldValue value, LazyPopulator populator)
        => Packet.InsertLazy(Packet.InsertKind.AfterLazy, StorageIndex, fieldId, in value, default, populator, in value,
            null, useContainerValue: true);

    /// <summary>Inserts a deferred container as the next sibling.</summary>
    /// <param name="fieldId">The registered field id.</param>
    /// <param name="value">The published container value.</param>
    /// <param name="populator">The callback that builds the children when requested.</param>
    /// <param name="input">The separate value passed to the callback in Build and Skip.</param>
    /// <param name="shared">Optional shared data for the callback.</param>
    /// <returns>The cursor on the new container.</returns>
    /// <exception cref="FieldAppendException">The callback is null, capacity is exhausted or this insertion is outside
    /// the writer's claim.</exception>
    public readonly MutField InsertAfterLazy(
        FieldId fieldId, FieldValue value, LazyPopulator populator, in FieldValue input, object? shared)
        => Packet.InsertLazy(Packet.InsertKind.AfterLazy, StorageIndex, fieldId, in value, default, populator, in input,
            shared);

    /// <summary>Inserts a deferred container as the next sibling with custom display text.</summary>
    /// <param name="fieldId">The registered field id.</param>
    /// <param name="value">The published container value and default callback input.</param>
    /// <param name="customText">The display text stored with the field.</param>
    /// <param name="populator">The callback that builds the children when requested.</param>
    /// <returns>The cursor on the new container.</returns>
    /// <exception cref="FieldAppendException">The callback is null, capacity is exhausted or this insertion is outside
    /// the writer's claim.</exception>
    public readonly MutField InsertAfterLazyWithCustomText(
        FieldId fieldId, FieldValue value, LazyString customText, LazyPopulator populator)
        => Packet.InsertLazy(Packet.InsertKind.AfterLazy, StorageIndex, fieldId, in value, customText, populator,
            in value, null, useContainerValue: true);

    /// <summary>Inserts a deferred container as the next sibling with custom display text.</summary>
    /// <param name="fieldId">The registered field id.</param>
    /// <param name="value">The published container value.</param>
    /// <param name="customText">The display text stored with the field.</param>
    /// <param name="populator">The callback that builds the children when requested.</param>
    /// <param name="input">The separate value passed to the callback in Build and Skip.</param>
    /// <param name="shared">Optional shared data for the callback.</param>
    /// <returns>The cursor on the new container.</returns>
    /// <exception cref="FieldAppendException">The callback is null, capacity is exhausted or this insertion is outside
    /// the writer's claim.</exception>
    public readonly MutField InsertAfterLazyWithCustomText(
        FieldId fieldId, FieldValue value, LazyString customText, LazyPopulator populator, in FieldValue input,
            object? shared)
        => Packet.InsertLazy(Packet.InsertKind.AfterLazy, StorageIndex, fieldId, in value, customText, populator,
            in input, shared);

    /// <summary>
    /// Materializes this field's lazy children if it is a lazy container that has not been populated yet.
    /// Useful for selective materialization during parsing when a downstream protocol needs to access
    /// specific fields from an upstream protocol (e.g., UDP reading IP addresses for checksum).
    /// Runs the populator synchronously on the calling thread; after Seal the packet makes sure only one thread runs
    /// it.
    /// </summary>
    /// <returns><see langword="true"/> if materialization was performed, <see langword="false"/> if already populated
    /// or not lazy.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly bool MaterializeIfLazy() => Packet.MaterializeLazyField(StorageIndex);

    #endregion

    #region Protocol Dispatch

    // Shared shape of the TryCallNextProtocol* methods (they differ only in the key type and table lookup):
    //  1. Resolve the dispatch table; configuration faults become Error results.
    //  2. Look up ALL protocols registered for the key (a table can map one key to several protocols).
    //  3. Fast path, 0 or 1 match: 0 is NotDispatched (a miss, not an error); 1 is a direct CallProtocol on this
    //     cursor,
    //     so the common case adds no container field and allocates nothing.
    //  4. Rare path, 2 or more matches: _DispatchMultipleProtocols wraps the alternatives in a packet.choice container.
    // The display text of the key (key.ToString) is built only on that path, so the fast path never formats the
    // key.
    // ParseContext is created once for a successful match, recording the table, key and caller that led to the callee
    // (readable
    // by the callee through its DispatchContext; only Core can write it); it is passed by 'in' everywhere else.

    /// <summary>Error when <see cref="ParseContext.Stack"/> is null (configuration fault, not a key miss).</summary>
    /// <returns>An internal-error result.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ParseResult _MissingStack() =>
        ParseError.InternalError("ParseContext has no Stack");

    /// <summary>Error when the dispatch table id is valid but not registered on this stack.</summary>
    /// <returns>A protocol-table-missing result.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ParseResult _MissingTable() =>
        ParseError.ProtocolTableMissing(null, "Dispatch table is not registered on this stack.");

    /// <summary>
    /// Error when a dispatch method of another key type is called on a table: a configuration fault of the calling
    /// protocol, not a
    /// key miss. Names the table, the key type it has, and the key type of the method.
    /// </summary>
    /// <param name="table">The resolved table.</param>
    /// <param name="used">The key type of the dispatch method that was called.</param>
    /// <returns>A protocol-table-missing result that names the table and both key types.</returns>
    /// <remarks>Cold path (the check passes on every correct call): not inlined, and the only place that allocates the
    /// text.</remarks>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ParseResult _WrongKeyType(ProtocolTable table, ProtocolTableKeyType used) =>
        ParseError.ProtocolTableMissing(
            null,
            string.Create(CultureInfo.InvariantCulture, $"Dispatch table '{table.Name}' has key type {table.KeyType}, not {used}."));

    /// <summary>Error when the dispatch table id is invalid.</summary>
    /// <returns>A protocol-table-missing result.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ParseResult _InvalidTableId() =>
        ParseError.ProtocolTableMissing(null, "Dispatch table id is invalid.");

    /// <summary>
    /// Resolves the dispatch table of a <c>TryCallNextProtocol*</c> call and checks its key type. Configuration faults
    /// (no
    /// stack in the context, invalid or unregistered table id, another key type) are returned as an Error result, never
    /// thrown,
    /// so the calling dissector propagates them like any other parse error.
    /// </summary>
    /// <param name="context">The context of the running parse.</param>
    /// <param name="tableId">The table the caller dispatches through.</param>
    /// <param name="keyType">The key type of the calling member.</param>
    /// <param name="stack">The stack of the context on success.</param>
    /// <param name="table">The table on success.</param>
    /// <param name="fault">The Error result to return on failure; default on success.</param>
    /// <returns><see langword="true"/> when the table is usable for <paramref name="keyType"/>.</returns>
    /// <remarks>Perf: four compares on the dispatch path, no allocation; a fault text is built only on the failing
    /// branch.</remarks>
    private static bool _TryResolveDispatchTable(
        in ParseContext context,
        ProtocolTableId tableId,
        ProtocolTableKeyType keyType,
        [NotNullWhen(true)] out Stack? stack,
        [NotNullWhen(true)] out ProtocolTable? table,
        out ParseResult fault)
    {
        table = null;
        stack = context.Stack;
        if (stack is null)
        {
            fault = _MissingStack();
            return false;
        }

        if (!tableId.IsValid)
        {
            fault = _InvalidTableId();
            return false;
        }

        table = stack.GetProtocolTable(tableId);
        if (table is null)
        {
            fault = _MissingTable();
            return false;
        }

        // Without this check a call of another key type reads as NotDispatched, because the lookup returns an empty
        // list for
        // another key type.
        if (table.KeyType != keyType)
        {
            fault = _WrongKeyType(table, keyType);
            return false;
        }

        fault = default;
        return true;
    }

    /// <summary>
    /// Dispatches to the next protocol by u64 key lookup.
    /// Returns Ok from the callee, <see cref="ParseResult.NotDispatched"/> when the table exists
    /// and the key has no protocol, or Error when the stack/table is missing, the table has another key type, or the
    /// callee errors.
    /// </summary>
    /// <param name="tableId">The u64-keyed dispatch table.</param>
    /// <param name="key">The key to look up.</param>
    /// <param name="data">The bytes the next protocol parses.</param>
    /// <param name="context">The context of the running parse; carries the stack.</param>
    /// <returns>
    /// The callee's result; <see cref="ParseResult.NotDispatched"/> (a miss, not an error) when no protocol is
    /// registered for
    /// <paramref name="key"/>; an Error result for a configuration fault. Two or more protocols under one key are
    /// parsed as
    /// alternatives inside a <c>packet.choice</c> container.
    /// </returns>
    /// <remarks>Parse-thread only. A miss allocates nothing and copies no context.</remarks>
    public readonly ParseResult TryCallNextProtocolU64(
        ProtocolTableId tableId, ulong key, ReadOnlyMemory<byte> data, in ParseContext context)
    {
        if (!_TryResolveDispatchTable(in context, tableId, ProtocolTableKeyType.U64, out Stack? stack,
            out ProtocolTable? table, out ParseResult fault))
        {
            return fault;
        }

        ReadOnlySpan<ProtocolId> protocols = table.GetAllU64(key);

        // Perf: the miss is the common outcome of a table lookup, so it returns before the context is copied.
        if (protocols.IsEmpty)
        {
            return ParseResult.NotDispatched;
        }

        DispatchContext dispatch = DispatchContext.ForU64(tableId, key, context.SelfProtocolId);
        return _DispatchMatched(stack, table, protocols, key, data, in context, in dispatch);
    }

    /// <summary>
    /// Dispatches to the next protocol by string key lookup.
    /// Returns Ok from the callee, <see cref="ParseResult.NotDispatched"/> when the table exists
    /// and the key has no protocol, or Error when the stack/table is missing, the table has another key type, or the
    /// callee errors.
    /// </summary>
    /// <param name="tableId">The string-keyed dispatch table.</param>
    /// <param name="key">The key to look up (ordinal comparison).</param>
    /// <param name="data">The bytes the next protocol parses.</param>
    /// <param name="context">The context of the running parse; carries the stack.</param>
    /// <returns>See <see cref="TryCallNextProtocolU64"/>.</returns>
    /// <remarks>Parse-thread only. A miss allocates nothing and copies no context.</remarks>
    public readonly ParseResult TryCallNextProtocolString(
        ProtocolTableId tableId, string key, ReadOnlyMemory<byte> data, in ParseContext context)
    {
        if (!_TryResolveDispatchTable(in context, tableId, ProtocolTableKeyType.String, out Stack? stack,
            out ProtocolTable? table, out ParseResult fault))
        {
            return fault;
        }

        ReadOnlySpan<ProtocolId> protocols = table.GetAllString(key);

        // Perf: miss first (see TryCallNextProtocolU64).
        if (protocols.IsEmpty)
        {
            return ParseResult.NotDispatched;
        }

        DispatchContext dispatch = DispatchContext.ForString(tableId, key, context.SelfProtocolId);
        return _DispatchMatched(stack, table, protocols, key, data, in context, in dispatch);
    }

    /// <summary>
    /// Dispatches to the next protocol by bytes key lookup.
    /// Returns Ok from the callee, <see cref="ParseResult.NotDispatched"/> when the table exists
    /// and the key has no protocol, or Error when the stack/table is missing, the table has another key type, or the
    /// callee errors.
    /// </summary>
    /// <param name="tableId">The bytes-keyed dispatch table.</param>
    /// <param name="key">The key to look up.</param>
    /// <param name="data">The bytes the next protocol parses.</param>
    /// <param name="context">The context of the running parse; carries the stack.</param>
    /// <returns>See <see cref="TryCallNextProtocolU64"/>.</returns>
    /// <remarks>Parse-thread only. A miss copies no context.</remarks>
    public readonly ParseResult TryCallNextProtocolBytes(
        ProtocolTableId tableId, BytesKey key, ReadOnlyMemory<byte> data, in ParseContext context)
    {
        if (!_TryResolveDispatchTable(in context, tableId, ProtocolTableKeyType.Bytes, out Stack? stack,
            out ProtocolTable? table, out ParseResult fault))
        {
            return fault;
        }

        ReadOnlySpan<ProtocolId> protocols = table.GetAllBytes(key);

        // Perf: miss first (see TryCallNextProtocolU64).
        if (protocols.IsEmpty)
        {
            return ParseResult.NotDispatched;
        }

        DispatchContext dispatch = DispatchContext.ForBytes(tableId, key, context.SelfProtocolId);
        return _DispatchMatched(stack, table, protocols, key, data, in context, in dispatch);
    }

    /// <summary>
    /// Dispatches to the next protocol by bool key lookup.
    /// Returns Ok from the callee, <see cref="ParseResult.NotDispatched"/> when the table exists
    /// and the key has no protocol, or Error when the stack/table is missing, the table has another key type, or the
    /// callee errors.
    /// </summary>
    /// <param name="tableId">The bool-keyed dispatch table.</param>
    /// <param name="key">The key to look up.</param>
    /// <param name="data">The bytes the next protocol parses.</param>
    /// <param name="context">The context of the running parse; carries the stack.</param>
    /// <returns>See <see cref="TryCallNextProtocolU64"/>.</returns>
    /// <remarks>Parse-thread only. A miss allocates nothing and copies no context.</remarks>
    public readonly ParseResult TryCallNextProtocolBool(
        ProtocolTableId tableId, bool key, ReadOnlyMemory<byte> data, in ParseContext context)
    {
        if (!_TryResolveDispatchTable(in context, tableId, ProtocolTableKeyType.Bool, out Stack? stack,
            out ProtocolTable? table, out ParseResult fault))
        {
            return fault;
        }

        ReadOnlySpan<ProtocolId> protocols = table.GetAllBool(key);

        // Perf: miss first (see TryCallNextProtocolU64).
        if (protocols.IsEmpty)
        {
            return ParseResult.NotDispatched;
        }

        DispatchContext dispatch = DispatchContext.ForBool(tableId, key, context.SelfProtocolId);
        return _DispatchMatched(stack, table, protocols, key, data, in context, in dispatch);
    }

    /// <summary>
    /// Dispatches to any protocol registered in the table.
    /// Returns Ok from the callee, <see cref="ParseResult.NotDispatched"/> when the table exists
    /// and has zero protocols, or Error when the stack/table is missing, the table has another key type, or the callee
    /// errors.
    /// </summary>
    /// <param name="tableId">The dispatch table without keys.</param>
    /// <param name="data">The bytes the next protocol parses.</param>
    /// <param name="context">The context of the running parse; carries the stack.</param>
    /// <returns>See <see cref="TryCallNextProtocolU64"/>; the miss is an empty table.</returns>
    /// <remarks>Parse-thread only. A miss allocates nothing and copies no context.</remarks>
    public readonly ParseResult TryCallNextProtocolAny(
        ProtocolTableId tableId, ReadOnlyMemory<byte> data, in ParseContext context)
    {
        if (!_TryResolveDispatchTable(in context, tableId, ProtocolTableKeyType.Any, out Stack? stack,
            out ProtocolTable? table, out ParseResult fault))
        {
            return fault;
        }

        ReadOnlySpan<ProtocolId> protocols = table.GetAllAny();

        // Perf: miss first (see TryCallNextProtocolU64).
        if (protocols.IsEmpty)
        {
            return ParseResult.NotDispatched;
        }

        DispatchContext dispatch = DispatchContext.ForAny(tableId, context.SelfProtocolId);
        return _DispatchMatched(stack, table, protocols, "*", data, in context, in dispatch);
    }

    /// <summary>
    /// The shared tail of the five <c>TryCallNextProtocol*</c> methods once a key matched: one protocol is called
    /// directly on
    /// this cursor (the common case: no container field, no allocation); two or more are parsed as alternatives inside
    /// a
    /// <c>packet.choice</c> container.
    /// </summary>
    /// <typeparam name="TKey">
    /// The key type of the calling member (<see langword="ulong"/>, <see cref="string"/>, <see cref="BytesKey"/>,
    /// <see langword="bool"/>); the calling member of a keyless table passes the text <c>"*"</c>.
    /// </typeparam>
    /// <param name="stack">The stack that owns the table.</param>
    /// <param name="table">The resolved table; names the container of the alternatives.</param>
    /// <param name="protocols">The protocols registered for the key; at least one.</param>
    /// <param name="key">The looked-up key; formatted only when two or more protocols match.</param>
    /// <param name="data">The bytes the next protocol parses.</param>
    /// <param name="context">The calling parser's context.</param>
    /// <param name="dispatch">The table and key for the new hop.</param>
    /// <returns>The callee's result, or the result of the choice container.</returns>
    /// <remarks>
    /// Why a generic key and no formatter delegate: a delegate (or a closure over the key) would be allocated on every
    /// dispatch
    /// that matches, and the key text is needed only on the rare multi-match path. The generic parameter lets each
    /// caller pass
    /// its key as it is; <see cref="_KeyText{TKey}"/> formats it there.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private readonly ParseResult _DispatchMatched<TKey>(
        Stack stack,
        ProtocolTable table,
        ReadOnlySpan<ProtocolId> protocols,
        TKey key,
        ReadOnlyMemory<byte> data,
        in ParseContext context, in DispatchContext dispatch)
    {
        if (protocols.Length == 1)
        {
            return stack.CallDispatchedProtocol(protocols[0], in this, data, in context, in dispatch);
        }

        return _DispatchMultipleProtocols(protocols, data, in context, in dispatch, table.Name, _KeyText(key));
    }

    /// <summary>Formats a dispatch key for the name of a <c>packet.choice</c> container (multi-match path
    /// only).</summary>
    /// <typeparam name="TKey">The key type of the calling member.</typeparam>
    /// <param name="key">The key to format.</param>
    /// <returns>The key as text: a string as it is, numbers and flags in the invariant culture, bytes as their own
    /// text.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string _KeyText<TKey>(TKey key) => key switch
    {
        string text => text,
        ulong number => number.ToString(CultureInfo.InvariantCulture),
        bool flag => flag.ToString(CultureInfo.InvariantCulture),
        BytesKey bytes => bytes.ToString(),
        _ => throw new UnreachableException("A dispatch key is a string, a u64, a bool, or bytes."),
    };

    /// <summary>
    /// Dispatches a single U64 table match cached at stack start. The child receives the same table, key and caller
    /// as a lookup through <see cref="TryCallNextProtocolU64"/>. Use the lookup for missing or ambiguous keys.
    /// </summary>
    /// <param name="protocolId">The unique match cached for this table and key on this stack.</param>
    /// <param name="tableId">The table used to build the cache.</param>
    /// <param name="key">The original lookup key.</param>
    /// <param name="data">The bytes for the child protocol.</param>
    /// <param name="context">The calling protocol's parse context.</param>
    /// <returns>The child's parse result, or a configuration error for a missing stack or invalid id.</returns>
    public readonly ParseResult CallCachedProtocolU64(
        ProtocolId protocolId, ProtocolTableId tableId, ulong key, ReadOnlyMemory<byte> data, in ParseContext context)
    {
        if (context.Stack is not { } stack)
        {
            return _MissingStack();
        }
        if (!tableId.IsValid)
        {
            return _InvalidTableId();
        }

        DispatchContext dispatch = DispatchContext.ForU64(tableId, key, context.SelfProtocolId);
        return stack.CallDispatchedProtocol(protocolId, in this, data, in context, in dispatch);
    }

    /// <summary>
    /// Directly calls a specific protocol. Returns InternalError when <see cref="ParseContext.Stack"/>
    /// is null; never <see cref="ParseResult.NotDispatched"/>.
    /// Invalid ids return <see cref="ParseError"/> via <see cref="Stack.CallProtocol"/>.
    /// </summary>
    /// <param name="protocolId">The protocol to call.</param>
    /// <param name="data">The bytes the protocol parses.</param>
    /// <param name="context">The context of the running parse; carries the stack.</param>
    /// <returns>The callee's result, or an Error result when the context has no stack or the id is not valid on the
    /// stack.</returns>
    /// <remarks>Parse thread only. The callee receives this cursor as its parent field.</remarks>
    public readonly ParseResult CallProtocol(ProtocolId protocolId, ReadOnlyMemory<byte> data, in ParseContext context)
    {
        Stack? stack = context.Stack;
        if (stack is null)
        {
            return _MissingStack();
        }
        return stack.CallProtocol(protocolId, in this, data, in context);
    }

    /// <summary>
    /// Dispatches using heuristic matching.
    /// Returns Ok from the callee, <see cref="ParseResult.NotDispatched"/> when the table exists
    /// and <c>TryMatch</c> finds nothing, or Error when the stack/table is missing or the callee errors.
    /// </summary>
    /// <param name="tableId">The heuristic dispatch table.</param>
    /// <param name="data">The bytes the table inspects and the matching protocol parses.</param>
    /// <param name="context">The context of the running parse; carries the stack.</param>
    /// <returns>
    /// The callee's result; <see cref="ParseResult.NotDispatched"/> (a miss, not an error) when no protocol of the
    /// table matches;
    /// an Error result for a configuration fault (no stack, invalid or unregistered table id).
    /// </returns>
    /// <remarks>Parse thread only. At most one protocol is called (the first that matches), so no choice container is
    /// added.</remarks>
    public readonly ParseResult TryCallHeuristicProtocol(
        HeuristicProtocolTableId tableId, ReadOnlyMemory<byte> data, in ParseContext context)
    {
        Stack? stack = context.Stack;
        if (stack is null)
        {
            return _MissingStack();
        }

        if (!tableId.IsValid)
        {
            return _InvalidTableId();
        }

        HeuristicProtocolTable? table = stack.GetHeuristicProtocolTable(tableId);
        if (table is null)
        {
            return _MissingTable();
        }

        // A heuristic table inspects the payload itself and yields at most one protocol (the first that matches), so
        // there is
        // no choice container here; no DispatchContext is recorded because there is no table key to report.
        if (!table.TryMatch(data, out ProtocolId match))
        {
            return ParseResult.NotDispatched;
        }

        return stack.CallProtocol(match, in this, data, in context);
    }

    #endregion

    #region Choice container for several matches

    /// <summary>
    /// Dispatches to multiple protocols when more than one protocol matches a table key.
    /// Creates a <c>packet.choice</c> container field, dispatches ALL protocols as children,
    /// and returns the maximum consumed bytes.
    /// <para>Callers must pre-check for 0/1 matches (fast path) before calling this method.</para>
    /// <para>
    /// Every alternative receives the same <c>data</c> and is parsed independently; the result is Ok with the largest
    /// consumed count. If every alternative fails (or none consumed anything) the result is still Ok(0), not an error,
    /// because
    /// a failing alternative only means that protocol did not fit. Each alternative's own error is not propagated.
    /// </para>
    /// </summary>
    /// <param name="protocols">The protocols registered under the key; two or more.</param>
    /// <param name="data">The bytes every alternative parses.</param>
    /// <param name="context">The dispatch context; its stack is not null (the caller resolved it).</param>
    /// <param name="dispatch">The same table and key are passed to every alternative.</param>
    /// <param name="tableName">The table name, shown in the display text of the container.</param>
    /// <param name="keyDisplay">The key as text, shown in the display text of the container.</param>
    /// <returns>Ok with the largest consumed byte count of any alternative; Ok(0) when none consumed
    /// anything.</returns>
    /// <exception cref="FieldAppendException">The packet holds the maximum number of fields (the container cannot be
    /// added).</exception>
    private readonly ParseResult _DispatchMultipleProtocols(
        ReadOnlySpan<ProtocolId> protocols, ReadOnlyMemory<byte> data, in ParseContext context,
        in DispatchContext dispatch, string tableName, string keyDisplay)
    {
        // Multiple matches — create a packet.choice container and dispatch all alternatives.
        // The "Choice: " prefix makes the wrapper visually distinct from regular field entries.
        FieldId choiceFieldId = context.Stack!
            .PacketChoiceFieldId; // Invariant: every caller resolved the stack in _TryResolveDispatchTable.
        IndexGroupId choiceGroup = context.Stack.GetFieldIndexGroup(choiceFieldId);
        if (choiceGroup.IsValid)
        {
            context.RecordGroupPresence(choiceGroup);
        }

        MutField choiceField = Packet.WantsCustomText(choiceFieldId)
            ? AppendWithCustomText(choiceFieldId, FieldValue.None, "Choice: ", tableName, ": ", keyDisplay)
            : Append(choiceFieldId, FieldValue.None);

        int maxConsumed = 0;
        for (int i = 0; i < protocols.Length; i++)
        {
            ParseResult result = context.Stack!.CallDispatchedProtocol(protocols[i], in choiceField, data, in context,
                in dispatch);
            if (result.TryGetConsumed(out int consumed))
            {
                maxConsumed = Math.Max(maxConsumed, consumed);
            }
            // Errors from individual alternatives are not fatal — continue with remaining.
            // This is intentional: when multiple protocols match a key, each is tried
            // independently and any combination of success/failure is valid.
        }

        return maxConsumed;
    }

    #endregion

    #region Tree navigation

    /// <summary>Creates a cursor for the field at <paramref name="index"/> of the same packet, reading its field id
    /// from the storage.</summary>
    /// <param name="index">Storage index of a published field of the packet.</param>
    /// <returns>The cursor of that field.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal readonly MutField ChildMut(ushort index) => new(Packet, index, Packet.GetFieldRef(index).FieldId);

    /// <summary>Gets the parent field.</summary>
    /// <param name="parent">The parent cursor on success; <c>default</c> otherwise.</param>
    /// <returns>
    /// <see langword="false"/> for the root, for a field without a parent link, and on a
    /// <see cref="FieldTreeMode.Skip"/>
    /// packet, where no tree exists.
    /// </returns>
    /// <remarks>Follows an index link only: no materialization, no allocation.</remarks>
    public readonly bool TryGetParent(out MutField parent)
    {
        if (!HasFieldTree)
        {
            parent = default;
            return false;
        }

        ushort parentIdx = Packet.GetFieldRef(StorageIndex).ParentIndex;
        if (parentIdx != FieldBody.NullIndex)
        {
            parent = new MutField(Packet, parentIdx, Packet.GetFieldRef(parentIdx).FieldId);
            return true;
        }
        parent = default;
        return false;
    }

    /// <summary>
    /// Tries to get the first child field. Returns false if there are no children.
    /// When <paramref name="materialize"/> is <see langword="true"/>, lazy children are populated first.
    /// Parent/sibling navigation does not take this parameter because it only follows index links.
    /// </summary>
    /// <param name="firstChild">The first child when present; <c>default</c> otherwise.</param>
    /// <param name="materialize">Whether to materialize lazy children before reading the child list.</param>
    /// <returns><see langword="true"/> when a first child exists; always <see langword="false"/> on a
    /// <see cref="FieldTreeMode.Skip"/> packet.</returns>
    public readonly bool TryGetFirstChild(out MutField firstChild, bool materialize)
    {
        if (!HasFieldTree)
        {
            firstChild = default;
            return false;
        }

        if (materialize)
        {
            Packet.PrepareChildRead(StorageIndex);
        }
        ushort idx = Packet.GetFieldRef(StorageIndex).FirstChildIndex;
        if (idx != FieldBody.NullIndex)
        {
            firstChild = new MutField(Packet, idx, Packet.GetFieldRef(idx).FieldId);
            return true;
        }
        firstChild = default;
        return false;
    }

    /// <summary>
    /// Tries to get the last child field. Returns false if there are no children.
    /// When <paramref name="materialize"/> is <see langword="true"/>, lazy children are populated first.
    /// </summary>
    /// <param name="lastChild">The last child when present; <c>default</c> otherwise.</param>
    /// <param name="materialize">Whether to materialize lazy children before reading the child list.</param>
    /// <returns><see langword="true"/> when a last child exists; always <see langword="false"/> on a
    /// <see cref="FieldTreeMode.Skip"/> packet.</returns>
    public readonly bool TryGetLastChild(out MutField lastChild, bool materialize)
    {
        if (!HasFieldTree)
        {
            lastChild = default;
            return false;
        }

        if (materialize)
        {
            Packet.PrepareChildRead(StorageIndex);
        }
        ushort idx = Packet.GetFieldRef(StorageIndex).LastChildIndex;
        if (idx != FieldBody.NullIndex)
        {
            lastChild = new MutField(Packet, idx, Packet.GetFieldRef(idx).FieldId);
            return true;
        }
        lastChild = default;
        return false;
    }

    /// <summary>Gets the next sibling field.</summary>
    /// <param name="next">The next sibling cursor on success; <c>default</c> otherwise.</param>
    /// <returns><see langword="false"/> for the last sibling, for the root, and on a <see cref="FieldTreeMode.Skip"/>
    /// packet.</returns>
    /// <remarks>Follows an index link only: no materialization, no allocation.</remarks>
    public readonly bool TryGetNext(out MutField next)
    {
        if (!HasFieldTree)
        {
            next = default;
            return false;
        }

        ushort idx = Packet.GetFieldRef(StorageIndex).NextIndex;
        if (idx != FieldBody.NullIndex)
        {
            next = new MutField(Packet, idx, Packet.GetFieldRef(idx).FieldId);
            return true;
        }
        next = default;
        return false;
    }

    /// <summary>Gets the previous sibling field.</summary>
    /// <param name="prev">The previous sibling cursor on success; <c>default</c> otherwise.</param>
    /// <returns><see langword="false"/> for the first sibling, for the root, and on a <see cref="FieldTreeMode.Skip"/>
    /// packet.</returns>
    /// <remarks>Follows an index link only: no materialization, no allocation.</remarks>
    public readonly bool TryGetPrev(out MutField prev)
    {
        if (!HasFieldTree)
        {
            prev = default;
            return false;
        }

        ushort idx = Packet.GetFieldRef(StorageIndex).PrevIndex;
        if (idx != FieldBody.NullIndex)
        {
            prev = new MutField(Packet, idx, Packet.GetFieldRef(idx).FieldId);
            return true;
        }
        prev = default;
        return false;
    }

    #endregion

    #region Iteration, conversion, and equality

    /// <summary>
    /// Iterates direct children as mutable cursors.
    /// When <paramref name="materialize"/> is <see langword="true"/>, lazy children are materialized first.
    /// </summary>
    /// <param name="materialize">Whether to materialize lazy children before iterating.</param>
    /// <returns>An allocation-free enumerable for <c>foreach</c>; empty on a <see cref="FieldTreeMode.Skip"/>
    /// packet.</returns>
    public readonly MutFieldChildEnumerable Children(bool materialize) => new(Packet, StorageIndex, materialize);

    /// <summary>
    /// Iterates all descendants as mutable cursors (DFS pre-order).
    /// When <paramref name="materialize"/> is <see langword="true"/>, lazy fields are materialized during traversal.
    /// </summary>
    /// <param name="materialize">Whether to materialize lazy fields during traversal.</param>
    /// <returns>An allocation-free enumerable for <c>foreach</c>; empty on a <see cref="FieldTreeMode.Skip"/>
    /// packet.</returns>
    public readonly MutFieldDescendantEnumerable Descendants(bool materialize) => new(Packet, StorageIndex,
        materialize);

    /// <summary>
    /// Converts to a read-only <see cref="Field"/> cursor of the same packet, storage index, and field id. Reads no
    /// field data,
    /// and is valid on a tree-free packet too. Only the synthetic root stores a value in Skip mode.
    /// A lazy callback reads its input through <see cref="LazyContext.Input"/>.
    /// </summary>
    /// <returns>The read-only cursor; no allocation.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly Field AsField() => new(Packet, StorageIndex, FieldId);

    /// <summary>
    /// Value equality by packet identity (reference) and storage index. The cached <see cref="FieldId"/> is not
    /// compared.
    /// There is no <see cref="object.Equals(object)"/> override or operator
    /// because a ref struct cannot be boxed.
    /// </summary>
    /// <param name="other">The cursor to compare with.</param>
    /// <returns><see langword="true"/> when both cursors point to the same slot of the same packet.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly bool Equals(MutField other) => ReferenceEquals(Packet, other.Packet) && StorageIndex == other
        .StorageIndex;

    #endregion
}
