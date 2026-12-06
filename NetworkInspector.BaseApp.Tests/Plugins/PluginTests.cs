// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Plugins;

/// <summary>The test-plugin assembly loaded into a context named like a plugin's, once per test run.</summary>
/// <remarks>Thread-safe: one lazy initialization.</remarks>
internal static class LoadedTestPlugin
{
    /// <summary>The loaded <c>CrashSite.ThrowNow</c>.</summary>
    private static readonly Lazy<Action> _ThrowNow = new(static () =>
    {
        AssemblyLoadContext context = new("Plugin:Sample.Application.TestPlugins");
        Assembly assembly = context.LoadFromAssemblyPath(Path.Combine(TestPluginFolders.Of("AgentTestPlugin"), "Sample.Application.TestPlugins.dll"));
        return assembly.GetType("Sample.Application.TestPlugins.CrashSite", throwOnError: true)!.GetMethod("ThrowNow")!.CreateDelegate<Action>();
    });

    /// <summary>The exception <c>CrashSite.ThrowNow</c> throws, caught with its stack.</summary>
    /// <returns>The exception.</returns>
    public static Exception Thrown()
    {
        try
        {
            _ThrowNow.Value();
        }
        catch (InvalidOperationException exception)
        {
            return exception;
        }

        throw new InvalidOperationException("CrashSite.ThrowNow did not throw.");
    }
}

/// <summary>Finding the plugin whose code is on a failing stack.</summary>
public sealed class PluginAttributionTests
{
    /// <summary>A name lookup that knows every plugin context.</summary>
    private static readonly Func<AssemblyLoadContext, string?> _Named = static _ => "Agent test plugin (testplugins.agent)";

    /// <summary>A name lookup that knows none.</summary>
    private static readonly Func<AssemblyLoadContext, string?> _Unnamed = static _ => null;

    /// <summary>An exception thrown by the test itself.</summary>
    /// <returns>The exception.</returns>
    private static InvalidOperationException _OwnThrown()
    {
        try
        {
            throw new InvalidOperationException("own");
        }
        catch (InvalidOperationException exception)
        {
            return exception;
        }
    }

    [Test]
    public async Task PluginFrameIsNamedOrFallsBackToTheAssembly()
    {
        Exception crash = LoadedTestPlugin.Thrown();

        await Assert.That(PluginAttribution.TryFind(crash, _Named, out string? named)).IsTrue();
        await Assert.That(named).IsEqualTo("Agent test plugin (testplugins.agent)");
        await Assert.That(PluginAttribution.TryFind(crash, _Unnamed, out string? unnamed)).IsTrue();
        await Assert.That(unnamed).IsEqualTo("Sample.Application.TestPlugins");
    }

    [Test]
    public async Task WrappedExceptionsAreSearched()
    {
        Exception crash = LoadedTestPlugin.Thrown();

        await Assert.That(PluginAttribution.TryFind(new InvalidOperationException("outer", crash), _Named, out _)).IsTrue();
        await Assert.That(PluginAttribution.TryFind(new AggregateException(_OwnThrown(), crash), _Named, out _))
            .IsTrue();
    }

    [Test]
    public async Task OtherExceptionsFindNothing()
    {
        await Assert.That(PluginAttribution.TryFind(_OwnThrown(), _Named, out _)).IsFalse();
        await Assert.That(PluginAttribution.TryFind(new InvalidOperationException("never thrown"), _Named, out _)).IsFalse();
        await Assert.That(PluginAttribution.TryFind(null, _Named, out _)).IsFalse();
    }

    [Test]
    public async Task DeepChainStopsAtTheDepthBound()
    {
        Exception chain = LoadedTestPlugin.Thrown();
        for (int depth = 0; depth < 20; depth++)
        {
            chain = new InvalidOperationException("wrap", chain);
        }

        await Assert.That(PluginAttribution.TryFind(chain, _Named, out _)).IsFalse();
    }
}

/// <summary>The last report of a process that ends by an unhandled exception.</summary>
public sealed class UnhandledExceptionReporterTests
{
    /// <summary>A name lookup that knows every plugin context.</summary>
    private static readonly Func<AssemblyLoadContext, string?> _Named = static _ => "Agent test plugin (testplugins.agent)";

    /// <summary>A log file in a folder.</summary>
    /// <param name="folder">The folder.</param>
    /// <returns>The log file.</returns>
    private static LogFile _Open(string folder)
    {
        if (!LogFile.TryOpen(folder, "Test", new LimitWriter(BaseAppLimits.LogFileSize).Limit, new LimitWriter(BaseAppLimits
            .LogFiles).Limit,
            TimeProvider.System, out LogFile? log, out string? problem))
        {
            throw new InvalidOperationException(problem);
        }

        return log;
    }

    [Test]
    public async Task PluginCrashIsOneLineOnErrorAndInTheFile()
    {
        using TempFolder temp = new();
        await using LogFile log = _Open(temp.Path);
        using StringWriter error = new();
        using UnhandledExceptionReporter reporter = new(error, log, TimeProvider.System, _Named);

        reporter.Report(LoadedTestPlugin.Thrown());

        string[] lines = error.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions
            .TrimEntries);
        string[] fileLines = [.. InProcessSample.LogLines(temp.Path)];
        await Assert.That(lines.Length).IsEqualTo(1);
        await Assert.That(lines[0]).StartsWith(
            "Unhandled exception, the application ends now: System.InvalidOperationException: Crash on a thread the plugin created");
        await Assert.That(lines[0]).Contains("Agent test plugin (testplugins.agent)");
        await Assert.That(fileLines.Length).IsEqualTo(1);
        await Assert.That(fileLines[0]).Contains(" Error Process").And.Contains(lines[0]);
    }

    [Test]
    public async Task ControlCharactersAreReplacedAndLongTextsShortened()
    {
        using StringWriter error = new();
        using UnhandledExceptionReporter reporter = new(error, null, TimeProvider.System, _Named);

        reporter.Report(new InvalidOperationException("red \u001b[31m and\nbreak"));
        reporter.Report(new InvalidOperationException(new string('x', 5_000)));

        string[] lines = error.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        await Assert.That(lines.Length).IsEqualTo(2);
        await Assert.That(lines[0]).Contains("red ?[31m and?break").And.DoesNotContain("\u001b");
        await Assert.That(lines[1]).Contains("more characters)");
        await Assert.That(lines[1].Length).IsLessThan(2_200);
    }

    [Test]
    public async Task NonExceptionObjectHasItsSentence()
    {
        using StringWriter error = new();
        using UnhandledExceptionReporter reporter = new(error, null, TimeProvider.System, _Named);

        reporter.Report("not an exception");

        await Assert.That(error.ToString().Trim()).IsEqualTo("Unhandled non-exception object of type String, the application ends now.");
    }

    [Test]
    public async Task FailingChannelsNeverThrow()
    {
        using TempFolder temp = new();
        await using LogFile log = _Open(temp.Path);
        log.Enabled = false;
        using ThrowingWriter error = new();
        using UnhandledExceptionReporter reporter = new(error, log, TimeProvider.System, _Named);

        reporter.Report(LoadedTestPlugin.Thrown());
        reporter.Report(null);

        await Assert.That(InProcessSample.LogLines(temp.Path).Count).IsEqualTo(0);
    }
}

/// <summary>The two guarded-calls test plugins scan as two waiting rows without loading.</summary>
public sealed class GuardedTestPluginsTests
{
    [Test]
    public async Task ScansBothFoldersAndNamesThem()
    {
        using TempFolder temp = new();
        PluginKind kind = new PluginKind<ISamplePlugin, SamplePluginBuilder>("sample",
            static (_, _) => throw new InvalidOperationException("A scan creates no builder."));
        PluginLoader loader = new(new PluginLoaderOptions(temp.Combine("scan.json"), "Sample Application", new SemanticVersion(1, 0, 0), [kind],
            [],
            new PluginLoaderLimits(new LimitWriter(PluginLimits.MetadataSize).Limit, new LimitWriter(PluginLimits
                .CallTimeout).Limit),
            PluginLimitTexts.WithChangeHint(static _ => "Change it in the test.")));
        string[] before = [.. AppDomain.CurrentDomain.GetAssemblies().Select(static assembly => assembly.GetName().Name
            ?? string.Empty)];

        PluginScan scan = loader.Scan([TestPluginFolders.Of("GuardedCallsPlugin"), TestPluginFolders.Of("GuardedBystanderPlugin")], CancellationToken.None);

        ScannedPlugin[] rows = [.. scan.Plugins.Where(static row => row.Identity is not null)];
        string[] after = [.. AppDomain.CurrentDomain.GetAssemblies().Select(static assembly => assembly.GetName().Name
            ?? string.Empty)];
        await Assert.That(rows.Select(static row => row.Identity!.Name)).IsEquivalentTo(["test.guarded", "test.bystander"]);
        await Assert.That(rows.All(static row => row.State == PluginState.Waiting && row.Identity!.Version == "1.0.0"))
            .IsTrue();
        await Assert.That(rows.All(static row => row.Identity!.Kinds.SequenceEqual(["sample"]))).IsTrue();
        await Assert.That(after.Except(before).Any(static name => name.Contains("Guarded", StringComparison.Ordinal)))
            .IsFalse();
    }
}

/// <summary>Two applications load their own plugin kinds through the one loader, which names neither.</summary>
[Category("Slow")] // Slow by design: composes the sample in process and loads plugins.
public sealed class PluginKindTests
{
    /// <summary>Names a loader-level assembly must not contain as a whole type name.</summary>
    private static readonly HashSet<string> _ForbiddenTypes = new(StringComparer.Ordinal) { "ISamplePlugin", "SamplePluginBuilder", "IPlugin", "IPluginBuilder" };

    /// <summary>Every name and user string of an assembly file: type, member, and reference names, namespaces, and
    /// literals.</summary>
    /// <param name="path">The assembly file.</param>
    /// <returns>The type names (namespace, name) and every other name or string.</returns>
    private static (List<(string Namespace, string Name)> Types, List<string> Others) _Names(string path)
    {
        using FileStream stream = File.OpenRead(path);
        using System.Reflection.PortableExecutable.PEReader pe = new(stream);
        System.Reflection.Metadata.MetadataReader reader = System.Reflection.Metadata.PEReaderExtensions
            .GetMetadataReader(pe);
        List<(string, string)> types = [];
        List<string> others = [];
        foreach (System.Reflection.Metadata.TypeDefinitionHandle handle in reader.TypeDefinitions)
        {
            System.Reflection.Metadata.TypeDefinition type = reader.GetTypeDefinition(handle);
            types.Add((reader.GetString(type.Namespace), reader.GetString(type.Name)));
        }

        foreach (System.Reflection.Metadata.TypeReferenceHandle handle in reader.TypeReferences)
        {
            System.Reflection.Metadata.TypeReference type = reader.GetTypeReference(handle);
            types.Add((reader.GetString(type.Namespace), reader.GetString(type.Name)));
        }

        others.AddRange(reader.MethodDefinitions.Select(handle => reader.GetString(reader.GetMethodDefinition(handle)
            .Name)));
        others.AddRange(reader.FieldDefinitions.Select(handle => reader.GetString(reader.GetFieldDefinition(handle)
            .Name)));
        others.AddRange(reader.PropertyDefinitions.Select(handle => reader.GetString(reader.GetPropertyDefinition(
            handle).Name)));
        others.AddRange(reader.MemberReferences.Select(handle => reader.GetString(reader.GetMemberReference(handle)
            .Name)));
        System.Reflection.Metadata.UserStringHandle user = System.Reflection.Metadata.Ecma335.MetadataTokens
            .UserStringHandle(1);
        while (!user.IsNil)
        {
            others.Add(reader.GetUserString(user));
            user = System.Reflection.Metadata.Ecma335.MetadataReaderExtensions.GetNextHandle(reader, user);
        }

        return (types, others);
    }

    /// <summary>Whether a namespace belongs to the plugin system but not to the scanned assemblies
    /// themselves.</summary>
    /// <param name="space">The namespace.</param>
    /// <returns><see langword="true"/> for a foreign plugin-system namespace.</returns>
    private static bool _ForeignPluginNamespace(string space)
    {
        static bool Within(string value, string root) =>
            string.Equals(value, root, StringComparison.Ordinal) || value.StartsWith(root + ".", StringComparison
                .Ordinal);

        return Within(space, "NetworkInspector.Plugins")
            && !Within(space, "NetworkInspector.Plugins.Abstractions") && !Within(space, "NetworkInspector.Plugins.Loader");
    }

    [Test, Property("Card", "TEST-PLUGIN-KINDS")]
    public async Task TwoApplicationsLoadTheirKindsThroughOneLoader()
    {
        // The sample: its own kind, loaded by the composed core from the sample's application plugin folder.
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        PluginRecord samplePlugin = sample.Composition.Plugins.Report!.Plugins.Single(static row => row.Identity.Name
            == "sample.plugin");

        // NetworkInspector: its kind, through a loader of its own.
        using TempFolder temp = new();
        using PluginRegistry registry = new();
        PluginLoader loader = new(new PluginLoaderOptions(temp.Combine("scan.json"), "test", new SemanticVersion(1, 4, 0),
            [NetworkInspectorPlugins.Kind(registry)], [],
            new PluginLoaderLimits(new LimitWriter(PluginLimits.MetadataSize).Limit, new LimitWriter(PluginLimits
                .CallTimeout).Limit),
            PluginLimitTexts.WithChangeHint(static _ => "Change it in the test.")));
        PluginLoadReport report = await loader.LoadAsync(loader.Scan([TestPluginFolders.Of("NiTestPlugins")], CancellationToken
            .None), CancellationToken.None);
        PluginRecord healthy = report.Plugins.Single(static row => row.Identity.EntryType.EndsWith("HealthyTestPlugin", StringComparison
            .Ordinal));

        await Assert.That(samplePlugin.State).IsEqualTo(PluginState.Loaded);
        await Assert.That(samplePlugin.Contributions.Count).IsGreaterThan(0);
        await Assert.That(healthy.State).IsEqualTo(PluginState.Loaded);

        // The loader-level assemblies name no kind of any application.
        foreach (Type anchor in (Type[])[typeof(IPluginModule<>), typeof(PluginLoader)])
        {
            (List<(string Namespace, string Name)> types, List<string> others) = _Names(anchor.Assembly.Location);
            foreach ((string space, string name) in types)
            {
                await Assert.That(_ForbiddenTypes.Contains(name)).IsFalse();
                await Assert.That(name.Contains("Sample", StringComparison.Ordinal)).IsFalse();
                await Assert.That(_ForeignPluginNamespace(space)).IsFalse();
            }

            await Assert.That(others.Any(static name => name.Contains("Sample", StringComparison.Ordinal))).IsFalse();
        }
    }
}

/// <summary>A plugin reaches the base only through its context and builder, and is reported under its own
/// name.</summary>
[Category("Slow")] // Slow by design: composes the sample in process and loads a plugin.
public sealed class SamplePluginTests
{
    [Test, Property("Card", "TEST-PLUGIN-HOST-ACCESS")]
    public async Task PluginReachesTheBaseOnlyThroughContextAndBuilder()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync(arguments:
            ["--set", TestPluginFolders.PathsOverride(TestPluginFolders.Of("SamplePlugin"))]);
        long before = sample.App.Services.GetRequiredService<SampleCounter>().Read();
        await sample.AcceptLicensesAsync();

        MessageEntry greeting = sample.Composition.Messages.Read().Single(static entry => entry.Text.Contains("Hello from the plugin",
            StringComparison.Ordinal));
        JobSnapshot job = sample.Composition.Jobs.Read().Single(static snapshot => snapshot.Request.UiName == "Sample plugin warm-up");
        long after = sample.App.Services.GetRequiredService<SampleCounter>().Read();
        string? started = Directory.EnumerateFiles(sample.SettingsPath, "started.txt", SearchOption.AllDirectories)
            .SingleOrDefault();
        _ = await sample.StopAsync();
        string? stopping = Directory.EnumerateFiles(sample.SettingsPath, "stopping.txt", SearchOption.AllDirectories)
            .SingleOrDefault();

        // The core names plugin sources "plugin {UI name}" (containment, log, and messages alike).
        await Assert.That(greeting.Source).IsEqualTo("plugin Sample plugin");
        await Assert.That(job.Request.Owner).IsEqualTo("Sample plugin");
        await Assert.That(after - before).IsEqualTo(5L);
        await Assert.That(started).IsNotNull();
        await Assert.That(Path.GetFullPath(started!)).StartsWith(Path.GetFullPath(sample.SettingsPath));
        await Assert.That(stopping).IsNotNull();
    }
}
