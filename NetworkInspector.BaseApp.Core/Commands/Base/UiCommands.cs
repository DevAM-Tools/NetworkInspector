// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Commands.Base;

/// <summary>The answer of <c>ui.state</c>: every UI state part and the appearance (from the profile settings, its one
/// home).</summary>
/// <param name="Parts">The parts: <c>{"name":{"version":n,"value":…},…}</c>.</param>
/// <param name="Theme">The theme.</param>
/// <param name="Scale">The UI scale in percent.</param>
/// <param name="Language">The language code.</param>
/// <param name="MenuCollapsed">Whether the page rail shows icons only; true while the profile has not set it (the
/// default).</param>
public sealed record UiStateResult([property: UntrustedText] JsonElement Parts, string Theme, int Scale,
    string Language, bool MenuCollapsed);

/// <summary>One page of <c>ui.pages</c>. Texts are marked untrusted for every page, base pages included (one rule per
/// type).</summary>
/// <param name="Id">The id.</param>
/// <param name="Title">The English title.</param>
/// <param name="Icon">The icon name.</param>
/// <param name="Place">The menu group.</param>
/// <param name="Order">The position in the group.</param>
/// <param name="Enabled">Whether it opens now.</param>
/// <param name="DisabledReason">Why not, or null.</param>
/// <param name="ReachableBeforeAcceptance">Whether it opens before the licenses are accepted.</param>
/// <param name="Badge">The badge, or null.</param>
/// <param name="Owner">Who added it.</param>
/// <param name="Parameters">The camel-case names of the page's typed parameters (a deep link's query keys); empty
/// without.</param>
/// <param name="Group">The English text of the page's rail group, or null for a page without one.</param>
/// <param name="Description">The English description of what the page is for, or null when none is declared.</param>
public sealed record PageItem(string Id, [property: UntrustedText] string Title, string Icon, MenuPlace Place,
    int Order, bool Enabled,
    [property: UntrustedText] string? DisabledReason, bool ReachableBeforeAcceptance,
        [property: UntrustedText] string? Badge, string Owner,
    IReadOnlyList<string> Parameters, [property: UntrustedText] string? Group,
    [property: UntrustedText] string? Description = null);

/// <summary>The answer of <c>ui.pages</c>.</summary>
/// <param name="Pages">The pages in menu order.</param>
/// <param name="StartPage">The start page.</param>
/// <param name="Open">The open page.</param>
public sealed record PageListResult(IReadOnlyList<PageItem> Pages, string StartPage, PageRef Open);

/// <summary>Parameters of <c>ui.navigate</c>.</summary>
/// <param name="Page">The page id.</param>
/// <param name="Parameters">The page's parameters, or null.</param>
public sealed record NavigateParameters(string Page, JsonElement? Parameters = null);

/// <summary>Parameters of <c>ui.theme.set</c> and <c>ui.language.set</c>.</summary>
/// <param name="Value">The theme or the language code.</param>
public sealed record AppearanceTextParameters(string Value);

/// <summary>Parameters of <c>ui.scale.set</c>.</summary>
/// <param name="Value">The scale in percent: 90 to 200 in steps of 10. Any JSON value is read, so a string or a
/// fraction is
/// refused with the rule (<see cref="ScaleRule.Refusal"/>) rather than with a type sentence that names neither key nor
/// range.</param>
public sealed record AppearanceScaleParameters(JsonElement Value);

/// <summary>The appearance after a change.</summary>
/// <param name="Theme">The theme.</param>
/// <param name="Scale">The UI scale in percent.</param>
/// <param name="Language">The language.</param>
public sealed record AppearanceResult(string Theme, int Scale, string Language);

/// <summary>Parameters of <c>ui.menuCollapsed.set</c>.</summary>
/// <param name="Value">Whether the page rail shows icons only.</param>
public sealed record MenuCollapsedParameters(bool Value);

/// <summary>The answer of <c>ui.menuCollapsed.set</c>.</summary>
/// <param name="MenuCollapsed">Whether the page rail shows icons only afterwards.</param>
public sealed record MenuCollapsedResult(bool MenuCollapsed);

/// <summary>Parameters of <c>ui.details.resize</c>.</summary>
/// <param name="Page">The id of a visible page, at most 256 characters.</param>
/// <param name="Share">The share of the page height the details panel takes, from <see cref="DetailsShareRules.Min"/>
/// to
/// <see cref="DetailsShareRules.Max"/>.</param>
/// <seealso cref="DetailsResizeResult"/>
public sealed record DetailsResizeParameters(string Page, double Share);

/// <summary>The answer of <c>ui.details.resize</c>: the share stored for the page, which every window now
/// shows.</summary>
/// <param name="Page">The page id.</param>
/// <param name="Share">The stored share.</param>
/// <seealso cref="DetailsResizeParameters"/>
public sealed record DetailsResizeResult(string Page, double Share);

/// <summary>The commands of the shared UI: read the state and the pages, navigate, change the appearance, and size the
/// details
/// panel of a page. All but <c>ui.details.resize</c> are reachable before acceptance, so About with its licenses and
/// the appearance
/// work while the licenses wait; the details panel belongs to the list pages, which open only after it.</summary>
public static class UiCommands
{
    /// <summary>Longest page id or value.</summary>
    private const int _MaxText = 256;

    /// <summary><c>ui.state</c>: every UI state part and the appearance.</summary>
    public static CommandDefinition<NoParameters, UiStateResult> State { get; } = new("ui.state",
        "Reads the shared UI state (open page, popups, dashboard, application parts) and the appearance.", CommandKind.Read,
        reachableBeforeAcceptance: true);

    /// <summary><c>ui.pages</c>: the pages of the menu.</summary>
    public static CommandDefinition<NoParameters, PageListResult> Pages { get; } = new("ui.pages",
        "Lists the pages of the menu with their availability; before acceptance only the pages reachable then.", CommandKind.Read,
        reachableBeforeAcceptance: true);

    /// <summary><c>ui.navigate</c>: opens a page in every window; the alias page <c>licenses</c> opens About at its
    /// licenses part.</summary>
    public static CommandDefinition<NavigateParameters, PageRef> Navigate { get; } = new("ui.navigate",
        "Opens a page with its typed parameters in every window; the page licenses opens About at its licenses part.", CommandKind.Change,
        reachableBeforeAcceptance: true, validate: static parameters => BaseCommandSet.CheckLength(parameters.Page,
            _MaxText, "page"),
        examples: [new CommandExample("Open the jobs", "{\"page\":\"jobs\"}")]);

    /// <summary><c>ui.theme.set</c>: sets and applies the theme of the profile.</summary>
    public static CommandDefinition<AppearanceTextParameters, AppearanceResult> SetTheme { get; } = new("ui.theme.set",
        "Sets the theme of the active profile (dark or light) at once.", CommandKind.Change, reachableBeforeAcceptance: true,
        validate: static parameters => BaseCommandSet.CheckLength(parameters.Value, _MaxText, "value"));

    /// <summary><c>ui.language.set</c>: sets and applies the language of the profile.</summary>
    public static CommandDefinition<AppearanceTextParameters, AppearanceResult> SetLanguage { get; } = new("ui.language.set",
        "Sets the language of the active profile at once.", CommandKind.Change, reachableBeforeAcceptance: true,
        validate: static parameters => BaseCommandSet.CheckLength(parameters.Value, _MaxText, "value"));

    /// <summary><c>ui.scale.set</c>: sets and applies the UI scale of the profile.</summary>
    /// <remarks>The validation refuses every value but 90, 100, …, 200 with the <see cref="ScaleRule"/> sentence before
    /// the handler
    /// runs, so nothing becomes pending.</remarks>
    public static CommandDefinition<AppearanceScaleParameters, AppearanceResult> SetScale { get; } = new("ui.scale.set",
        "Sets the UI scale of the active profile at once: 90 to 200 percent in steps of 10.", CommandKind.Change,
        reachableBeforeAcceptance: true, validate: static parameters => ScaleRule.TryRead(parameters.Value, out _)
            ? null
            : new CommandError(CommandErrorCode.InvalidParameters, ScaleRule.Refusal(_Echo(parameters.Value)), "value"),
        examples: [new CommandExample("Scale to 150 %", "{\"value\":150}")]);

    /// <summary><c>ui.menuCollapsed.set</c>: collapses or expands the page rail (collapsed is the default).</summary>
    public static CommandDefinition<MenuCollapsedParameters, MenuCollapsedResult> SetMenuCollapsed { get; } = new("ui.menuCollapsed.set",
        "Shows the menu as icons only, or with names; applies only this setting of the active profile.", CommandKind.Change,
        reachableBeforeAcceptance: true);

    /// <summary><c>ui.details.resize</c>: sets the height share of the details panel of a page (0.15 to 0.85) for every
    /// window.</summary>
    /// <remarks>The validation refuses a page id over 256 characters and a share outside
    /// <see cref="DetailsShareRules"/> with
    /// <c>InvalidParameters</c> before the handler runs; the handler refuses an unknown or hidden page.
    /// Sync: <see cref="DetailsShareRules.Min"/> and <see cref="DetailsShareRules.Max"/> (the description names 0.15
    /// to 0.85).
    /// </remarks>
    /// <seealso cref="DetailsShares"/>
    public static CommandDefinition<DetailsResizeParameters, DetailsResizeResult> ResizeDetails { get; } = new("ui.details.resize",
        "Sets the share of the page height the details panel of a page takes, from 0.15 to 0.85; stored with the UI state.",
        CommandKind.Change, validate: static parameters => BaseCommandSet.CheckLength(parameters.Page, _MaxText, "page")
            ?? (DetailsShareRules.IsValid(parameters.Share)
                ? null
                : new CommandError(CommandErrorCode.InvalidParameters, Invariant($"share must be {DetailsShareRules.RangeText}."),
                    "share")),
        examples: [new CommandExample("Details at 40 % on Messages", "{\"page\":\"messages\",\"share\":0.4}")]);

    /// <summary>The text of a refused JSON value as the caller sent it, for the refusal sentence (which clips
    /// it).</summary>
    /// <param name="value">The value.</param>
    /// <returns>A string's text without quotes (<c>abc</c>), or the raw JSON of any other value (<c>125</c>,
    /// <c>1.5</c>, <c>null</c>).</returns>
    /// <remarks>The value is never <see cref="JsonValueKind.Undefined"/> here: the strict read requires <c>value</c>,
    /// and the
    /// pipeline's parameter log throws <see cref="InvalidOperationException"/> on an uninitialized
    /// <see cref="JsonElement"/> of a
    /// typed call (a caller bug) before the validation runs.</remarks>
    private static string _Echo(JsonElement value) => value.ValueKind == JsonValueKind.String
        ? value.GetString()
            ?? string.Empty
        : value.GetRawText();
}

/// <summary>The handlers of <see cref="UiCommands"/>. Thread-safe: the parts and the settings service are.</summary>
/// <param name="services">What the handlers read.</param>
internal sealed class UiCommandHandlers(BaseServices services)
{
    /// <summary>The language of texts for agents.</summary>
    private const string _AgentLanguage = "en";

    /// <summary>Reads the parts and the appearance.</summary>
    /// <param name="parameters">None.</param>
    /// <param name="context">The call.</param>
    /// <returns>The state.</returns>
    internal ValueTask<CommandResult<UiStateResult>> StateAsync(NoParameters parameters, CommandContext context)
    {
        using JsonDocument document = JsonDocument.Parse(services.Ui.Store.ReadJson());
        JsonElement parts = document.RootElement.GetProperty("parts").Clone();
        AppearanceResult appearance = _Appearance();

        // Collapsed unless the profile says expanded: the setting's default is on.
        bool collapsed = services.Profiles.Current.Manager.GetBoolSetting(BaseSettings.MenuCollapsed) != false;
        return ValueTask.FromResult(CommandResult.Ok(new UiStateResult(parts, appearance.Theme, appearance.Scale,
            appearance.Language, collapsed)));
    }

    /// <summary>The camel-case names of the public properties of a parameters type (its JSON names), in declaration
    /// order.</summary>
    /// <param name="type">The parameters type, or null.</param>
    /// <returns>The names; empty for a page without parameters.</returns>
    private static IReadOnlyList<string> _ParameterNames(Type? type) => type is null
        ? []
        : [.. type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(static property => JsonNamingPolicy
            .CamelCase.ConvertName(property.Name))];

    /// <summary>Lists the pages; before acceptance only those reachable then.</summary>
    /// <param name="parameters">None.</param>
    /// <param name="context">The call.</param>
    /// <returns>The pages.</returns>
    internal ValueTask<CommandResult<PageListResult>> PagesAsync(NoParameters parameters, CommandContext context)
    {
        UiRuntime ui = services.Ui;
        bool open = services.Gate.IsOpen;
        List<PageItem> items = [];
        foreach (PageDeclaration page in ui.Pages.Visible)
        {
            if (!open && !page.ReachableBeforeAcceptance)
            {
                continue;
            }

            PageAvailability availability = PageRegistry.AvailabilityOf(page);
            items.Add(new PageItem(page.Id, page.Title.Resolve(services.Texts, _AgentLanguage), page.Icon, page.Place,
                page.Order, availability.Enabled,
                availability.Enabled
                    ? null
                    : availability.Reason?.Resolve(services.Texts, _AgentLanguage), page.ReachableBeforeAcceptance,
                page.Badge?.Resolve(services.Texts, _AgentLanguage), page.Owner, _ParameterNames(page.ParametersType),
                page.Group?.Resolve(services.Texts, _AgentLanguage),
                page.Description?.Resolve(services.Texts, _AgentLanguage)));
        }

        return ValueTask.FromResult(CommandResult.Ok(new PageListResult(items, ui.Pages.StartPage, ui.Pages.OpenPage
            .Value)));
    }

    /// <summary>Opens a page in every window.</summary>
    /// <param name="parameters">The page and its parameters.</param>
    /// <param name="context">The call.</param>
    /// <returns>The open page, or the refusal: an unknown or disabled page, parameters the page's type refuses,
    /// parameters given to an
    /// alias (<c>InvalidParameters</c> naming <c>parameters</c>: <c>Page 'licenses' takes no parameters.</c>), or for
    /// the Settings page
    /// a tab no scope has (<c>InvalidParameters</c> naming <c>tab</c>: <c>There is no settings tab "{tab}".</c>), or
    /// for the About page a
    /// part it does not have (<c>InvalidParameters</c> naming <c>part</c>, with the allowed part <c>licenses</c>). An
    /// alias answers
    /// with the page it opened (<c>licenses</c> → <c>about</c> with <c>{"part":"licenses"}</c>).</returns>
    internal ValueTask<CommandResult<PageRef>> NavigateAsync(NavigateParameters parameters, CommandContext context)
    {
        PageRegistry pages = services.Ui.Pages;
        bool given = parameters.Parameters is { ValueKind: not JsonValueKind.Null and not JsonValueKind.Undefined };

        // An alias (licenses) is its target page with fixed parameters: it takes none of its own, and every later rule
        // (gate,
        // availability, the strict read) runs for the target, so the alias opens exactly what the target with those
        // parameters opens.
        string id = parameters.Page;
        string? aliasJson = null;
        if (PageRegistry.TryResolveAlias(id, out PageRef? alias))
        {
            if (given)
            {
                return _Refuse<PageRef>(new CommandError(CommandErrorCode.InvalidParameters, Invariant($"Page '{id}' takes no parameters."), "parameters"));
            }

            id = alias.Id;
            aliasJson = alias.ParametersJson;
        }

        if (!pages.TryGetVisible(id, out PageDeclaration? page))
        {
            return _Refuse<PageRef>(pages.UnknownPage(parameters.Page));
        }

        if (!services.Gate.IsOpen && !page.ReachableBeforeAcceptance)
        {
            return _Refuse<PageRef>(CommandPipeline.LicenseNotAccepted);
        }

        PageAvailability availability = PageRegistry.AvailabilityOf(page);
        if (!availability.Enabled)
        {
            string reason = availability.Reason?.Resolve(services.Texts, _AgentLanguage) ?? "not available now";
            return _Refuse<PageRef>(new CommandError(CommandErrorCode.InvalidState, Invariant($"Page '{page.Id}' is disabled: {reason}.")));
        }

        // Typed parameters: a page without a type takes none; a typed page reads them strictly, an alias's fixed ones
        // included.
        string? json = null;
        if (page.ParametersType is null && given)
        {
            return _Refuse<PageRef>(new CommandError(CommandErrorCode.InvalidParameters, Invariant($"Page '{page.Id}' takes no parameters."), "parameters"));
        }

        if (page.ParametersType is { } type)
        {
            ParameterShape shape = ParameterShape.For(type);
            byte[] utf8 = given
                ? JsonSerializer.SerializeToUtf8Bytes(parameters.Parameters!.Value)
                : aliasJson is null
                    ? []
                    : Encoding.UTF8.GetBytes(aliasJson);
            if (!StrictParameters.TryRead(utf8, shape, Invariant($"page {page.Id}"), out object? read,
                out CommandError error))
            {
                return _Refuse<PageRef>(error);
            }

            // The page's own rule after the strict read: the Settings page refuses a tab that no scope has now.
            if (read is SettingsPageParameters settingsParameters
                && PageRegistry.CheckSettingsParameters(settingsParameters, services.Settings.Scopes()) is { } refused)
            {
                return _Refuse<PageRef>(refused);
            }

            // About refuses a part it does not have, naming the allowed one.
            if (read is AboutPageParameters aboutParameters && PageRegistry.CheckAboutParameters(
                aboutParameters) is { } unknownPart)
            {
                return _Refuse<PageRef>(unknownPart);
            }

            json = JsonSerializer.Serialize(read, shape.TypeInfo);
        }

        PageRef next = new(page.Id, json);
        services.Ui.Store.Set(pages.OpenPage, next);
        services.Ui.ScheduleSave();
        return ValueTask.FromResult(CommandResult.Ok(next));
    }

    /// <summary>Sets and applies the theme.</summary>
    /// <param name="parameters">The theme.</param>
    /// <param name="context">The call.</param>
    /// <returns>The appearance.</returns>
    internal ValueTask<CommandResult<AppearanceResult>> SetThemeAsync(AppearanceTextParameters parameters,
        CommandContext context) =>
        _SetAppearanceAsync(BaseSettings.Theme, parameters.Value);

    /// <summary>Sets and applies the language.</summary>
    /// <param name="parameters">The language code.</param>
    /// <param name="context">The call.</param>
    /// <returns>The appearance.</returns>
    internal ValueTask<CommandResult<AppearanceResult>> SetLanguageAsync(AppearanceTextParameters parameters,
        CommandContext context) =>
        _SetAppearanceAsync(ValueRules.Language, parameters.Value);

    /// <summary>Sets and applies the UI scale; the validation of <see cref="UiCommands.SetScale"/> checked the
    /// value.</summary>
    /// <param name="parameters">The scale.</param>
    /// <param name="context">The call.</param>
    /// <returns>The appearance.</returns>
    internal ValueTask<CommandResult<AppearanceResult>> SetScaleAsync(AppearanceScaleParameters parameters,
        CommandContext context) =>
        _SetAppearanceAsync(BaseSettings.Scale, parameters.Value.GetInt64().ToString(CultureInfo.InvariantCulture));

    /// <summary>Sets and applies only <c>ui.menuCollapsed</c>.</summary>
    /// <param name="parameters">The value.</param>
    /// <param name="context">The call.</param>
    /// <returns>The value afterwards.</returns>
    internal async ValueTask<CommandResult<MenuCollapsedResult>> SetMenuCollapsedAsync(
        MenuCollapsedParameters parameters, CommandContext context)
    {
        SettingsService settings = services.Settings;
        if (!settings.TrySetPending(SettingScopeId.Profile, BaseSettings.MenuCollapsed, parameters.Value
            ? "true"
            : "false", out string? problem))
        {
            return CommandResult.Fail<MenuCollapsedResult>(new CommandError(CommandErrorCode.InvalidParameters, problem,
                "value"));
        }

        _ = await settings.ApplyAsync(SettingScopeId.Profile, BaseSettings.MenuCollapsed).ConfigureAwait(false);
        bool collapsed = services.Profiles.Current.Manager.GetBoolSetting(BaseSettings.MenuCollapsed) != false;
        return CommandResult.Ok(new MenuCollapsedResult(collapsed));
    }

    /// <summary>Stores the details share of a page for every window and schedules a save of the UI state
    /// file.</summary>
    /// <param name="parameters">The page and the share; the validation of <see cref="UiCommands.ResizeDetails"/>
    /// checked the share.</param>
    /// <param name="context">The call.</param>
    /// <returns>The page and the stored share, or <c>InvalidParameters</c> naming <c>page</c> for an unknown or hidden
    /// page (the
    /// sentence of <c>ui.navigate</c>, listing the page ids).</returns>
    internal ValueTask<CommandResult<DetailsResizeResult>> ResizeDetailsAsync(DetailsResizeParameters parameters,
        CommandContext context)
    {
        // The same page rule as ui.navigate: a share is kept only for a page a window can show.
        PageRegistry pages = services.Ui.Pages;
        if (!pages.TryGetVisible(parameters.Page, out PageDeclaration? page))
        {
            return _Refuse<DetailsResizeResult>(pages.UnknownPage(parameters.Page));
        }

        services.Ui.Details.Set(services.Ui.Store, page.Id, parameters.Share);
        return ValueTask.FromResult(CommandResult.Ok(new DetailsResizeResult(page.Id, parameters.Share)));
    }

    /// <summary>Sets a profile key through the settings service and applies only that key (the path of
    /// <c>settings.apply</c>).</summary>
    /// <param name="key">The key.</param>
    /// <param name="value">The value text.</param>
    /// <returns>The appearance, or <c>InvalidParameters</c> naming <c>value</c> with the service's sentence.</returns>
    private async ValueTask<CommandResult<AppearanceResult>> _SetAppearanceAsync(string key, string value)
    {
        SettingsService settings = services.Settings;
        if (!settings.TrySetPending(SettingScopeId.Profile, key, value, out string? problem))
        {
            return CommandResult.Fail<AppearanceResult>(new CommandError(CommandErrorCode.InvalidParameters, problem,
                "value"));
        }

        // Only this key: pending edits of the person on the Settings page stay pending until they press Apply.
        _ = await settings.ApplyAsync(SettingScopeId.Profile, key).ConfigureAwait(false);
        return CommandResult.Ok(_Appearance());
    }

    /// <summary>The appearance of the active profile, read once.</summary>
    /// <returns>The appearance.</returns>
    private AppearanceResult _Appearance()
    {
        SettingsManager profile = services.Profiles.Current.Manager;
        string theme = profile.GetEnumSetting(BaseSettings.Theme)?.Name ?? "dark";
        // Invariant: the enum choices hold the stored value at 200 or below, so the narrowing never throws.
        int scale = checked((int)(profile.GetEnumSetting(BaseSettings.Scale)?.Value ?? (ulong)ScaleRule.Default));
        string language = profile.GetStringSetting(ValueRules.Language) ?? "en";
        return new AppearanceResult(theme, scale, language);
    }

    /// <summary>An error answer.</summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="error">The error.</param>
    /// <returns>The answer.</returns>
    private static ValueTask<CommandResult<T>> _Refuse<T>(CommandError error)
        where T : class => ValueTask.FromResult(CommandResult.Fail<T>(error));
}
