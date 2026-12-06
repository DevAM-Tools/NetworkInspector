// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>
/// The quick start of the plugin guide compiles against the current contract, is found by the scan, and loads with its
/// protocol and its setting.
/// </summary>
/// <remarks>
/// Sync: docs/plugins/guide.md § 1 Quick start (the C# block, copied verbatim below the implicit usings).
/// </remarks>
[Category("Slow")] // Slow by design: compiles a plugin with Roslyn.
internal sealed class GuideQuickStartTests
{
    /// <summary>The implicit usings of the guide's project file (<c>ImplicitUsings</c>), which a Roslyn compile does
    /// not add.</summary>
    private const string _ImplicitUsings = "using System;\nusing System.Threading;\nusing System.Threading.Tasks;\n";

    /// <summary>The C# block of the guide's quick start.</summary>
    private const string _Source = """
        using NetworkInspector.Core;
        using NetworkInspector.Core.Errors;
        using NetworkInspector.Core.Fields;
        using NetworkInspector.Core.Ids;
        using NetworkInspector.Core.Interfaces;
        using NetworkInspector.Core.Protocols;
        using NetworkInspector.Core.Settings;
        using NetworkInspector.Plugins;
        using NetworkInspector.Plugins.Abstractions;
        using NetworkInspector.Settings;

        namespace My.Hello;

        [PluginEntry("My.Hello", "Hello plugin", "Hello protocol on UDP 40100.")]
        public sealed class HelloPlugin : IPlugin
        {
            public const ulong Port = 40100;

            public void Configure(IPluginBuilder builder)
            {
                // Runs for every stack the application builds; creates fresh protocol objects each time.
                builder.AddStackContribution(static stack =>
                {
                    HelloProtocol protocol = new();
                    ProtocolId id = stack.RegisterProtocol(protocol);
                    protocol.RegisterFields(stack, id);
                    stack.WhenProtocolTableRegistered("udp.port", table => stack.RegisterParserInU64Table(table, Port, id));
                });

                // A new Setting per call: the action runs once per settings manager.
                builder.AddSettings(SettingScope.Application, static registrar =>
                {
                    registrar.RegisterGroup("hello", "Hello plugin", "Settings of the My.Hello plugin.");
                    registrar.RegisterStringSetting("hello.greeting", "Greeting", "hello", "Hello", "Text the plugin logs at start.");
                });
            }

            public ValueTask StartAsync(IPluginContext context, CancellationToken cancellationToken)
            {
                context.Log.Info("greeting: " + context.ApplicationSettings.GetStringSetting("hello.greeting"));
                return ValueTask.CompletedTask;
            }
        }

        internal sealed class HelloProtocol : IProtocol
        {
            private FieldId _Container;
            private FieldId _Kind;
            private FieldId _Length;

            public string Name => "hello";
            public string UiName => "Hello";
            public string? Description => "First byte is the kind, the rest is the body.";

            internal void RegisterFields(IStackBuilder stack, ProtocolId id)
            {
                _Container = stack.RegisterField(id, "hello", "Hello", FieldType.None, "Hello payload.");
                _Kind = stack.RegisterField(id, "hello.kind", "Kind", FieldType.U64, "First byte of the payload.");
                _Length = stack.RegisterField(id, "hello.length", "Body length", FieldType.U64, "Bytes after the kind.");
            }

            public ParseResult Parse(in MutField parentField, ReadOnlyMemory<byte> data, in ParseContext context)
            {
                if (data.Length < 1)
                {
                    return ParseError.InsufficientDataWithInfo("hello", 1, (ulong)data.Length);
                }

                MutField hello = parentField.Append(_Container, FieldValue.None);
                hello.Append(_Kind, FieldValue.NewU64(data.Span[0]));
                hello.Append(_Length, FieldValue.NewU64((ulong)(data.Length - 1)));
                return data.Length;
            }
        }
        """;

    [Test]
    public async Task TheQuickStartPluginCompilesAndLoadsWithItsProtocolAndSetting()
    {
        using LoaderHarness harness = new("guide-quick-start");
        string folder = harness.Folder.FilePath("hello");
        TestAssemblyCompiler.Compile(Path.Combine(folder, "My.Hello.dll"), "My.Hello", _ImplicitUsings + _Source, informationalVersion: "1.0.0");

        PluginLoadReport report = await harness.LoadAsync([folder]);

        PluginRecord hello = report.Plugins.Single();
        await Assert.That(hello.Identity.Name + ":" + hello.Identity.UiName + ":" + hello.Identity.Version + ":" + hello
            .State)
            .IsEqualTo("My.Hello:Hello plugin:1.0.0:Loaded");
        await Assert.That(hello.Contributions.Select(static entry => entry.Kind.Name + " " + entry.Name).ToArray())
            .IsEquivalentTo(["Protocol hello", "Setting hello.greeting"]);
    }
}
