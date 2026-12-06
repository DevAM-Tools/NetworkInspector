// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.TestPlugins.PluginsPage;

/// <summary>A test plugin that contributes nothing: its summary on the Plugins page is
/// <c>no contributions</c>.</summary>
/// <remarks>Sync: PluginsPageTests (the UI name).</remarks>
[PluginEntry("testplugins.pluginspage.none", "No Contributions Plugin", "Contributes nothing, so its summary says no contributions.")]
public sealed class NoContributionsPlugin : ISamplePlugin
{
    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder) => ArgumentNullException.ThrowIfNull(builder);
}

/// <summary>A test plugin with exactly one page: its summary on the Plugins page is <c>1 page</c>.</summary>
/// <remarks>Sync: PluginsPageTests (the UI name).</remarks>
[PluginEntry("testplugins.pluginspage.onepage", "One Page Plugin", "Adds one page, so its summary names one page.")]
public sealed class OnePagePlugin : ISamplePlugin
{
    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddPage<PluginsPageTestPage>(new PageDeclaration("pluginspage-one", LocalText.Fixed("One page"), Icons.Plugins, MenuPlace
            .Application,
            910, ReachableBeforeAcceptance: false, ParametersType: null, builder.Plugin.Name));
    }
}

/// <summary>A test plugin with two pages and one command: its summary on the Plugins page names two pages and one
/// command.</summary>
/// <remarks>Sync: PluginsPageTests (the UI name).</remarks>
[PluginEntry("testplugins.pluginspage.twopages", "Two Pages Plugin",
    "Adds two pages and one command, so its summary names both in the plural and the singular.")]
public sealed class TwoPagesPlugin : ISamplePlugin
{
    /// <summary><c>pluginspage.twopages.run</c>: answers done.</summary>
    public static CommandDefinition<NoParameters, Done> Run { get; } = new("pluginspage.twopages.run",
        "Answers done; the one command of the Two Pages Plugin.", CommandKind.Read);

    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddPage<PluginsPageTestPage>(new PageDeclaration("pluginspage-two-a", LocalText.Fixed("Two pages A"), Icons.Plugins,
            MenuPlace.Application, 911, ReachableBeforeAcceptance: false, ParametersType: null, builder.Plugin.Name));
        builder.AddPage<PluginsPageTestPage>(new PageDeclaration("pluginspage-two-b", LocalText.Fixed("Two pages B"), Icons.Plugins,
            MenuPlace.Application, 912, ReachableBeforeAcceptance: false, ParametersType: null, builder.Plugin.Name));
        builder.AddCommand(Run, static (_, _) => ValueTask.FromResult(CommandResult.Ok<Done>(new())));
    }
}

/// <summary>A test plugin with exactly two commands and nothing else: <c>plugins.list</c> counts one kind with 2 for
/// it.</summary>
/// <remarks>Sync: PluginContributionsTests (the plugin name and the command names).</remarks>
[PluginEntry("testplugins.pluginspage.twocommands", "Two Commands Plugin", "Adds two commands and nothing else.")]
public sealed class TwoCommandsPlugin : ISamplePlugin
{
    /// <summary><c>pluginspage.twocommands.first</c>: answers done.</summary>
    public static CommandDefinition<NoParameters, Done> First { get; } = new("pluginspage.twocommands.first",
        "Answers done; the first of the two commands of the Two Commands Plugin.", CommandKind.Read);

    /// <summary><c>pluginspage.twocommands.second</c>: answers done.</summary>
    public static CommandDefinition<NoParameters, Done> Second { get; } = new("pluginspage.twocommands.second",
        "Answers done; the second of the two commands of the Two Commands Plugin.", CommandKind.Read);

    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddCommand(First, static (_, _) => ValueTask.FromResult(CommandResult.Ok<Done>(new())));
        builder.AddCommand(Second, static (_, _) => ValueTask.FromResult(CommandResult.Ok<Done>(new())));
    }
}

/// <summary>The view of every test page of this assembly: one line that names the page.</summary>
/// <remarks>Built in C# rather than Razor: one paragraph needs no markup file.</remarks>
public sealed class PluginsPageTestPage : ComponentBase
{
    /// <summary>Renders
    /// <c>&lt;p data-test="pluginspage-test-page"&gt;A test page of the Plugins page tests&lt;/p&gt;</c>.</summary>
    /// <param name="builder">The render tree.</param>
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "p");
        builder.AddAttribute(1, "data-test", "pluginspage-test-page");
        builder.AddContent(2, "A test page of the Plugins page tests");
        builder.CloseElement();
    }
}
