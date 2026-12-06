// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Commands.Base;

/// <summary>The <c>settings.*</c> family: the gate's narrow rule and the plugin paths from agents.</summary>
[Category("Slow")] // Slow by design: every test composes the whole core over a temporary settings folder.
public sealed class SettingsCommandTests
{
    /// <summary>A relative entry.</summary>
    private static readonly string[] _Relative = ["plugins"];

    /// <summary>An entry that leaves its folder.</summary>
    private static readonly string[] _Parent = ["../x"];

    /// <summary>The parameters JSON of <c>settings.set</c>.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="key">The key.</param>
    /// <param name="value">The value text.</param>
    /// <returns>The JSON.</returns>
    internal static string SetJson(string scope, string key, string value) =>
        JsonSerializer.Serialize(new Dictionary<string, string> { ["scope"] = scope, ["key"] = key, ["value"] = value });

    [Test, Property("Card", "TEST-PLUGIN-PATHS-BEFORE-ACCEPT")]
    public async Task PluginPathsSettableBeforeAcceptanceOnly()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path,
            TestComposition.WithTestKindOnly);
        await Assert.That(core.Licenses.IsOpen).IsFalse();
        string paths = JsonSerializer.Serialize(new[] { folder.Combine("plugins") });

        JsonCommandAnswer set = await core.Commands.Run("settings.set", SetJson("application", PluginPathsSetting.Name, paths), CommandOrigin
            .Rest);
        await Assert.That(set.Ok).IsTrue();
        JsonCommandAnswer apply = await core.Commands.Run("settings.apply", "{\"scope\":\"application\"}", CommandOrigin.Rest);
        await Assert.That(apply.Ok).IsTrue();
        await Assert.That(SampleSettings.Row(core, SettingScopeId.Application, PluginPathsSetting.Name).ValueText)
            .IsEqualTo(paths);

        JsonCommandAnswer other = await core.Commands.Run("settings.set", SetJson("application", "log.level", "debug"), CommandOrigin.Rest);
        await Assert.That(Expect.Error(other).Code).IsEqualTo(CommandErrorCode.LicenseNotAccepted);
        JsonCommandAnswer profile = await core.Commands.Run("settings.apply", "{\"scope\":\"profile\"}", CommandOrigin.Rest);
        await Assert.That(Expect.Error(profile).Code).IsEqualTo(CommandErrorCode.LicenseNotAccepted);
        JsonCommandAnswer readAll = await core.Commands.Run("settings.read", "{}", CommandOrigin.Rest);
        await Assert.That(Expect.Error(readAll).Code).IsEqualTo(CommandErrorCode.LicenseNotAccepted);
        JsonCommandAnswer readPlugins = await core.Commands.Run("settings.read", "{\"group\":\"plugins\"}", CommandOrigin.Rest);
        await Assert.That(readPlugins.Ok).IsTrue();
    }

    [Test, Property("Card", "TEST-SETTINGS-PATHS-UNTRUSTED")]
    public async Task PluginPathsFromAgentsAreAbsoluteAndUnique()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path,
            TestComposition.WithTestKindOnly);
        string a = folder.Combine("a");
        string b = folder.Combine("b");
        (string Value, string Entry, string RuleFragment)[] refused =
        [
            (JsonSerializer.Serialize(_Relative), "plugins", "fully qualified"),
            (JsonSerializer.Serialize(_Parent), "../x", "fully qualified"),
            (JsonSerializer.Serialize(new[] { a, a }), a, "same path"),
        ];
        foreach ((string value, string entry, string ruleFragment) in refused)
        {
            JsonCommandAnswer answer = await core.Commands.Run("settings.set", SetJson("application", PluginPathsSetting.Name, value),
                CommandOrigin.Rest);
            CommandError error = Expect.Error(answer);
            await Assert.That(error.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
            await Assert.That(error.Parameter).IsEqualTo("value");
            await Assert.That(error.Message).Contains("plugins.paths");
            await Assert.That(error.Message).Contains(entry[..Math.Min(entry.Length, 24)]);
            await Assert.That(error.Message).Contains(ruleFragment);
            await Assert.That(SampleSettings.Row(core, SettingScopeId.Application, PluginPathsSetting.Name).PendingText)
                .IsNull();
        }

        string accepted = JsonSerializer.Serialize(new[] { b, a });
        JsonCommandAnswer ok = await core.Commands.Run("settings.set", SetJson("application", PluginPathsSetting.Name, accepted), CommandOrigin
            .Rest);
        await Assert.That(ok.Ok).IsTrue();
        await Assert.That(SampleSettings.Row(core, SettingScopeId.Application, PluginPathsSetting.Name).PendingText)
            .IsEqualTo(accepted);
    }

    [Test]
    public async Task AgentsCannotChangeAccessSettings()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path);
        await TestComposition.AcceptAndLoadAsync(core);
        string json = SetJson("application", BaseSettings.AccessRestrictAgentFiles, "false");
        foreach (CommandOrigin origin in new[] { CommandOrigin.Rest, CommandOrigin.Mcp })
        {
            CommandError error = Expect.Error(await core.Commands.Run("settings.set", json, origin));
            await Assert.That(error.Code).IsEqualTo(CommandErrorCode.NotAllowed);
            await Assert.That(error.Message).Contains("it can only be done in the application window or on the command line");
        }

        await Assert.That(SampleSettings.Row(core, SettingScopeId.Application, BaseSettings.AccessRestrictAgentFiles)
            .PendingText).IsNull();
        await Assert.That((await core.Commands.Run("settings.set", json, CommandOrigin.Cli)).Ok).IsTrue();
    }

    [Test]
    public async Task AgentsCannotRestoreAccessSettings()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path);
        await TestComposition.AcceptAndLoadAsync(core);
        string on = SetJson("application", BaseSettings.AccessRestrictAgentFiles, "true");
        await Assert.That((await core.Commands.Run("settings.set", on, CommandOrigin.Ui)).Ok).IsTrue();
        await Assert.That((await core.Commands.Run("settings.apply", "{\"scope\":\"application\"}", CommandOrigin.Ui)).Ok).IsTrue();
        string restore = Invariant($"{{\"scope\":\"application\",\"key\":\"{BaseSettings.AccessRestrictAgentFiles}\"}}");

        foreach (CommandOrigin origin in new[] { CommandOrigin.Rest, CommandOrigin.Mcp, CommandOrigin.Replay })
        {
            CommandError error = Expect.Error(await core.Commands.Run("settings.restoreDefault", restore, origin));
            await Assert.That(error.Code).IsEqualTo(CommandErrorCode.NotAllowed);
            await Assert.That(error.Parameter).IsEqualTo("key");
            await Assert.That(error.Message).StartsWith("settings.restoreDefault of access.restrictAgentFiles is not allowed from origin");
        }

        await Assert.That(SampleSettings.Row(core, SettingScopeId.Application, BaseSettings.AccessRestrictAgentFiles)
            .ValueText).IsEqualTo("true");
        await Assert.That((await core.Commands.Run("settings.restoreDefault", restore, CommandOrigin.Ui)).Ok).IsTrue();
    }

    [Test]
    public async Task ThemeSetAppliesOnlyItsKey()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path);
        await TestComposition.AcceptAndLoadAsync(core);
        await Assert.That((await core.Commands.Run("settings.set", SetJson("profile", BaseSettings.MenuCollapsed, "false"))).Ok).IsTrue();

        JsonCommandAnswer theme = await core.Commands.Run("ui.theme.set", "{\"value\":\"light\"}");

        await Assert.That(theme.Ok).IsTrue();
        await Assert.That(SampleSettings.Row(core, SettingScopeId.Profile, "ui.theme").ValueText).IsEqualTo("light");
        await Assert.That(SampleSettings.Row(core, SettingScopeId.Profile, BaseSettings.MenuCollapsed).PendingText)
            .IsEqualTo("false");
        await Assert.That(SampleSettings.Row(core, SettingScopeId.Profile, BaseSettings.MenuCollapsed).ValueText)
            .IsEqualTo("true");
    }

    [Test]
    public async Task CliLabelOverHttpCannotChangeAccessSettings()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path);
        await TestComposition.AcceptAndLoadAsync(core);
        CommandCallOptions http = new(ViaHttp: true);
        string set = SetJson("application", BaseSettings.AccessRestrictAgentFiles, "true");
        string restore = Invariant($"{{\"scope\":\"application\",\"key\":\"{BaseSettings.AccessRestrictAgentFiles}\"}}");

        CommandError refusedSet = Expect.Error(await core.Commands.Run("settings.set", set, CommandOrigin.Cli, http));
        CommandError refusedRestore = Expect.Error(await core.Commands.Run("settings.restoreDefault", restore, CommandOrigin.Cli, http));

        await Assert.That(refusedSet.Message).IsEqualTo("settings.set of access.restrictAgentFiles is not allowed from origin cli over HTTP: "
            + "it can only be done in the application window or on the command line without a running instance.");
        await Assert.That(refusedRestore.Code).IsEqualTo(CommandErrorCode.NotAllowed);
        await Assert.That((await core.Commands.Run("settings.set", SetJson("profile", "ui.theme", "dark"), CommandOrigin.Cli, http)).Ok).IsTrue();
        await Assert.That((await core.Commands.Run("settings.set", set, CommandOrigin.Cli)).Ok).IsTrue();
    }

    [Test]
    public async Task RefusalsNameScopeKeyOrValue()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path);
        await TestComposition.AcceptAndLoadAsync(core);
        CommandError scope = Expect.Error(await core.Commands.Run("settings.set", SetJson("nowhere", "ui.theme", "dark")));
        await Assert.That(scope.Parameter).IsEqualTo("scope");
        CommandError key = Expect.Error(await core.Commands.Run("settings.set", SetJson("profile", "ui.thme", "dark")));
        await Assert.That(key.Parameter).IsEqualTo("key");
        await Assert.That(key.Message).IsEqualTo("Unknown setting ui.thme. Did you mean ui.theme?");
        CommandError value = Expect.Error(await core.Commands.Run("settings.set", SetJson("profile", "ui.theme", "blue")));
        await Assert.That(value.Parameter).IsEqualTo("value");
        JsonCommandAnswer restored = await core.Commands.Run("settings.restoreDefault", "{\"scope\":\"profile\",\"key\":\"ui.theme\"}");
        await Assert.That(restored.Ok).IsTrue();
    }
}

/// <summary>The <c>profiles.*</c> family.</summary>
[Category("Slow")] // Slow by design: every test composes the whole core over a temporary settings folder.
public sealed class ProfileCommandTests
{
    /// <summary>Composes the core and accepts the licenses.</summary>
    /// <param name="folder">The settings folder.</param>
    /// <returns>The composition.</returns>
    private static async Task<CoreComposition> _OpenAsync(string folder)
    {
        CoreComposition core = await TestComposition.BuildAsync(folder);
        await TestComposition.AcceptAndLoadAsync(core);
        return core;
    }

    [Test, Property("Card", "TEST-PROFILE-DELETE-LAST")]
    public async Task LastProfileIsNotDeleted()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _OpenAsync(folder.Path);
        CommandCallOptions confirm = new(Confirm: true);
        JsonCommandAnswer last = await core.Commands.Run("profiles.delete", "{\"name\":\"default\"}", CommandOrigin.Rest, confirm);
        CommandError error = Expect.Error(last);
        await Assert.That(error.Code).IsEqualTo(CommandErrorCode.InvalidState);
        await Assert.That(error.Message).IsEqualTo("Profile 'default' is the last profile and cannot be deleted.");
        await Assert.That(Directory.Exists(
            Path.Combine(folder.Path, SettingsStorageLayout.ProfilesFolderName, "default"))).IsTrue();

        await Assert.That((await core.Commands.Run("profiles.create", "{\"name\":\"work\"}", CommandOrigin.Rest)).Ok).IsTrue();
        JsonCommandAnswer deleted = await core.Commands.Run("profiles.delete", "{\"name\":\"work\"}", CommandOrigin.Rest, confirm);
        await Assert.That(deleted.Ok).IsTrue();
        await Assert.That(core.Profiles.List()).IsEquivalentTo(["default"]);
    }

    [Test]
    public async Task DeleteDryRunDeletesNothing()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _OpenAsync(folder.Path);
        _ = await core.Commands.Run("profiles.create", "{\"name\":\"work\"}");
        JsonCommandAnswer dry = await core.Commands.Run("profiles.delete", "{\"name\":\"work\"}", CommandOrigin.Rest, new CommandCallOptions(
            DryRun: true));
        await Assert.That(dry.Ok).IsTrue();
        ProfileList after = Expect.NotNull(JsonSerializer.Deserialize<ProfileList>(Expect.NotNull(dry.ResultJson),
            BaseJson.Options));
        await Assert.That(after.Names).IsEquivalentTo(["default"]);
        await Assert.That(core.Profiles.List()).IsEquivalentTo(["default", "work"]);
    }

    [Test]
    public async Task BlankNameRefused()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _OpenAsync(folder.Path);
        CommandError error = Expect.Error(await core.Commands.Run("profiles.create", "{\"name\":\" \"}"));
        await Assert.That(error.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(error.Parameter).IsEqualTo("name");
    }

    [Test]
    public async Task SwitchAndRenameAnswerTheList()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _OpenAsync(folder.Path);
        _ = await core.Commands.Run("profiles.create", "{\"name\":\"work\"}");
        await Assert.That((await core.Commands.Run("profiles.switch", "{\"name\":\"work\"}")).Ok).IsTrue();
        await Assert.That(core.Profiles.Active).IsEqualTo("work");
        CommandError active = Expect.Error(await core.Commands.Run("profiles.rename", "{\"oldName\":\"work\",\"newName\":\"office\"}"));
        await Assert.That(active.Code).IsEqualTo(CommandErrorCode.InvalidState);
        await Assert.That((await core.Commands.Run("profiles.rename", "{\"oldName\":\"default\",\"newName\":\"main\"}")).Ok).IsTrue();
        await Assert.That(core.Profiles.List()).IsEquivalentTo(["main", "work"]);
        JsonCommandAnswer status = await core.Commands.Run("app.status");
        await Assert.That(Expect.NotNull(status.ResultJson)).Contains("\"profile.active\"");
    }

    [Test]
    public async Task ConfirmCloseIsOnByDefaultAndFollowsTheProfile()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _OpenAsync(folder.Path);
        bool? fresh = core.Settings.View(SettingScopeId.Profile).GetBoolSetting(BaseSettings.WidgetsConfirmClose);
        await Assert.That((await core.Commands.Run("settings.set", SettingsCommandTests.SetJson("profile", BaseSettings
            .WidgetsConfirmClose, "false"))).Ok).IsTrue();
        await Assert.That((await core.Commands.Run("settings.apply", "{\"scope\":\"profile\"}")).Ok).IsTrue();
        bool? off = core.Settings.View(SettingScopeId.Profile).GetBoolSetting(BaseSettings.WidgetsConfirmClose);

        _ = await core.Commands.Run("profiles.create", "{\"name\":\"work\"}");
        await Assert.That((await core.Commands.Run("profiles.switch", "{\"name\":\"work\"}")).Ok).IsTrue();
        bool? other = core.Settings.View(SettingScopeId.Profile).GetBoolSetting(BaseSettings.WidgetsConfirmClose);
        await Assert.That((await core.Commands.Run("profiles.switch", "{\"name\":\"default\"}")).Ok).IsTrue();
        bool? back = core.Settings.View(SettingScopeId.Profile).GetBoolSetting(BaseSettings.WidgetsConfirmClose);

        await Assert.That(fresh).IsTrue();
        await Assert.That(off).IsFalse();
        await Assert.That(other).IsTrue();
        await Assert.That(back).IsFalse();
    }
}
