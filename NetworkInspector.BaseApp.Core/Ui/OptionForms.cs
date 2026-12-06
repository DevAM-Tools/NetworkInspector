// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Ui;

/// <summary>Parameters of an option form.</summary>
/// <param name="InitialJson">Start values as a JSON object of the result's properties, or null for the declared
/// defaults.</param>
public sealed record OptionFormParameters(string? InitialJson = null);

/// <summary>An option form: a popup whose fields are setting declarations and whose result is
/// <typeparamref name="TResult"/>.
/// The field key <c>a.b.c</c> maps to the result's JSON property <c>c</c>.</summary>
/// <typeparam name="TResult">The result record.</typeparam>
/// <remarks>Immutable; thread-safe. An answer from any origin is checked with the same declarations, so agents get the
/// sentences
/// of the Settings page too.</remarks>
public sealed class OptionFormType<TResult>
    where TResult : class
{
    /// <summary>Creates the form type.</summary>
    /// <param name="id">The popup type id.</param>
    /// <param name="title">The title.</param>
    /// <param name="owner">Who declares it.</param>
    /// <param name="declare">The declarations.</param>
    /// <param name="answerCommand">The command an accepted answer runs with the answerer's origin, or null.</param>
    /// <remarks>The declarations run once per opened form on a fresh in-memory manager, so values never reach a
    /// settings file; the
    /// group must be registered first.</remarks>
    /// <exception cref="ArgumentException">The id or the result type breaks its rule.</exception>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public OptionFormType(string id, LocalText title, string owner, Action<SettingsRegistrar> declare,
        CommandDefinition? answerCommand = null)
    {
        ArgumentNullException.ThrowIfNull(declare);
        Declare = declare;
        // The start values are checked when the popup opens, so a broken initialJson never reaches a window.
        Popup = new PopupType<OptionFormParameters, TResult>(id, title, owner, [OptionForms.OkButton], answerCommand,
            _Check,
            checkParameters: OptionForms.CheckInitial);
    }

    /// <summary>The popup type of the form (its view is the generic option form).</summary>
    public PopupType<OptionFormParameters, TResult> Popup { get; }

    /// <summary>The parameters of a check: the declared defaults.</summary>
    private static readonly OptionFormParameters _NoInitial = new();

    /// <summary>The declarations of the fields.</summary>
    internal Action<SettingsRegistrar> Declare { get; }

    /// <summary>Checks an answer with fresh declarations: each field's value must read and pass the
    /// declaration.</summary>
    /// <param name="result">The answer.</param>
    /// <returns><c>InvalidParameters</c> with the Settings sentence and the property, or null.</returns>
    private CommandError? _Check(TResult result)
    {
        using OptionFormSession session = OptionFormSession.Open(this, _NoInitial);
        using JsonDocument document = JsonDocument.Parse(JsonSerializer.Serialize(result, BaseJson.Options));
        return session.TryRead(document.RootElement, out string? property, out string? problem)
            ? null
            : new CommandError(CommandErrorCode.InvalidParameters, problem, property);
    }
}

/// <summary>Names shared by the option forms.</summary>
internal static class OptionForms
{
    /// <summary>The one button of an option form answer.</summary>
    internal const string OkButton = "OK";

    /// <summary>The JSON property of a field key: its last segment.</summary>
    /// <param name="key">The key, for example <c>sample.counter.startValue</c>.</param>
    /// <returns>The property, for example <c>startValue</c>.</returns>
    internal static string PropertyOf(string key) => key[(key.LastIndexOf('.') + 1)..];

    /// <summary>The refusal of start values that are not one JSON object, or null; the parameters check of every option
    /// form.</summary>
    /// <param name="parameters">The popup's parameters.</param>
    /// <returns><c>InvalidParameters</c> naming <c>initialJson</c>, or null for none or one object.</returns>
    /// <remarks>Security: <c>ui.popup.open</c> takes the text from an agent. Threat: a broken text that every window
    /// parses while
    /// it renders the form, which ends its circuit. Mitigation: the open refuses it, so it never reaches the shared
    /// stack.</remarks>
    internal static CommandError? CheckInitial(OptionFormParameters parameters)
    {
        if (parameters.InitialJson is not { Length: > 0 } json)
        {
            return null;
        }

        if (!TryParseInitial(json, out JsonDocument? document))
        {
            return new CommandError(CommandErrorCode.InvalidParameters, "initialJson must be one JSON object.", "initialJson");
        }

        document.Dispose();
        return null;
    }

    /// <summary>Parses start values without an exception: one JSON object within the depth of
    /// <see cref="BaseJson.Options"/>.</summary>
    /// <param name="json">The text.</param>
    /// <param name="document">The parsed object when the method returns <see langword="true"/>; the caller disposes
    /// it.</param>
    /// <returns><see langword="true"/> for one JSON object.</returns>
    internal static bool TryParseInitial(string json, [NotNullWhen(true)] out JsonDocument? document)
    {
        document = null;
        try
        {
            JsonDocument parsed = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = BaseJson.MaxDepth });
            if (parsed.RootElement.ValueKind == JsonValueKind.Object)
            {
                document = parsed;
                return true;
            }

            parsed.Dispose();
            return false;
        }
        catch (JsonException)
        {
            // Broken text is an expected refusal of agent input, answered by the caller with its own sentence.
            return false;
        }
    }
}

/// <summary>The working state of one open form in one window: rows, edits, problems, result.</summary>
/// <remarks>Not thread-safe: one per view. Problems come from the settings package's text parse and pending check, the
/// same path
/// <see cref="SettingsService.TrySetPending"/> takes, so sentences are identical to the Settings page.</remarks>
public sealed class OptionFormSession : IDisposable
{
    /// <summary>The in-memory manager of the fields.</summary>
    private readonly SettingsManager _Manager;

    /// <summary>The refusal of each refused field.</summary>
    private readonly Dictionary<string, string> _Problems = new(StringComparer.Ordinal);

    /// <summary>The start values.</summary>
    private readonly Dictionary<string, SettingValue> _Start = new(StringComparer.Ordinal);

    /// <summary>Creates the session over a declared manager.</summary>
    /// <param name="manager">The manager.</param>
    private OptionFormSession(SettingsManager manager) => _Manager = manager;

    /// <summary>Whether any field differs from its start value or holds a refused text.</summary>
    public bool HasEdits => _Problems.Count > 0 || _Manager.AllSettings.Any(setting => _Start[setting.Name] != setting
        .PendingValue);

    /// <summary>Opens a session: fresh declarations, then the start values of <paramref name="parameters"/>.</summary>
    /// <typeparam name="TResult">The result record.</typeparam>
    /// <param name="form">The form type.</param>
    /// <param name="parameters">The parameters.</param>
    /// <returns>The session.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static OptionFormSession Open<TResult>(OptionFormType<TResult> form, OptionFormParameters parameters)
        where TResult : class
    {
        ArgumentNullException.ThrowIfNull(form);
        ArgumentNullException.ThrowIfNull(parameters);
        SettingsManager manager = new();
        form.Declare(new SettingsRegistrar(manager));
        OptionFormSession session = new(manager);
        // The open refused broken start values already (OptionForms.CheckInitial); a text that still does not parse (a
        // stack entry
        // written before that check) leaves the declared defaults instead of throwing in the window.
        if (parameters.InitialJson is { Length: > 0 } initial && OptionForms.TryParseInitial(initial,
            out JsonDocument? document))
        {
            using (document)
            {
                _ = session.TryRead(document.RootElement, out _, out _);
            }
        }

        foreach (Setting setting in manager.AllSettings)
        {
            session._Start[setting.Name] = setting.PendingValue;
        }

        return session;
    }

    /// <summary>The rows of the fields in declaration order, with their pending text and problem.</summary>
    /// <returns>A new list.</returns>
    public IReadOnlyList<SettingRow> Rows()
    {
        List<SettingRow> rows = [];
        foreach (Setting setting in _Manager.AllSettings)
        {
            SettingGroup? group = _Manager.GetGroup(setting.GroupName);
            string groupUiName = group?.UiName ?? setting.GroupName;
            string? groupDescription = string.IsNullOrWhiteSpace(group?.Description)
                ? null
                : group.Description;
            _ = _Problems.TryGetValue(setting.Name, out string? problem);
            bool edited = _Start[setting.Name] != setting.PendingValue;
            string[]? choices = setting.EnumMetadata is { } metadata
                ? [.. metadata.AllowedValues.Select(static allowed => allowed.Name)]
                : null;
            SettingRowState state = problem is not null ? SettingRowState.Invalid
                : edited ? SettingRowState.Edited
                : SettingRowState.Default;
            bool isPath = setting.Type is SettingType.Path or SettingType.PathArray;
            rows.Add(new SettingRow(setting.Name, setting.UiName, setting.Description ?? string.Empty, setting
                .GroupName, groupUiName, string.Empty,
                SettingScopeId.Application, setting.Type.ToString(), SettingValueText.Format(setting, setting
                    .PendingValue),
                SettingValueText.Format(setting, setting.DefaultValue), null, state, problem, choices, null)
            {
                GroupDescription = groupDescription,
                PathKind = isPath ? setting.PathKind : null,
                PathFilters = isPath ? setting.PathFilters : null,
                AllowsRelativePath = isPath ? setting.AllowsRelativePath : null,
                Placeholder = setting.Placeholder,
            });
        }

        return rows;
    }

    /// <summary>Sets the text of one field.</summary>
    /// <param name="key">The field key.</param>
    /// <param name="valueText">The text form.</param>
    /// <param name="problem">The Settings page's sentence, or an unknown key.</param>
    /// <returns><see langword="true"/> when the value is taken.</returns>
    public bool TrySet(string key, string valueText, [NotNullWhen(false)] out string? problem)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(valueText);
        if (_Manager.GetSetting(key) is not { } setting)
        {
            problem = SettingsService.UnknownKey(key, []);
            return false;
        }

        if (!SettingValueText.TryParse(setting, valueText, out SettingValue value, out SettingProblem? parseProblem))
        {
            problem = SettingsService.RefusalOf(setting, valueText, parseProblem);
        }
        else if (!setting.TrySetPendingValue(value, out SettingProblem? setProblem))
        {
            problem = SettingsService.RefusalOf(setting, valueText, setProblem);
        }
        else
        {
            problem = null;
        }

        if (problem is null)
        {
            _ = _Problems.Remove(key);
            return true;
        }

        _Problems[key] = problem;
        return false;
    }

    /// <summary>The result JSON: one property per field (the key's last segment), the value in the setting's JSON
    /// form.</summary>
    /// <returns>The JSON object.</returns>
    public string ResultJson()
    {
        using MemoryStream stream = new();
        using (Utf8JsonWriter writer = new(stream))
        {
            writer.WriteStartObject();
            foreach (Setting setting in _Manager.AllSettings)
            {
                writer.WritePropertyName(OptionForms.PropertyOf(setting.Name));
                SettingValueJson.Write(writer, setting, setting.PendingValue);
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>Reads a JSON object of values into the fields (missing properties keep their value).</summary>
    /// <param name="values">The object.</param>
    /// <param name="property">The property of the first refused value.</param>
    /// <param name="problem">Its sentence.</param>
    /// <returns><see langword="false"/> at the first refused value.</returns>
    internal bool TryRead(JsonElement values, [NotNullWhen(false)] out string? property, [NotNullWhen(
        false)] out string? problem)
    {
        foreach (Setting setting in _Manager.AllSettings)
        {
            string name = OptionForms.PropertyOf(setting.Name);
            if (values.ValueKind != JsonValueKind.Object || !values.TryGetProperty(name, out JsonElement element))
            {
                continue;
            }

            string text = element.ValueKind == JsonValueKind.String
                ? element.GetString() ?? string.Empty
                : element.GetRawText();
            if (!SettingValueJson.TryRead(setting, element, out SettingValue value, out SettingProblem? readProblem))
            {
                (property, problem) = (name, SettingsService.RefusalOf(setting, text, readProblem));
                return false;
            }

            if (!setting.TrySetPendingValue(value, out SettingProblem? setProblem))
            {
                (property, problem) = (name, SettingsService.RefusalOf(setting, text, setProblem));
                return false;
            }
        }

        (property, problem) = (null, null);
        return true;
    }

    /// <summary>Releases the in-memory manager.</summary>
    public void Dispose() => _Manager.Dispose();
}
