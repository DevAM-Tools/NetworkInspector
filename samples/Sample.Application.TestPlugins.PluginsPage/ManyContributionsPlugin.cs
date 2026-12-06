// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.TestPlugins.PluginsPage;

/// <summary>A test plugin with many contributions: 500 commands and 50 settings groups of one setting each. One command
/// has the
/// longest name a command may have, 128 characters without a space; one has a description of exactly 300 characters.
/// The Plugins
/// page must show its details fast, every group with its count, and the long texts complete and wrapped.</summary>
/// <remarks>Every command answers done and is never run by a test; every setting is a flag that changes nothing. Sync:
/// PluginsPageTests (the UI name, the counts, <see cref="LongName"/>, and <see cref="LongDescription"/>).</remarks>
[PluginEntry("testplugins.pluginspage.many", "Many Contributions Plugin", "Adds 500 commands and 50 settings groups.")]
public sealed class ManyContributionsPlugin : ISamplePlugin
{
    /// <summary>How many commands the plugin adds, the long one included.</summary>
    public const int Commands = 500;

    /// <summary>How many settings groups the plugin adds.</summary>
    public const int Groups = 50;

    /// <summary>The name of the command with the longest name a command may have: 128 characters, no space.</summary>
    public static readonly string LongName = "pluginspage.many.l" + new string('o', 110);

    /// <summary>The description of the first command: exactly 300 characters, so the details show it on several
    /// lines.</summary>
    public static readonly string LongDescription = _Fill("Answers done; the first command of the Many Contributions Plugin, whose description is long on purpose "
        + "so the details of the plugin must show it complete and wrapped over several lines rather than cut at the end of one line. ", 300);

    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        // The commands: the first with the long description, the last with the long name, the rest numbered.
        for (int index = 0; index < Commands; index++)
        {
            string name = index == Commands - 1
                ? LongName
                : "pluginspage.many.c" + index.ToString("D3", System.Globalization.CultureInfo.InvariantCulture);
            string description = index == 0
                ? LongDescription
                : "Answers done; one of the many commands of the Many Contributions Plugin.";
            builder.AddCommand(new CommandDefinition<NoParameters, Done>(name, description, CommandKind.Read),
                static (_, _) => ValueTask.FromResult(CommandResult.Ok<Done>(new())));
        }

        // The settings groups, each with one flag, so each records as one settings group.
        builder.AddSettings(SettingScopeId.Application, static registrar =>
        {
            for (int group = 0; group < Groups; group++)
            {
                string id = "pluginspage.many.g" + group.ToString("D2", System.Globalization.CultureInfo.InvariantCulture);
                registrar.RegisterGroup(id, "Many group " + group.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    "A settings group of the Many Contributions Plugin.");
                _ = registrar.RegisterSetting(Setting.Bool(id + ".flag", "Many flag", id, false, "A flag of the Many Contributions Plugin that changes nothing."));
            }
        });
    }

    /// <summary>A text of exactly <paramref name="length"/> characters: <paramref name="sentence"/> repeated and
    /// cut.</summary>
    /// <param name="sentence">The text to repeat; not empty.</param>
    /// <param name="length">The length.</param>
    /// <returns>The text.</returns>
    private static string _Fill(string sentence, int length)
    {
        System.Text.StringBuilder text = new(length + sentence.Length);
        while (text.Length < length)
        {
            _ = text.Append(sentence);
        }

        return text.ToString(0, length);
    }
}
