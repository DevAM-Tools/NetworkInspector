// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Helpers;

/// <summary>The settings a sample application declares: the scope kind <c>counter</c> with <c>counter.step</c>, and the
/// application
/// settings <c>sample.greeting</c> (at once), <c>sample.reset</c> (after a reset), and <c>sample.restart</c> (after a
/// restart).</summary>
internal static class SampleSettings
{
    /// <summary>The owner of the sample declarations.</summary>
    internal const string Owner = "Sample Application";

    /// <summary>The setting of every counter instance.</summary>
    internal const string Step = "counter.step";

    /// <summary>The scope kind of the counter instances.</summary>
    internal static SettingScopeId CounterKind { get; } = new("counter", null);

    /// <summary>Declares the target kind, the scope kind, and the settings.</summary>
    /// <param name="builder">The builder.</param>
    internal static void Declare(CoreBuilder builder)
    {
        builder.Commands.AddTargetKind("counter", LocalText.Fixed("Counter"), Owner);
        builder.Settings.AddScopeKind("counter", Owner);
        builder.Settings.Add(CounterKind, Owner, static registrar =>
        {
            registrar.RegisterGroup("counter", "Counter", "The counter.");
            _ = registrar.RegisterSetting(Setting.I64(Step, "Step", "counter", 1, 0, 100, "How much one add adds."));
        });
        builder.Settings.Add(SettingScopeId.Application, Owner, static registrar =>
        {
            registrar.RegisterGroup("sample", "Sample", "The sample.");
            _ = registrar.RegisterSetting(Setting.String("sample.greeting", "Greeting", "sample", "Hello", "The greeting."));
            _ = registrar.RegisterSetting(Setting.String("sample.reset", "After reset", "sample", "a", "In effect after a reset.",
                SettingActivation.SessionReset));
            _ = registrar.RegisterSetting(Setting.String("sample.restart", "After restart", "sample", "a", "In effect after a restart.",
                SettingActivation.Restart));
        });
    }

    /// <summary>Composes the core with the sample declarations.</summary>
    /// <param name="folder">The settings folder.</param>
    /// <param name="overrides">The run overrides, or none.</param>
    /// <returns>The composition.</returns>
    internal static ValueTask<CoreComposition> BuildAsync(string folder, IReadOnlyList<RunOverride>? overrides =
        null) =>
        TestComposition.BuildAsync(folder, Declare, overrides: overrides);

    /// <summary>Starts a counter instance.</summary>
    /// <param name="core">The composition.</param>
    /// <param name="instance">The instance.</param>
    /// <returns>The instance id.</returns>
    internal static TargetInstanceId AddCounter(CoreComposition core, string instance)
    {
        TargetInstanceId id = new("counter", instance);
        if (!core.Targets.TryAdd(id, out string? problem))
        {
            throw new InvalidOperationException(problem);
        }

        return id;
    }

    /// <summary>The one row of a key in a scope.</summary>
    /// <param name="core">The composition.</param>
    /// <param name="scope">The scope.</param>
    /// <param name="key">The key.</param>
    /// <returns>The row.</returns>
    internal static SettingRow Row(CoreComposition core, SettingScopeId scope, string key) =>
        core.Settings.Read(new SettingsQuery(scope, Key: key)).Single();

    /// <summary>Every file below the folder with its bytes, for byte-identity checks.</summary>
    /// <param name="folder">The folder.</param>
    /// <returns>A text of path and content per file, sorted.</returns>
    internal static string FilesOf(string folder) => Directory.Exists(folder)
        ? string.Join("\n", Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
            .Select(static path => path + "=" + Convert.ToHexString(File.ReadAllBytes(path))))
        : string.Empty;
}
