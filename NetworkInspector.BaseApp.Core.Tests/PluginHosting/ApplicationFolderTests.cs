// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.PluginHosting;

/// <summary>The folder rule of <see cref="PluginKindRegistry.AddApplicationFolder"/>: relative, inside the base
/// directory, once.</summary>
internal sealed class ApplicationFolderRuleTests
{
    /// <summary>A registry of a fresh builder.</summary>
    /// <returns>The registry.</returns>
    private static PluginKindRegistry _Registry() =>
        new CoreBuilder(new CoreOptions(TestComposition.Identity, StartMode.NoUi, null, null, [], null)).PluginKinds;

    [Test]
    public async Task RelativeFolderIsStoredAsFullPathInsideTheBaseDirectory()
    {
        PluginKindRegistry registry = _Registry();

        registry.AddApplicationFolder("plugins/sample");
        registry.AddApplicationFolder("other\\");

        string root = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
        await Assert.That(registry.ApplicationFolders).IsEquivalentTo([Path.Combine(root, "plugins", "sample"), Path.Combine(root,
            "other")],
            CollectionOrdering.Matching);
    }

    [Test]
    [Arguments("")]
    [Arguments("   ")]
    public async Task EmptyFolderIsRefused(string folder)
    {
        PluginKindRegistry registry = _Registry();

        ArgumentException? refused = await Assert.That(() => registry.AddApplicationFolder(folder))
            .Throws<ArgumentException>();

        await Assert.That(refused!.Message).StartsWith("The application plugin folder is empty;");
        await Assert.That(registry.ApplicationFolders.Count).IsEqualTo(0);
    }

    [Test]
    public async Task NullFolderIsRefused()
    {
        PluginKindRegistry registry = _Registry();

        await Assert.That(() => registry.AddApplicationFolder(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task RootedFolderIsRefused()
    {
        PluginKindRegistry registry = _Registry();
        string rooted = Path.Combine(AppContext.BaseDirectory, "plugins");

        ArgumentException? refused = await Assert.That(() => registry.AddApplicationFolder(rooted))
            .Throws<ArgumentException>();

        await Assert.That(refused!.Message).Contains("is rooted");
    }

    [Test]
    [Arguments("..")]
    [Arguments("../plugins")]
    [Arguments("plugins/../../outside")]
    [Arguments("plugins\\..\\sample")]
    public async Task DotDotSegmentIsRefused(string folder)
    {
        PluginKindRegistry registry = _Registry();

        ArgumentException? refused = await Assert.That(() => registry.AddApplicationFolder(folder))
            .Throws<ArgumentException>();

        await Assert.That(refused!.Message).Contains("has a '..' segment");
    }

    [Test]
    [Arguments(".")]
    [Arguments("./")]
    public async Task TheBaseDirectoryItselfIsRefused(string folder)
    {
        PluginKindRegistry registry = _Registry();

        ArgumentException? refused = await Assert.That(() => registry.AddApplicationFolder(folder))
            .Throws<ArgumentException>();

        await Assert.That(refused!.Message).Contains("is not inside the application's folder");
    }

    [Test]
    public async Task SameFolderTwiceIsRefused()
    {
        PluginKindRegistry registry = _Registry();
        registry.AddApplicationFolder("plugins/sample");

        ArgumentException? refused = await Assert.That(() => registry.AddApplicationFolder("plugins\\sample\\"))
            .Throws<ArgumentException>();

        await Assert.That(refused!.Message).IsEqualTo("The application plugin folder 'plugins\\sample\\' is added already. (Parameter 'relativeFolder')");
        await Assert.That(registry.ApplicationFolders.Count).IsEqualTo(1);
    }

    [Test]
    public async Task ResolveRefusesASiblingThatSharesThePrefix()
    {
        string root = Path.Combine(AppContext.BaseDirectory, "app");

        bool inside = PluginKindRegistry.TryResolveApplicationFolder(root, "plugins", out string? full, out string? noProblem);
        bool dot = PluginKindRegistry.TryResolveApplicationFolder(root, ".", out string? none, out string? problem);

        await Assert.That(inside).IsTrue();
        await Assert.That(full).IsEqualTo(Path.Combine(root, "plugins"));
        await Assert.That(noProblem).IsNull();
        await Assert.That(dot).IsFalse();
        await Assert.That(none).IsNull();
        await Assert.That(problem).IsEqualTo(Invariant($"The application plugin folder '.' is not inside the application's folder {root}."));
    }
}

/// <summary>Application plugin folders in the composition: read before <c>plugins.paths</c>, and each row carries its
/// origin.</summary>
/// <remarks>The application folders are created below this test assembly's folder (an application folder must lie
/// inside the base
/// directory) and removed at the end; the build output is the one place a test may leave a file when a removal
/// fails.</remarks>
[Category(
    "Slow")] // Slow by design: every test composes the whole core with a settings folder, a log file, and a plugin scan.
internal sealed class ApplicationFolderCompositionTests
{
    /// <summary>Numbers the application folders of this process.</summary>
    private static int _Next;

    /// <summary>A new application folder name below the base directory, unique in this process and among
    /// processes.</summary>
    /// <returns>The relative folder.</returns>
    private static string _NewRelativeFolder() =>
        Invariant($"app-folders/{Environment.ProcessId}-{Interlocked.Increment(ref _Next)}");

    /// <summary>Removes an application folder; a file still held stays in the build output.</summary>
    /// <param name="relative">The relative folder.</param>
    private static void _Remove(string relative)
    {
        try
        {
            Directory.Delete(Path.Combine(AppContext.BaseDirectory, relative), recursive: true);
        }
        catch (IOException)
        {
            // A file still held: it stays in the build output, which the next build or clean replaces.
        }
    }

    [Test]
    public async Task RowsCarryBuiltInApplicationAndSettingOrigins()
    {
        string relative = _NewRelativeFolder();
        string application = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, relative));
        _ = Directory.CreateDirectory(application);
        string source = typeof(PathsPlugin).Assembly.Location;
        string shipped = Path.Combine(application, "P.dll");
        File.Copy(source, shipped);
        using TempFolder paths = new();
        string configured = Path.Combine(paths.Path, "Q.dll");
        File.Copy(source, configured);
        using TempFolder settings = new();
        try
        {
            // plugins.paths names the shipped file too: it is inspected once and keeps the origin of its first path.
            await using CoreComposition core = await TestComposition.BuildAsync(settings.Path, builder =>
                {
                    TestComposition.WithTestKind(builder, static kinds => kinds.AddBuiltIn<ThrowingCommandPlugin>());
                    builder.PluginKinds.AddApplicationFolder(relative);
                },
                overrides: [new RunOverride("plugins.paths", JsonSerializer.Serialize(new[] { configured, shipped }))]);

            IReadOnlyList<PluginRow> rows = core.Plugins.Rows();
            PluginOrigin builtIn = rows.Single(static row => row.Name == "Test.ThrowingCommand" && row.State == PluginState.Waiting).Origin;
            PluginOrigin[] fromShipped = [.. rows.Where(row => string.Equals(row.Path, shipped, StringComparison
                .OrdinalIgnoreCase))
                .Select(static row => row.Origin).Distinct()];
            PluginOrigin[] fromConfigured = [.. rows.Where(row => string.Equals(row.Path, configured, StringComparison
                .OrdinalIgnoreCase))
                .Select(static row => row.Origin).Distinct()];

            await Assert.That(builtIn).IsEqualTo(PluginOrigin.BuiltIn);
            await Assert.That(fromShipped).IsEquivalentTo([PluginOrigin.Application]);
            await Assert.That(fromConfigured).IsEquivalentTo([PluginOrigin.Setting]);
            await Assert.That(core.Plugins.Scan.Summary.CandidateFiles).IsEqualTo(2);
        }
        finally
        {
            _Remove(relative);
        }
    }

    [Test]
    public async Task MissingApplicationFolderIsAFailedApplicationRow()
    {
        string relative = _NewRelativeFolder();
        string missing = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, relative));
        using TempFolder settings = new();

        await using CoreComposition core = await TestComposition.BuildAsync(settings.Path, builder =>
        {
            TestComposition.WithTestKindOnly(builder);
            builder.PluginKinds.AddApplicationFolder(relative);
        });

        PluginRow row = core.Plugins.Rows().Single();
        await Assert.That(row.State).IsEqualTo(PluginState.Failed);
        await Assert.That(row.Reason).IsEqualTo("Configured plugin path not found.");
        await Assert.That(row.Path).IsEqualTo(missing);
        await Assert.That(row.Origin).IsEqualTo(PluginOrigin.Application);
    }

    [Test]
    public async Task MissingSettingPathIsASettingRow()
    {
        using TempFolder settings = new();
        string missing = Path.Combine(settings.Path, "no-plugins-here");

        await using CoreComposition core = await TestComposition.BuildAsync(settings.Path, builder =>
            {
                TestComposition.WithTestKindOnly(builder);
                builder.PluginKinds.AddApplicationFolder(_NewRelativeFolder() + "-unused");
            },
            overrides: [new RunOverride("plugins.paths", JsonSerializer.Serialize(new[] { missing }))]);

        PluginRow row = core.Plugins.Rows().Single(row => row.Path == missing);
        await Assert.That(row.Origin).IsEqualTo(PluginOrigin.Setting);
    }

    [Test]
    public async Task NonPluginFileNamedBySettingInsideAnApplicationFolderIsASettingRow()
    {
        // A file without plugin entries gets a row only because plugins.paths names it directly: that row belongs to
        // the setting.
        string relative = _NewRelativeFolder();
        string application = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, relative));
        _ = Directory.CreateDirectory(application);
        string plain = Path.Combine(application, "Plain.dll");
        File.Copy(typeof(NetworkInspector.Limits.Limit).Assembly.Location, plain);
        using TempFolder settings = new();
        try
        {
            await using CoreComposition core = await TestComposition.BuildAsync(settings.Path, builder =>
                {
                    TestComposition.WithTestKindOnly(builder);
                    builder.PluginKinds.AddApplicationFolder(relative);
                },
                overrides: [new RunOverride("plugins.paths", JsonSerializer.Serialize(new[] { plain }))]);

            PluginRow row = core.Plugins.Rows().Single();
            await Assert.That(row.Reason).IsEqualTo("not a plugin assembly");
            await Assert.That(row.Origin).IsEqualTo(PluginOrigin.Setting);
        }
        finally
        {
            _Remove(relative);
        }
    }

    [Test]
    public async Task OriginIsInPluginsListAndSurvivesTheLoad()
    {
        using TempFolder settings = new();
        await using CoreComposition core = await TestComposition.BuildAsync(settings.Path,
            static builder => TestComposition.WithTestKind(builder, static kinds => kinds
                .AddBuiltIn<ThrowingCommandPlugin>()));

        await TestComposition.AcceptAndLoadAsync(core);

        JsonCommandAnswer list = await core.Commands.Run("plugins.list");
        await Assert.That(core.Plugins.Rows().Single().Origin).IsEqualTo(PluginOrigin.BuiltIn);
        await Assert.That(list.ResultJson).Contains("\"origin\":\"builtIn\"");
    }

    [Test]
    public async Task ApplicationFolderAfterTheBuildIsRefused()
    {
        using TempFolder settings = new();
        PluginKindRegistry? registry = null;
        await using CoreComposition core = await TestComposition.BuildAsync(settings.Path, builder =>
        {
            TestComposition.WithTestKindOnly(builder);
            registry = builder.PluginKinds;
        });

        await Assert.That(() => registry!.AddApplicationFolder("late")).Throws<InvalidOperationException>();
    }
}
