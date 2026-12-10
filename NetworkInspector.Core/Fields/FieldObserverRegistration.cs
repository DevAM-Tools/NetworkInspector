// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core.Fields;

/// <summary>
/// Registration handle for a persistent field observer attached to a <see cref="Stack"/> via
/// <see cref="Stack.RegisterFieldObserver(in ParseObserver)"/>.
/// <para>
/// Remove the observer by calling <see cref="Dispose"/> or <see cref="Stack.RemoveFieldObserver"/>.
/// Both operations are idempotent: removing an already-removed, default, or foreign handle is a safe no-op.
/// </para>
/// <para><b>Thread-safety:</b> immutable value type; safe to copy and dispose from any thread.</para>
/// </summary>
/// <seealso cref="Stack"/>
/// <seealso cref="ParseObserver"/>
public readonly struct FieldObserverRegistration : IDisposable, IEquatable<FieldObserverRegistration>
{
    #region Configuration and state

    /// <summary>The stack that owns this registration, or <see langword="null"/> for the default handle.</summary>
    private readonly Stack? _Stack;

    /// <summary>Unique monotonically assigned identifier within <see cref="_Stack"/>; 0 for the default
    /// handle.</summary>
    private readonly long _Id;

    /// <summary>Creates a valid registration handle bound to <paramref name="stack"/> and
    /// <paramref name="id"/>.</summary>
    /// <param name="stack">Owning stack.</param>
    /// <param name="id">Positive unique registration identifier.</param>
    internal FieldObserverRegistration(Stack stack, long id)
    {
        _Stack = stack;
        _Id = id;
    }

    #endregion

    #region Identity and removal

    /// <summary>The stack that issued this registration, or <see langword="null"/> for the default handle.</summary>
    internal Stack? Owner => _Stack;

    /// <summary>The stack-unique registration identifier, or 0 for the default handle.</summary>
    internal long Id => _Id;

    /// <summary>Whether this handle was created by <see cref="Stack.RegisterFieldObserver(in ParseObserver)"/> rather
    /// than default-initialized.</summary>
    public bool IsValid => _Stack is not null && _Id > 0;

    /// <summary>Removes the registered observer from its owning stack. Idempotent and thread-safe.</summary>
    public void Dispose() => _ = _Stack?.RemoveFieldObserver(this);

    /// <inheritdoc />
    public bool Equals(FieldObserverRegistration other) => ReferenceEquals(_Stack, other._Stack) && _Id == other._Id;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is FieldObserverRegistration other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(RuntimeHelpers.GetHashCode(_Stack), _Id);

    /// <summary>Compares two registration handles for identity equality.</summary>
    public static bool operator ==(FieldObserverRegistration left, FieldObserverRegistration right) =>
        left.Equals(right);

    /// <summary>Compares two registration handles for identity inequality.</summary>
    public static bool operator !=(FieldObserverRegistration left, FieldObserverRegistration right) =>
        !left.Equals(right);

    #endregion
}
