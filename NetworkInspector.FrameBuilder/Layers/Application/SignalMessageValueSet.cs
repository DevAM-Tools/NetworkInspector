// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Mutable, per-signal value collection that pairs a <see cref="SignalMessageLayout"/>
/// with concrete values to encode. The layer reads the named values during construction and stores its own wire bytes.
/// </summary>
/// <remarks>
/// <para>
/// Two value flavours are supported:
/// </para>
/// <list type="bullet">
///   <item><see cref="Set(string, double)"/> stores a *physical* value;
///   the <see cref="SignalMessageLayer"/> applies the inverse linear scaling
///   <c>(physical − offset) / factor</c> and rounding before writeback.</item>
///   <item><see cref="SetRaw(string, ulong)"/> stores a *raw* bit value
///   verbatim — useful for value-name lookups, edge cases (max-unsigned,
///   floating-point NaN bit-patterns) and discrete enums.</item>
/// </list>
/// <para>
/// Mux-selector values are stored under the multiplexer's
/// <see cref="MuxSpec.Name"/>. The encoder consumes the selector value and
/// then renders only the matching <see cref="MuxGroupSpec"/>.
/// </para>
/// <para>
/// Finish edits before constructing a layer. After construction this value set may be reused to build another layer.
/// Concurrent reads and edits of the value set itself require caller synchronization.
/// </para>
/// </remarks>
public sealed class SignalMessageValueSet
{
    #region Layout binding and storage

    /// <summary>The layout this value set is bound to; the layer constructor rejects any other layout.</summary>
    private readonly SignalMessageLayout _Layout;

    /// <summary>Physical values by signal or selector name (ordinal); a name is never in both this and
    /// <see cref="_Raw"/>.</summary>
    private readonly Dictionary<string, double> _Physical = new(StringComparer.Ordinal);

    /// <summary>Raw bit values by signal or selector name (ordinal); a name is never in both this and
    /// <see cref="_Physical"/>.</summary>
    private readonly Dictionary<string, ulong> _Raw = new(StringComparer.Ordinal);

    /// <summary>
    /// Begins a fresh value set bound to <paramref name="layout"/>. The
    /// returned object is the builder; chain <see cref="Set(string, double)"/>
    /// / <see cref="SetRaw(string, ulong)"/> to populate it.
    /// </summary>
    /// <param name="layout">Layout the values belong to; the same instance must be passed to the layer
    /// constructor.</param>
    /// <returns>An empty value set bound to <paramref name="layout"/>.</returns>
    public static SignalMessageValueSet For(SignalMessageLayout layout) => new(layout);

    /// <summary>Creates an empty value set bound to <paramref name="layout"/>; reached only through
    /// <see cref="For"/>.</summary>
    /// <param name="layout">Layout the values belong to.</param>
    private SignalMessageValueSet(SignalMessageLayout layout)
    {
        _Layout = layout;
    }

    /// <summary>The layout this value set was built for.</summary>
    public SignalMessageLayout Layout => _Layout;

    #endregion

    #region Value edits and lookups

    /// <summary>
    /// Stores a physical (post-scaled) value for the signal called
    /// <paramref name="signalName"/>. The encoder applies the inverse linear
    /// scaling <c>(physical − offset) / factor</c>. For factor zero, only the offset is representable and encodes as
    /// raw zero.
    /// </summary>
    /// <param name="signalName">Signal or selector name; replaces a raw value stored under the same name.</param>
    /// <param name="value">Physical value; the layer constructor rejects NaN, infinities and values that do not
    /// fit.</param>
    /// <returns>The same instance for fluent chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="signalName"/> is <see langword="null"/>.</exception>
    public SignalMessageValueSet Set(string signalName, double value)
    {
        _Physical[signalName] = value;
        _Raw.Remove(signalName);
        return this;
    }

    /// <summary>
    /// Stores a raw bit value for the signal called <paramref name="signalName"/>.
    /// The encoder writes the lowest <see cref="SignalSpec.BitLength"/> bits
    /// of <paramref name="raw"/> verbatim, bypassing scaling.
    /// </summary>
    /// <param name="signalName">Signal or selector name; replaces a physical value stored under the same name.</param>
    /// <param name="raw">Raw bit pattern; a selector value must fit the selector width.</param>
    /// <returns>The same instance for fluent chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="signalName"/> is <see langword="null"/>.</exception>
    public SignalMessageValueSet SetRaw(string signalName, ulong raw)
    {
        _Raw[signalName] = raw;
        _Physical.Remove(signalName);
        return this;
    }

    /// <summary>
    /// Returns <see langword="true"/> when a raw value was stored for
    /// <paramref name="signalName"/> via <see cref="SetRaw(string, ulong)"/>.
    /// </summary>
    /// <param name="signalName">Signal or selector name.</param>
    /// <param name="raw">The stored raw value; 0 when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when a raw value is stored under <paramref name="signalName"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="signalName"/> is <see langword="null"/>.</exception>
    public bool TryGetRaw(string signalName, out ulong raw) => _Raw.TryGetValue(signalName, out raw);

    /// <summary>
    /// Returns <see langword="true"/> when a physical value was stored for
    /// <paramref name="signalName"/> via <see cref="Set(string, double)"/>.
    /// </summary>
    /// <param name="signalName">Signal or selector name.</param>
    /// <param name="physical">The stored physical value; 0 when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when a physical value is stored under <paramref name="signalName"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="signalName"/> is <see langword="null"/>.</exception>
    public bool TryGetPhysical(string signalName, out double physical) => _Physical.TryGetValue(signalName,
        out physical);

    #endregion
}
