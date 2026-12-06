// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>The bound of the app menu's nesting: an entry 8 submenu levels below its branch is accepted, one 9 levels
/// deep is refused
/// when it is added with one sentence that names the path and the bound; a plugin keeps its other entries and gets one
/// Error.</summary>
/// <remarks>Host effect: Contained. The application part runs on a bare <see cref="ShellBuilder"/>; the plugin part
/// runs the sample in
/// the test process with the built-in <see cref="MenuDepthPlugin"/>.
/// Sync: the depth sentence of <c>AppMenuTree.DepthProblem</c> and
/// the plugin's Error of <c>WebPluginBuilder.AddMenuEntry</c> (the expected texts below).</remarks>
public sealed class AppMenuDepthTests
{
    /// <summary>An application entry 8 submenu levels below its branch Test.</summary>
    private const string _EightDeep = "Test/L1/L2/L3/L4/L5/L6/L7/L8/Eight deep";

    /// <summary>An application entry 9 submenu levels below its branch Test.</summary>
    private const string _NineDeep = "Test/L1/L2/L3/L4/L5/L6/L7/L8/L9/Nine deep";

    /// <summary>An empty registry: the test labels are fixed texts.</summary>
    private static readonly TextRegistry _NoTexts = new();

    [Test, Property("Card", "TEST-UI-MENU-DEPTH-BOUND")]
    public async Task ApplicationEntryEightLevelsDeepIsAcceptedAndNineLevelsDeepIsRefusedWhenAdded()
    {
        WebRegistrations web = new();
        ShellBuilder builder = new(web, "Test Application");
        builder.AddMenuEntry(_Entry(_EightDeep, "test"));

        ArgumentException refused = (await Assert.That(() => builder.AddMenuEntry(_Entry(_NineDeep, "test")))
            .Throws<ArgumentException>())!;
        builder.Commit();
        List<string> keys = _Keys(AppMenuTree.Build(_Input(web.Shell.Menu, _NoTexts)));

        await Assert.That(refused.Message).IsEqualTo(
            Invariant($"The app menu path '{_NineDeep}' is 9 submenu levels deep; at most 8 are allowed below its branch. (Parameter 'entry')"));
        await Assert.That(web.Shell.Menu.Select(static contribution => contribution.Entry.Path)).IsEquivalentTo([
            _EightDeep]);
        await Assert.That(keys).Contains("app/test/l1/l2/l3/l4/l5/l6/l7/l8/eight deep");
        await Assert.That(keys.Where(static key => key.Contains("/l9", StringComparison.Ordinal) || key.EndsWith("nine deep",
            StringComparison.Ordinal)))
            .IsEmpty();
    }

    [Test, Property("Card", "TEST-UI-MENU-DEPTH-BOUND")]
    public async Task EmptySegmentAndSegmentOfSixtyFiveCharactersAreRefused()
    {
        ShellBuilder builder = new(new WebRegistrations(), "Test Application");

        await Assert.That(() => builder.AddMenuEntry(_Entry("Test//Entry", "test"))).Throws<ArgumentException>();
        await Assert.That(() => builder.AddMenuEntry(_Entry("Test/" + new string('a', 65), "test"))).Throws<ArgumentException>();
        await Assert.That(AppMenuTree.CheckPluginPath("Tools//Entry")).IsNotNull();
        await Assert.That(AppMenuTree.CheckPluginPath("Tools/" + new string('a', 65))).IsNotNull();
    }

    [Test, Property("Card", "TEST-UI-MENU-DEPTH-BOUND")]
    [Category("Slow")] // Slow by design: a whole application in process, for the load of its built-in plugin.
    public async Task PluginEntryNineLevelsDeepIsRefusedWithOneErrorAndThePluginKeepsItsOtherEntries()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync(static builder => builder.Core.PluginKinds
            .AddBuiltIn<MenuDepthPlugin>());
        await sample.AcceptLicensesAsync();
        WebRegistrations web = sample.App.Services.GetRequiredService<WebRegistrations>();

        List<string> keys = _Keys(AppMenuTree.Build(_Input(web.Shell.Menu, sample.Composition.Texts)));
        MessageEntry[] errors = [.. MessageReads.ReadAll(sample.Composition.Messages).Where(static message => message
            .Type == MessageType.Error
            && (message.Source.Contains(MenuDepthPlugin.UiName, StringComparison.Ordinal)
                || message.Text.Contains(MenuDepthPlugin.UiName, StringComparison.Ordinal)))];

        await Assert.That(keys).Contains("plugin/test.menudepth/shallow");
        await Assert.That(keys).Contains("plugin/test.menudepth/l1/l2/l3/l4/l5/l6/l7/l8/eight deep");
        await Assert.That(keys.Where(static key => key.Contains("/l9", StringComparison.Ordinal) || key.EndsWith("nine deep",
            StringComparison.Ordinal)))
            .IsEmpty();
        await Assert.That(errors.Length).IsEqualTo(1).Because(string.Join('\n', errors.Select(static error => error.Source
            + ": " + error.Text)));
        await Assert.That(errors[0].Text).IsEqualTo(Invariant($"Plugin {MenuDepthPlugin.UiName}: The app menu path '{MenuDepthPlugin.NineDeep}' is 9 ")
            + "submenu levels deep; at most 8 are allowed below its branch.");
    }

    [Test]
    [Category("Slow")] // Slow by design: a whole application in process, for the load of its built-in plugins.
    public async Task PluginSubmenuDeclarationGivesItsPartsAndABrokenDeclarationOrPathFailsOnlyItsPlugin()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync(static builder =>
        {
            builder.Core.PluginKinds.AddBuiltIn<MenuSubmenuPlugin>();
            builder.Core.PluginKinds.AddBuiltIn<MenuSubmenuTwicePlugin>();
            builder.Core.PluginKinds.AddBuiltIn<MenuSubmenuDeepPlugin>();
            builder.Core.PluginKinds.AddBuiltIn<MenuSubmenuIconPlugin>();
            builder.Core.PluginKinds.AddBuiltIn<MenuBadPathPlugin>();
        });
        await sample.AcceptLicensesAsync();
        WebRegistrations web = sample.App.Services.GetRequiredService<WebRegistrations>();
        JsonElement[] entries = await _PluginsAsync(sample);

        ImmutableArray<MenuNode> top = AppMenuTree.Build(_Input(web.Shell.Menu, sample.Composition
            .Texts) with { Submenus = web.Shell.Submenus });
        MenuNode tools = top.Single(static node => node.Key == "plugin/test.menusubmenu").Children.Single();
        MenuNode deep = tools.Children.Single(static node => node.Role == MenuItemRole.Submenu);
        string[] items = [.. _Plugin(entries, "test.menusubmenu").GetProperty("items").EnumerateArray()
            .Select(static item => item.GetProperty("kind").GetString() + "|" + item.GetProperty("name").GetString() + "|" + item
                .GetProperty("description").GetString())];

        await Assert.That(tools.Key).IsEqualTo("plugin/test.menusubmenu/tools");
        await Assert.That(tools.Label).IsEqualTo("Plugin tools");
        await Assert.That(tools.Icon).IsEqualTo(Icons.Add);
        await Assert.That(tools.Tooltip).IsEqualTo("The tools of the plugin");
        await Assert.That(deep.Label).IsEqualTo("Deeper");
        await Assert.That(items).Contains("menusubmenu|Tools|Plugin tools: a submenu of the app menu").Because(string.Join('\n', items));
        await Assert.That(_Failed(entries, "test.menusubmenutwice")).Contains("The app menu submenu 'tools' is declared twice.");
        await Assert.That(_Failed(entries, "test.menusubmenudeep")).Contains(
            "The app menu path '1/2/3/4/5/6/7/8/9' is 9 submenu levels deep; at most 8 are allowed below its branch.");
        await Assert.That(_Failed(entries, "test.menusubmenuicon")).Contains("The icon name of the app menu submenu 'Tools' has 1 to 64 characters.");
        await Assert.That(_Failed(entries, "test.menubadpath")).Contains(
            "The app menu path 'Tools//Wave' of a plugin needs an entry, each segment 1 to 64 characters, inside the plugin's branch.");
    }

    /// <summary>The <c>plugins.list</c> entries of a running sample, cloned out of the answer.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The entries.</returns>
    /// <exception cref="InvalidOperationException">The command was refused.</exception>
    private static async Task<JsonElement[]> _PluginsAsync(InProcessSample sample)
    {
        (int status, JsonDocument body) = await sample.PostCommandAsync("plugins.list", "{\"pageSize\":100}");
        using (body)
        {
            if (status != 200)
            {
                throw new InvalidOperationException(body.RootElement.GetRawText());
            }

            return [.. body.RootElement.GetProperty("result").GetProperty("entries").EnumerateArray().Select(static entry => entry
                .Clone())];
        }
    }

    /// <summary>The entry of one plugin by its unique name.</summary>
    /// <param name="entries">The entries.</param>
    /// <param name="name">The unique name.</param>
    /// <returns>The entry.</returns>
    private static JsonElement _Plugin(JsonElement[] entries, string name) => entries.Single(entry => entry.GetProperty(
        "name").GetString() == name);

    /// <summary>The reason of a plugin that failed to load.</summary>
    /// <param name="entries">The entries.</param>
    /// <param name="name">The unique name.</param>
    /// <returns>The reason; <c>not failed</c> with the state when the plugin did not fail.</returns>
    private static string _Failed(JsonElement[] entries, string name)
    {
        JsonElement entry = _Plugin(entries, name);
        string? state = entry.GetProperty("state").GetString();
        string reason = entry.TryGetProperty("reason", out JsonElement found) && found.GetString() is { } text
            ? text
            : string.Empty;
        return state == "failed"
            ? reason
            : "not failed: " + state;
    }

    /// <summary>An entry without a command.</summary>
    /// <param name="path">The path.</param>
    /// <param name="owner">The owner text.</param>
    /// <returns>The entry.</returns>
    private static AppMenuEntry _Entry(string path, string owner) => new(path, LocalText.Fixed(path.Split('/')[^1]),
        null, null, owner);

    /// <summary>The input with English texts and the profile <c>default</c>.</summary>
    /// <param name="contributions">The entries.</param>
    /// <param name="texts">The registry that resolves the labels.</param>
    /// <returns>The input.</returns>
    private static AppMenuInput _Input(ImmutableArray<MenuContribution> contributions, TextRegistry texts) =>
        new(new BaseTexts(), ["default"], "default", contributions, [], text => text.Resolve(texts, "en"));

    /// <summary>The key of every node of a tree, depth first.</summary>
    /// <param name="nodes">The top-level nodes.</param>
    /// <returns>The keys.</returns>
    private static List<string> _Keys(ImmutableArray<MenuNode> nodes)
    {
        List<string> keys = [];
        _Collect(nodes, keys);
        return keys;
    }

    /// <summary>Adds the keys of one level and of everything below it.</summary>
    /// <param name="nodes">The nodes of one level.</param>
    /// <param name="keys">Receives the keys.</param>
    private static void _Collect(ImmutableArray<MenuNode> nodes, List<string> keys)
    {
        foreach (MenuNode node in nodes)
        {
            keys.Add(node.Key);
            _Collect(node.Children, keys);
        }
    }
}

/// <summary>A built-in test plugin with three app menu entries in its branch: one directly in it, one 8 submenu levels
/// deep, and one 9
/// levels deep, which the base refuses.</summary>
[PluginEntry("test.menudepth", UiName, "App menu entries at and beyond the depth bound.")]
public sealed class MenuDepthPlugin : ISamplePlugin
{
    /// <summary>The plugin's UI name, the label of its branch.</summary>
    internal const string UiName = "Menu Depth Plugin";

    /// <summary>The path of the entry 9 submenu levels below the plugin's branch.</summary>
    internal const string NineDeep = "L1/L2/L3/L4/L5/L6/L7/L8/L9/Nine deep";

    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddMenuEntry(new AppMenuEntry("Shallow", LocalText.Fixed("Shallow"), null, null, builder.Plugin.Name));
        builder.AddMenuEntry(new AppMenuEntry("L1/L2/L3/L4/L5/L6/L7/L8/Eight deep", LocalText.Fixed("Eight deep"), null, null, builder.Plugin.Name));
        builder.AddMenuEntry(new AppMenuEntry(NineDeep, LocalText.Fixed("Nine deep"), null, null, builder.Plugin.Name));
    }
}

/// <summary>A built-in test plugin that declares the parts of its submenus Tools and Tools ▸ Deep and adds one entry
/// under them.</summary>
[PluginEntry("test.menusubmenu", "Menu Submenu Plugin", "Submenu declarations of a plugin.")]
public sealed class MenuSubmenuPlugin : ISamplePlugin
{
    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddMenuEntry(new AppMenuEntry("Tools/Deep/Wave", LocalText.Fixed("Wave"), null, null, builder.Plugin.Name));
        builder.AddMenuSubmenu(new AppMenuSubmenu("Tools", LocalText.Fixed("Plugin tools"))
        {
            Icon = Icons.Add,
            Tooltip = LocalText.Fixed("The tools of the plugin"),
        });
        builder.AddMenuSubmenu(new AppMenuSubmenu("tools/DEEP", LocalText.Fixed("Deeper")));
    }
}

/// <summary>A built-in test plugin that declares one submenu twice (in another case); it fails to load.</summary>
[PluginEntry("test.menusubmenutwice", "Menu Submenu Twice Plugin", "A submenu declared twice.")]
public sealed class MenuSubmenuTwicePlugin : ISamplePlugin
{
    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddMenuSubmenu(new AppMenuSubmenu("Tools", LocalText.Fixed("Tools")));
        builder.AddMenuSubmenu(new AppMenuSubmenu("tools", LocalText.Fixed("Tools again")));
    }
}

/// <summary>A built-in test plugin that declares a submenu 9 levels deep; it fails to load.</summary>
[PluginEntry("test.menusubmenudeep", "Menu Submenu Deep Plugin", "A submenu below the depth bound.")]
public sealed class MenuSubmenuDeepPlugin : ISamplePlugin
{
    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddMenuSubmenu(new AppMenuSubmenu("1/2/3/4/5/6/7/8/9", LocalText.Fixed("Too deep")));
    }
}

/// <summary>A built-in test plugin that declares a submenu with an empty icon name; it fails to load.</summary>
[PluginEntry("test.menusubmenuicon", "Menu Submenu Icon Plugin", "A submenu with an empty icon name.")]
public sealed class MenuSubmenuIconPlugin : ISamplePlugin
{
    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddMenuSubmenu(new AppMenuSubmenu("Tools", LocalText.Fixed("Tools")) { Icon = string.Empty });
    }
}

/// <summary>A built-in test plugin whose entry has an empty segment: a path problem other than the depth fails its
/// load.</summary>
[PluginEntry("test.menubadpath", "Menu Bad Path Plugin", "An entry with an empty segment.")]
public sealed class MenuBadPathPlugin : ISamplePlugin
{
    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddMenuEntry(new AppMenuEntry("Tools//Wave", LocalText.Fixed("Wave"), null, null, builder.Plugin.Name));
    }
}
