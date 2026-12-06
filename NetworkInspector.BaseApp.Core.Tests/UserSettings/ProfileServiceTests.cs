// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.UserSettings;

/// <summary>The profile service: the active profile, the atomic switch, and the profile names.</summary>
[Category("Slow")] // Slow by design: every test composes the whole core over a temporary settings folder.
public sealed class ProfileServiceTests
{
    #region Helpers

    /// <summary>The Warnings of the settings source.</summary>
    /// <param name="core">The composition.</param>
    /// <returns>The warnings.</returns>
    private static MessageEntry[] _SettingsWarnings(CoreComposition core) =>
        [.. core.Messages.Read().Where(static entry => entry.Type == MessageType.Warning && entry.Source == "settings")];

    /// <summary>The folder names below the settings root.</summary>
    /// <param name="folder">The settings root.</param>
    /// <returns>The names, sorted.</returns>
    private static string[] _Folders(string folder) =>
        [.. Directory.GetDirectories(folder).Select(static path => Path.GetFileName(path)).Order(StringComparer
            .Ordinal)];

    #endregion

    #region Cards

    [Test, Property("Card", "TEST-PROFILE-ACTIVE-DAMAGED")]
    public async Task DamagedActiveFileFallsBackToDefault()
    {
        // Missing: default, no message.
        using (TempFolder missing = new())
        {
            await using CoreComposition core = await TestComposition.BuildAsync(missing.Path);
            await Assert.That(core.Profiles.Active).IsEqualTo("default");
            await Assert.That(core.Profiles.List()).IsEquivalentTo(["default"]);
            await Assert.That(_SettingsWarnings(core).Length).IsEqualTo(0);
        }

        // Empty and naming a profile that is gone: default, one Warning naming the file each.
        foreach (string content in new[] { string.Empty, "gone" })
        {
            using TempFolder folder = new();
            string file = Path.Combine(folder.Path, ProfileService.ActiveFileName);
            await File.WriteAllTextAsync(file, content);
            await using CoreComposition core = await TestComposition.BuildAsync(folder.Path);
            await Assert.That(core.Profiles.Active).IsEqualTo("default");
            await Assert.That(core.Profiles.List()).IsEquivalentTo(["default"]);
            MessageEntry[] warnings = _SettingsWarnings(core);
            await Assert.That(warnings.Length).IsEqualTo(1);
            await Assert.That(warnings[0].Text).Contains(file);
        }
    }

    [Test, Property("Card", "TEST-PROFILE-SWITCH-ATOMIC")]
    [Category("Slow")] // Slow by design: 1,000 switches, each opens a profile from disk.
    public async Task SwitchIsAtomicForReaders()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path);

        // work: light and 130 %; default keeps dark and 100 %.
        await Assert.That(core.Profiles.TryCreate("work", null, out _)).IsTrue();
        await Assert.That(core.Profiles.TrySwitch("work", out _)).IsTrue();
        _ = core.Settings.TrySetPending(SettingScopeId.Profile, BaseSettings.Theme, "light", out _);
        _ = core.Settings.TrySetPending(SettingScopeId.Profile, BaseSettings.Scale, "130 %", out _);
        _ = await core.Settings.ApplyAsync(SettingScopeId.Profile);
        await Assert.That(core.Profiles.TrySwitch("default", out _)).IsTrue();

        int switches = 0;
        core.Profiles.ProfileChanged += (_, _) => Interlocked.Increment(ref switches);
        int mixed = 0;
        using CancellationTokenSource stop = new();
        Task Reader() => Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                ReadOnlySettingsManagerView view = core.Settings.View(SettingScopeId.Profile);
                string theme = view.GetEnumSetting(BaseSettings.Theme)!.Value.Name;
                ulong scale = view.GetEnumSetting(BaseSettings.Scale)!.Value.Value;
                if ((theme == "dark" && scale != 100) || (theme == "light" && scale != 130))
                {
                    _ = Interlocked.Increment(ref mixed);
                }
            }
        });
        Task first = Reader();
        Task second = Reader();
        for (int i = 0; i < 1_000; i++)
        {
            await Assert.That(core.Profiles.TrySwitch(i % 2 == 0 ? "work" : "default", out _)).IsTrue();
        }

        await stop.CancelAsync();
        await Task.WhenAll(first, second);
        await Assert.That(mixed).IsEqualTo(0);
        await Assert.That(switches).IsEqualTo(1_000);
    }

    [Test, Property("Card", "TEST-PROFILE-NAMES")]
    public async Task HostileNamesAreRefusedWithoutFolder()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path);
        string[] before = _Folders(folder.Path);
        string[] hostile = ["con", "CON", "nul.txt", "com1", "a/b", "a\\b", "..", ".", string.Empty, "a:b", "a*b", "name.", "name "];
        foreach (string name in hostile)
        {
            await Assert.That(core.Profiles.TryCreate(name, null, out string? problem)).IsFalse();
            await Assert.That(problem).StartsWith(Invariant($"Profile name '{name}': "));
        }

        await Assert.That(_Folders(folder.Path)).IsEquivalentTo(before);
        await Assert.That(core.Profiles.TryCreate("Team 2", null, out _)).IsTrue();
        await Assert.That(Directory.Exists(
            Path.Combine(folder.Path, SettingsStorageLayout.ProfilesFolderName, "Team 2"))).IsTrue();
        await Assert.That(core.Profiles.TryRename("Team 2", "con", out string? renameProblem)).IsFalse();
        await Assert.That(renameProblem).StartsWith("Profile name 'con': ");
    }

    #endregion

    #region Code tests

    [Test]
    public async Task RequestedMissingProfileExitsTwo()
    {
        using TempFolder folder = new();
        CoreBuilder builder = new(new CoreOptions(TestComposition.Identity, StartMode.NoUi, folder.Path, "gone", [], null))
        {
            ApplicationInventory = TestInventory.Stream,
        };
        CoreStartResult start = await builder.BuildAsync(CancellationToken.None);
        await Assert.That(start.Composition).IsNull();
        await Assert.That(start.ExitCode).IsEqualTo(2);
        await Assert.That(start.Problem).IsEqualTo("Profile 'gone' does not exist; create it with profiles.create or start without --profile.");
    }

    [Test]
    public async Task SwitchToActiveRaisesNothing()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path);
        int switches = 0;
        core.Profiles.ProfileChanged += (_, _) => Interlocked.Increment(ref switches);
        await Assert.That(core.Profiles.TrySwitch("default", out _)).IsTrue();
        await Assert.That(switches).IsEqualTo(0);
        await Assert.That(core.Profiles.TrySwitch("gone", out string? problem)).IsFalse();
        await Assert.That(problem).IsEqualTo("Profile 'gone' does not exist.");
    }

    [Test]
    public async Task RenameActiveRefused()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path);
        await Assert.That(core.Profiles.TryRename("default", "main", out string? problem)).IsFalse();
        await Assert.That(problem).IsEqualTo("Profile 'default' is active; switch to another profile first.");
    }

    [Test]
    public async Task CreateCopiesFrom()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path);
        _ = core.Settings.TrySetPending(SettingScopeId.Profile, BaseSettings.Theme, "light", out _);
        _ = await core.Settings.ApplyAsync(SettingScopeId.Profile);
        await Assert.That(core.Profiles.TryCreate("work", "default", out _)).IsTrue();
        List<ProfileChangedEventArgs> changes = [];
        core.Profiles.ProfileChanged += (_, args) => changes.Add(args);
        await Assert.That(core.Profiles.TrySwitch("work", out _)).IsTrue();
        await Assert.That(SampleSettings.Row(core, SettingScopeId.Profile, BaseSettings.Theme).ValueText).IsEqualTo("light");
        await Assert.That(changes.Single().OldName).IsEqualTo("default");
        await Assert.That(changes.Single().NewName).IsEqualTo("work");
    }

    [Test]
    public async Task ActiveFileHasNoByteOrderMarkAndAMarkIsRead()
    {
        // A fresh folder gets the file with the bare name.
        using (TempFolder fresh = new())
        {
            await using CoreComposition core = await TestComposition.BuildAsync(fresh.Path);
            await Assert.That(await File.ReadAllBytesAsync(Path.Combine(fresh.Path, ProfileService.ActiveFileName)))
                .IsEquivalentTo("default"u8.ToArray());
        }

        // A file saved with a mark (a text editor) names the profile without a Warning.
        using TempFolder marked = new();
        await File.WriteAllTextAsync(Path.Combine(marked.Path, ProfileService.ActiveFileName), "default", Encoding.UTF8);
        await using CoreComposition reopened = await TestComposition.BuildAsync(marked.Path);
        await Assert.That(reopened.Profiles.Active).IsEqualTo("default");
        await Assert.That(_SettingsWarnings(reopened).Length).IsEqualTo(0);
    }

    [Test]
    public async Task ActiveFileRewrittenAfterFallback()
    {
        using TempFolder folder = new();
        string file = Path.Combine(folder.Path, ProfileService.ActiveFileName);
        await File.WriteAllTextAsync(file, "gone");
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path);
        await Assert.That(await File.ReadAllTextAsync(file)).IsEqualTo("default");
    }

    [Test]
    public async Task SwitchDiscardsPendingAndNamesTheKeys()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path);
        await Assert.That(core.Profiles.TryCreate("work", null, out _)).IsTrue();
        _ = core.Settings.TrySetPending(SettingScopeId.Profile, BaseSettings.Scale, "120 %", out _);
        List<ProfileChangedEventArgs> changes = [];
        core.Profiles.ProfileChanged += (_, args) => changes.Add(args);
        await Assert.That(core.Profiles.TrySwitch("work", out _)).IsTrue();
        await Assert.That(changes.Single().DiscardedPendingKeys).IsEquivalentTo([BaseSettings.Scale]);
        await Assert.That(SampleSettings.Row(core, SettingScopeId.Profile, BaseSettings.Scale).PendingText).IsNull();
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(folder.Path, ProfileService.ActiveFileName)))
            .IsEqualTo("work");
    }

    #endregion
}
