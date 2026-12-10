// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Popups;

/// <summary>Opens a popup by command from a view and awaits its answer, without holding a command queue.</summary>
/// <param name="commands">Runs <c>ui.popup.open</c> with origin Ui.</param>
/// <param name="composition">The composition (its popup service).</param>
/// <param name="toasts">The window's toasts (a refused open).</param>
/// <remarks>Scoped (one per window); the awaits run on the view's dispatcher, never inside a command handler.</remarks>
internal sealed class PopupLauncher(ShellCommands commands, CoreComposition composition, ToastService toasts)
{
    /// <summary>Opens a popup and waits for its outcome.</summary>
    /// <typeparam name="TParameters">The parameters record.</typeparam>
    /// <typeparam name="TResult">The answer record.</typeparam>
    /// <param name="type">The popup type.</param>
    /// <param name="parameters">The parameters.</param>
    /// <param name="cancellationToken">Cancels the wait, not the popup.</param>
    /// <returns>The outcome; not answered on cancel or when the open was refused (the refusal goes to a
    /// toast).</returns>
    internal async Task<PopupOutcome<TResult>> OpenAsync<TParameters, TResult>(PopupType<TParameters, TResult> type,
        TParameters parameters,
        CancellationToken cancellationToken)
        where TParameters : class
        where TResult : class
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(parameters);
        JsonObject open = new() { ["type"] = type.Id, ["parameters"] = JsonSerializer.SerializeToNode(parameters, BaseJson.Options) };
        JsonCommandAnswer answer = await commands.RunAsync("ui.popup.open", open.ToJsonString(), toastOnRefusal: false,
            cancellationToken: CancellationToken.None).ConfigureAwait(true);
        if (!answer.Ok || answer.ResultJson is null)
        {
            toasts.Show(answer.Error?.Message ?? "The popup could not open.", ToastKind.Error);
            return new PopupOutcome<TResult>(false, null, null);
        }

        long id;
        using (JsonDocument opened = JsonDocument.Parse(answer.ResultJson))
        {
            id = opened.RootElement.GetProperty("id").GetInt64();
        }

        PopupAnswer outcome = await composition.Popups.WaitAsync(new PopupId(id), cancellationToken).ConfigureAwait(
            true);
        if (!outcome.Answered || outcome.ValuesJson is null)
        {
            return new PopupOutcome<TResult>(false, outcome.Button, null);
        }

        return new PopupOutcome<TResult>(true, outcome.Button, JsonSerializer.Deserialize<TResult>(outcome.ValuesJson,
            BaseJson.Options));
    }
}

/// <summary>Popup type id → view component (and, for an option form, the form type the generic view needs).
/// Copy-on-write;
/// thread-safe.</summary>
internal sealed class PopupViewMap
{
    /// <summary>The map.</summary>
    private ImmutableDictionary<string, PopupViewEntry> _Map = ImmutableDictionary.Create<string, PopupViewEntry>(
        StringComparer.Ordinal);

    /// <summary>Adds views (the application at build, a plugin at its commit).</summary>
    /// <param name="entries">The views by type id.</param>
    internal void AddRange(IEnumerable<KeyValuePair<string, PopupViewEntry>> entries) =>
        ImmutableInterlocked.Update(ref _Map, static (map, added) => map.SetItems(added), entries);

    /// <summary>Adds the views of a plugin's commit, all or none: a type id that has a view already refuses the whole
    /// set, so a
    /// refused plugin never replaces the view of an existing popup.</summary>
    /// <param name="entries">The views by type id.</param>
    /// <exception cref="InvalidOperationException">A type id has a view already; nothing was added.</exception>
    internal void AddNew(IReadOnlyList<KeyValuePair<string, PopupViewEntry>> entries) =>
        ImmutableInterlocked.Update(ref _Map, static (map, added) => ViewMaps.AddNew(map, added, "popup"), entries);

    /// <summary>Withdraws views that <see cref="AddNew"/> added, when the core then refused the plugin.</summary>
    /// <param name="typeIds">The type ids.</param>
    internal void Remove(IEnumerable<string> typeIds) =>
        ImmutableInterlocked.Update(ref _Map, static (map, keys) => map.RemoveRange(keys), typeIds);

    /// <summary>The view of a type.</summary>
    /// <param name="typeId">The type id.</param>
    /// <param name="entry">The view.</param>
    /// <returns><see langword="true"/> when registered.</returns>
    internal bool TryGet(string typeId, [NotNullWhen(true)] out PopupViewEntry? entry) => Volatile.Read(ref _Map)
        .TryGetValue(typeId, out entry);
}

/// <summary>The view of one popup type.</summary>
/// <param name="Component">The view component.</param>
/// <param name="Form">The option form type the generic view needs, or null.</param>
internal sealed record PopupViewEntry(Type Component, object? Form);
