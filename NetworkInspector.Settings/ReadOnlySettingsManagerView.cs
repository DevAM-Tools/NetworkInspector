// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Settings;

/// <summary>
/// Zero-allocation read-only view over a <see cref="SettingsManager"/>.
/// <para>
/// When the compile-time type is this struct, member calls can inline to the owner.
/// Consume it through generic methods constrained to <see cref="IReadOnlySettingsManager"/>
/// so the JIT does not box.
/// </para>
/// <para>
/// Warning: do not cast this struct to <see cref="IReadOnlySettingsManager"/>, store it in that
/// interface type, or pass it to a non-generic parameter of that type. Those conversions box.
/// Prefer <see cref="SettingsManager.ReadOnly"/> and keep the
/// compile-time type as this struct (or use a generic constraint).
/// </para>
/// <para>
/// "Zero-allocation" describes the view itself: it is only a reference to the owner, and the scalar accessors forward
/// without
/// allocating. Members that hand out collections or arrays (<see cref="AllSettings"/>, <see cref="AllGroups"/>,
/// <see cref="GetSettingsInGroup"/>, and the array accessors) allocate a snapshot or a defensive copy, exactly like the
/// owner.
/// </para>
/// <para>
/// Thread-safe: the view is immutable and every member forwards to the thread-safe <see cref="SettingsManager"/>. A
/// <c>default</c> instance has no owner and throws <see cref="NullReferenceException"/> on use; only the constructor
/// and
/// <see cref="SettingsManager.ReadOnly"/> create a usable view.
/// </para>
/// </summary>
public readonly struct ReadOnlySettingsManagerView : IReadOnlySettingsManager
{
    #region Wrapped manager

    /// <summary>The manager every member forwards to. Never changes after construction; the struct stays one pointer
    /// wide.</summary>
    private readonly SettingsManager _Owner;

    /// <summary>The backing persistence store of the wrapped manager, or <see langword="null"/>.</summary>
    internal ISettingsStore? Store => _Owner.Store;

    #endregion

    #region Construction

    /// <summary>Creates a view over <paramref name="owner"/>.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="owner"/> is <see langword="null"/>.</exception>
    /// <param name="owner">The manager this view forwards to.</param>
    public ReadOnlySettingsManagerView(SettingsManager owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        _Owner = owner;
    }

    #endregion

    #region Counts

    // The members below forward one call to the owner so the JIT can inline them when the compile-time type is this
    // struct.
    // Do not add logic here: the owner is the single place that takes the locks.

    /// <inheritdoc/>
    public int SettingCount => _Owner.SettingCount;

    /// <inheritdoc/>
    public int GroupCount => _Owner.GroupCount;

    /// <inheritdoc/>
    public string? StoragePath => _Owner.StoragePath;

    /// <inheritdoc/>
    public SettingsLimitValues Limits => _Owner.Limits;

    #endregion

    #region Querying

    /// <inheritdoc/>
    public ReadOnlySettingView? GetSetting(string name)
    {
        Setting? setting = _Owner.GetSetting(name);
        if (setting is null)
        {
            return null;
        }

        return setting.AsReadOnlyView();
    }

    /// <inheritdoc/>
    public IReadOnlyList<ReadOnlySettingView> AllSettings => _Owner.ReadOnlyAllSettings;

    /// <inheritdoc/>
    public IReadOnlyList<string> AllGroups => _Owner.AllGroups;

    /// <inheritdoc/>
    public ReadOnlySettingGroupView? GetGroup(string name)
    {
        SettingGroup? group = _Owner.GetGroup(name);
        if (group is null)
        {
            return null;
        }

        return group.AsReadOnlyView();
    }

    /// <inheritdoc/>
    public IReadOnlyList<ReadOnlySettingView> GetSettingsInGroup(string groupName) =>
        _Owner.GetSettingsInGroupAsReadOnly(groupName);

    #endregion

    #region Typed Accessors

    /// <inheritdoc/>
    public bool? GetBoolSetting(string name) => _Owner.GetBoolSetting(name);

    /// <inheritdoc/>
    public string? GetStringSetting(string name) => _Owner.GetStringSetting(name);

    /// <inheritdoc/>
    public double? GetF64Setting(string name) => _Owner.GetF64Setting(name);

    /// <inheritdoc/>
    public ulong? GetU64Setting(string name) => _Owner.GetU64Setting(name);

    /// <inheritdoc/>
    public long? GetI64Setting(string name) => _Owner.GetI64Setting(name);

    /// <inheritdoc/>
    public LimitValue? GetLimit(string name) => _Owner.GetLimit(name);

    /// <inheritdoc/>
    public Limit? GetLiveLimit(string name) => _Owner.GetLiveLimit(name);

    /// <inheritdoc/>
    public byte[]? GetBytesSetting(string name) => _Owner.GetBytesSetting(name);

    /// <inheritdoc/>
    public (string Name, ulong Value)? GetEnumSetting(string name) => _Owner.GetEnumSetting(name);

    /// <inheritdoc/>
    public bool[]? GetBoolArraySetting(string name) => _Owner.GetBoolArraySetting(name);

    /// <inheritdoc/>
    public string[]? GetStringArraySetting(string name) => _Owner.GetStringArraySetting(name);

    /// <inheritdoc/>
    public double[]? GetF64ArraySetting(string name) => _Owner.GetF64ArraySetting(name);

    /// <inheritdoc/>
    public ulong[]? GetU64ArraySetting(string name) => _Owner.GetU64ArraySetting(name);

    /// <inheritdoc/>
    public long[]? GetI64ArraySetting(string name) => _Owner.GetI64ArraySetting(name);

    #endregion
}
