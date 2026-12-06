// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// The layout facts of one stack value that the build engine needs on every frame: header sum, smallest
/// MTU, depth, whether a layer can fragment, and the post-fix phases in which at least one layer acts.
/// </summary>
/// <remarks>
/// <para>
/// Perf: <see cref="CreatedStack{TStack,TTrailer,TInterceptor}"/> and
/// <see cref="StatefulCreatedStack{TStack,TTrailer,TInterceptor}"/> read these once when the stack is created
/// (<see cref="TryPrecompute"/>), so a build neither walks the cons-list for them nor runs a post-fix walk in
/// which no layer acts.  They are invariant for the stored stack value: header sizes and MTUs are constant
/// per layer instance (<see cref="IProtocolLayer.HeaderSize"/>, <see cref="IProvidesMtu.LinkMtu"/>), and depth,
/// fragmentability and phases are constant per type.  A build with other layer values computes them again
/// (<see cref="Compute"/>).
/// </para>
/// <para>
/// <c>default</c> is <see cref="IsPrecomputed"/> <see langword="false"/>: the engine then reads the layout from
/// the stack values on the first <c>MoveNext</c> (a <c>default</c> created stack, a per-build value override,
/// or a header sum that overflowed at creation and must throw where <c>MoveNext</c> documents it).
/// </para>
/// </remarks>
/// <param name="TotalHeaderSize">Sum of the header sizes in bytes (<see cref="IStackNode.TotalHeaderSize"/>).</param>
/// <param name="MaxFrameLength">Smallest MTU in bytes; <see cref="int.MaxValue"/> without one
/// (<see cref="IStackNode.MaxFrameLength"/>).</param>
/// <param name="Depth">Number of layers (<see cref="IStackNode.Depth"/>).</param>
/// <param name="HasFragmentable"><see langword="true"/> when a layer is <see cref="IFragmentable"/>
/// (<see cref="IStackNode.HasFragmentable"/>).</param>
/// <param name="ActivePhases">Phases in which at least one layer acts (<see cref="IFixPhaseParticipant"/>).</param>
/// <param name="IsPrecomputed"><see langword="true"/> when the other members hold the values of the stack.</param>
/// <seealso cref="FixPhaseMask"/>
internal readonly record struct StackLayoutDescriptor(
    int TotalHeaderSize,
    int MaxFrameLength,
    int Depth,
    bool HasFragmentable,
    FixPhaseMask ActivePhases,
    bool IsPrecomputed)
{
    #region Creation

    /// <summary>Reads the layout of <paramref name="stack"/>.</summary>
    /// <typeparam name="TStack">Concrete cons-list type.</typeparam>
    /// <param name="stack">Stack values whose layout is read.</param>
    /// <returns>The layout with <see cref="IsPrecomputed"/> set.</returns>
    /// <exception cref="OverflowException">The header sizes sum beyond <see cref="int.MaxValue"/> (broken layer
    /// contract).</exception>
    /// <remarks>Cost: one walk per member; the JIT folds the type-constant ones.</remarks>
    internal static StackLayoutDescriptor Compute<TStack>(in TStack stack)
        where TStack : struct, IStackNode
        => new(
            stack.TotalHeaderSize,
            stack.MaxFrameLength,
            stack.Depth,
            stack.HasFragmentable,
            StackHelpers.FixPhasesOf(in stack),
            IsPrecomputed: true);

    /// <summary>
    /// Reads the layout of <paramref name="stack"/> when a stack is created; returns <c>default</c> (not
    /// precomputed) when its header sum overflows.
    /// </summary>
    /// <typeparam name="TStack">Concrete cons-list type.</typeparam>
    /// <param name="stack">Stack values whose layout is read.</param>
    /// <returns>The layout, or <c>default</c> when <see cref="IStackNode.TotalHeaderSize"/> throws.</returns>
    /// <remarks>
    /// The overflow is a broken layer contract that <c>MoveNext</c> documents as its
    /// <see cref="OverflowException"/>.  Creating such a stack never threw, so the exception is not raised
    /// here: the not-precomputed layout makes the first <c>MoveNext</c> read the header sum again, which throws
    /// there as before.  Nothing is lost silently.
    /// </remarks>
    internal static StackLayoutDescriptor TryPrecompute<TStack>(in TStack stack)
        where TStack : struct, IStackNode
    {
        try
        {
            return Compute(in stack);
        }
        catch (OverflowException)
        {
            return default;
        }
    }

    #endregion

    #region Phase selection

    /// <summary>Returns <see langword="true"/> when at least one layer acts in <paramref name="phase"/>.</summary>
    /// <param name="phase">A defined <see cref="FixPhase"/> value (0 to 4).</param>
    /// <returns><see langword="true"/> when the engine must run the post-fix walk of
    /// <paramref name="phase"/>.</returns>
    /// <remarks>
    /// Omitted validation: the engine passes only the five defined phases, so the shift stays inside the byte.
    /// Sync: <see cref="FixPhaseMask"/> (bit <c>1 &lt;&lt; phase</c>).
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool Runs(FixPhase phase) => (ActivePhases & (FixPhaseMask)(1 << (int)phase)) != 0;

    #endregion
}
