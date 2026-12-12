// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Settings.Tests;

/// <summary>Tests for <see cref="SettingType.Path"/> and <see cref="SettingType.PathArray"/> declarations,
/// validation rules, codecs, and persisted loading.</summary>
/// <remarks>Host effect: Contained (uses <see cref="TestRunTemp"/> for persisted load tests).</remarks>
public sealed class PathSettingTests
{
    private static string _Full(params string[] segments) =>
        OperatingSystem.IsWindows()
            ? @"C:\" + string.Join('\\', segments)
            : "/" + string.Join('/', segments);

    [Test, Property("Card", "TEST-SETTINGS-PATH-TYPES")]
    [Property("Card", "TEST-SETTING-PATH-DECLARE")]
    public async Task DeclarationsReadBackMetadataAndRefuseBrokenDeclarations()
    {
        Setting single = Setting.Path("app.config", "Config", "app", string.Empty, SettingPathKind.ExistingFile,
            ["*.json", "*.yaml"], allowRelative: true, description: "Config file");
        Setting list = Setting.PathArray("app.folders", "Folders", "app", [_Full("work")], SettingPathKind.Folder);
        Setting plain = Setting.String("app.plain", "Plain", "app", "x");

        await Assert.That(single.Type).IsEqualTo(SettingType.Path);
        await Assert.That(single.PathKind).IsEqualTo(SettingPathKind.ExistingFile);
        await Assert.That(single.PathFilters).IsEquivalentTo(["*.json", "*.yaml"], CollectionOrdering.Matching);
        await Assert.That(single.AllowsRelativePath).IsTrue();
        await Assert.That(single.AsReadOnlyView().PathKind).IsEqualTo(SettingPathKind.ExistingFile);
        await Assert.That(single.AsReadOnlyView().PathFilters).IsEquivalentTo(["*.json", "*.yaml"], CollectionOrdering.Matching);
        await Assert.That(single.AsReadOnlyView().AllowsRelativePath).IsTrue();

        // PathFilters must not expose a mutable backing array on either Setting or ReadOnlySettingView.
        await Assert.That(single.PathFilters is string[]).IsFalse();
        await Assert.That(single.AsReadOnlyView().PathFilters is string[]).IsFalse();
        await Assert.That(() => ((IList<string>)single.PathFilters)[0] = "*.bad").Throws<NotSupportedException>();
        await Assert.That(() => ((IList<string>)single.AsReadOnlyView().PathFilters)[0] = "*.bad")
            .Throws<NotSupportedException>();

        await Assert.That(list.Type).IsEqualTo(SettingType.PathArray);
        await Assert.That(list.PathKind).IsEqualTo(SettingPathKind.Folder);
        await Assert.That(list.PathFilters).IsEmpty();
        await Assert.That(list.AllowsRelativePath).IsFalse();

        await Assert.That(plain.PathKind).IsNull();
        await Assert.That(plain.PathFilters).IsEmpty();
        await Assert.That(plain.AllowsRelativePath).IsFalse();

        // PathArray must not expose an allowRelative parameter.
        System.Reflection.MethodInfo pathArrayFactory = typeof(Setting).GetMethod(nameof(Setting.PathArray))!;
        await Assert.That(pathArrayFactory.GetParameters().Any(static p =>
            p.Name?.Contains("relative", StringComparison.OrdinalIgnoreCase) == true)).IsFalse();

        // Six broken declarations.
        await Assert.That(() => Setting.Path("app.a", "A", "app", "", (SettingPathKind)99))
            .Throws<ArgumentException>().WithMessageContaining("app.a");
        await Assert.That(() => Setting.Path("app.b", "B", "app", "", SettingPathKind.Folder, ["*.json"]))
            .Throws<ArgumentException>().WithMessageContaining("app.b");
        await Assert.That(() => Setting.Path("app.c", "C", "app", "", SettingPathKind.ExistingFile, ["json"]))
            .Throws<ArgumentException>().WithMessageContaining("app.c");
        await Assert.That(() => Setting.Path("app.d", "D", "app", "", SettingPathKind.ExistingFile, ["*.json", "*.JSON"]))
            .Throws<ArgumentException>().WithMessageContaining("app.d");
        await Assert.That(() => Setting.Path("app.e", "E", "app", "bad\npath", SettingPathKind.ExistingFile, allowRelative: true))
            .Throws<ArgumentException>().WithMessageContaining("app.e");
        await Assert.That(() => Setting.Path("app.f", "F", "app", "relative.json", SettingPathKind.ExistingFile))
            .Throws<ArgumentException>().WithMessageContaining("app.f");
        await Assert.That(() => Setting.PathArray("app.g", "G", "app", [_Full("a"), _Full("a") + Path.DirectorySeparatorChar],
            SettingPathKind.Folder))
            .Throws<ArgumentException>().WithMessageContaining("app.g");
    }

    [Test, Property("Card", "TEST-SETTINGS-PATH-TYPES-STORED")]
    public async Task TextEraFilesLoadUnchangedAndCommaPathsRoundTrip()
    {
        DirectoryInfo dir = TestRunTemp.CreateFolder("path-compat-");
        string commaFile = _Full("dir, one", "in.json");
        string commaFolder = _Full("folder, two");
        File.WriteAllText(Path.Combine(dir.FullName, "app.json"),
            JsonSerializer.Serialize(new Dictionary<string, object>
            {
                ["app.file"] = commaFile,
                ["app.folders"] = new[] { commaFolder },
            }));

        using SettingsManager manager = new(dir.FullName, SettingsStorageLayout.Create("test", ".lock", ".owned"));
        Setting file = Setting.Path("app.file", "File", "app", "", SettingPathKind.ExistingFile, ["*.json"]);
        Setting folders = Setting.PathArray("app.folders", "Folders", "app", [], SettingPathKind.Folder);
        manager.RegisterSetting(file);
        manager.RegisterSetting(folders);

        IReadOnlyList<SettingsLoadWarning> warnings = manager.Load();

        await Assert.That(warnings).IsEmpty();
        await Assert.That(manager.GetStringSetting("app.file")).IsEqualTo(commaFile);
        await Assert.That(manager.GetStringArraySetting("app.folders"))
            .IsEquivalentTo([commaFolder], CollectionOrdering.Matching);

        string formatted = SettingValueText.Format(folders, folders.Value);
        await Assert.That(SettingValueText.TryParse(folders, formatted, out SettingValue reparsed,
            out SettingProblem? problem)).IsTrue();
        await Assert.That(problem).IsNull();
        await Assert.That(reparsed.TryGetAsStringArray(out string[] items)).IsTrue();
        await Assert.That(items).IsEquivalentTo([commaFolder], CollectionOrdering.Matching);
    }

    [Test, Property("Card", "TEST-SETTINGS-PATH-VALUES")]
    [Property("Card", "TEST-SETTING-PATH-VALID")]
    public async Task ValueRulesEnforceControlCharsQualificationAndLexicalDuplicates()
    {
        Setting abs = Setting.Path("app.abs", "Abs", "app", "", SettingPathKind.ExistingFile);
        Setting rel = Setting.Path("app.rel", "Rel", "app", "", SettingPathKind.ExistingFile, allowRelative: true);
        Setting list = Setting.PathArray("app.list", "List", "app", [], SettingPathKind.Folder);

        // Empty and missing paths pass.
        await Assert.That(abs.TryValidate(SettingValue.String(""), out _)).IsTrue();
        await Assert.That(abs.TryValidate(SettingValue.String(_Full("does", "not", "exist.json")), out _)).IsTrue();
        await Assert.That(rel.TryValidate(SettingValue.String("sub/config.json"), out _)).IsTrue();

        // Control characters refused everywhere.
        await Assert.That(rel.TryValidate(SettingValue.String("sub/\tconfig.json"), out SettingProblem? ctrlProblem))
            .IsFalse();
        await Assert.That(ctrlProblem!.Kind).IsEqualTo(SettingProblemKind.InvalidPath);
        await Assert.That(ctrlProblem.ToString()).Contains("app.rel");
        await Assert.That(ctrlProblem.Message).Contains("control character");

        // Relative path refused on absolute single path and path list.
        await Assert.That(abs.TryValidate(SettingValue.String("sub/config.json"), out SettingProblem? relProblem))
            .IsFalse();
        await Assert.That(relProblem!.Kind).IsEqualTo(SettingProblemKind.InvalidPath);
        await Assert.That(relProblem.Message).Contains("fully qualified");

        // Lexical duplicates refused on path list.
        string first = _Full("alpha", "beta");
        string second = OperatingSystem.IsWindows()
            ? @"c:/alpha/./gamma/../beta/"
            : "/alpha/./gamma/../beta/";
        await Assert.That(list.TryValidate(SettingValue.StringArray([first, second]), out SettingProblem? dupProblem))
            .IsFalse();
        await Assert.That(dupProblem!.Kind).IsEqualTo(SettingProblemKind.InvalidPath);
        await Assert.That(dupProblem.Message).Contains("element 2");
        await Assert.That(dupProblem.Message).Contains("same path as element 1");

        // Windows qualification rules (including bare \\ and \\server).
        await Assert.That(PathRules.IsFullyQualified(@"C:\work\a.json", windows: true)).IsTrue();
        await Assert.That(PathRules.IsFullyQualified(@"C:/work/a.json", windows: true)).IsTrue();
        await Assert.That(PathRules.IsFullyQualified(@"\\server\share\a.json", windows: true)).IsTrue();
        await Assert.That(PathRules.IsFullyQualified(@"\\?\C:\work\a.json", windows: true)).IsTrue();
        await Assert.That(PathRules.IsFullyQualified(@"\\?\UNC\server\share\a.json", windows: true)).IsTrue();
        await Assert.That(PathRules.IsFullyQualified(@"\\", windows: true)).IsFalse();
        await Assert.That(PathRules.IsFullyQualified(@"\\server", windows: true)).IsFalse();
        await Assert.That(PathRules.IsFullyQualified(@"C:relative", windows: true)).IsFalse();
        await Assert.That(PathRules.IsFullyQualified(@"/work/a.json", windows: false)).IsTrue();
        await Assert.That(PathRules.IsFullyQualified(@"work/a.json", windows: false)).IsFalse();
    }

    [Test, Property("Card", "TEST-SETTINGS-PATH-VALUES-STORED")]
    public async Task BrokenStoredPathsLoadAsDefaultWithOneWarningEach()
    {
        DirectoryInfo dir = TestRunTemp.CreateFolder("path-broken-");
        File.WriteAllText(Path.Combine(dir.FullName, "app.json"),
            JsonSerializer.Serialize(new Dictionary<string, object>
            {
                ["app.ctrl"] = _Full("bad\nfile.json"),
                ["app.rel"] = "relative/file.json",
                ["app.dup"] = new[] { _Full("x"), _Full("x") + Path.DirectorySeparatorChar },
            }));

        using SettingsManager manager = new(dir.FullName, SettingsStorageLayout.Create("test", ".lock", ".owned"));
        manager.RegisterSetting(Setting.Path("app.ctrl", "Ctrl", "app", "", SettingPathKind.ExistingFile));
        manager.RegisterSetting(Setting.Path("app.rel", "Rel", "app", "", SettingPathKind.ExistingFile));
        manager.RegisterSetting(Setting.PathArray("app.dup", "Dup", "app", [], SettingPathKind.Folder));

        IReadOnlyList<SettingsLoadWarning> warnings = manager.Load();

        await Assert.That(warnings.Count).IsEqualTo(3);
        await Assert.That(manager.GetStringSetting("app.ctrl")).IsEqualTo(string.Empty);
        await Assert.That(manager.GetStringSetting("app.rel")).IsEqualTo(string.Empty);
        await Assert.That(manager.GetStringArraySetting("app.dup")).IsEmpty();
    }
}
