// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Plugins;

/// <summary>The plugin opt-in switch on <see cref="CoreBuilder"/> and <see cref="BaseApplicationBuilder"/>: plugin
/// declarations live only on the setups, calling <c>EnablePlugins</c> twice returns the same setup, and enabling
/// plugins with no kind is refused before touching disk.</summary>
public sealed class PluginSwitchTests
{
    /// <summary>Method names that must exist only on <see cref="CorePluginSetup"/> and
    /// <see cref="PluginSetup"/>.</summary>
    private static readonly FrozenSet<string> _DeclarationMethods =
        new[] { "AddKind", "AddBuiltIn", "AddApplicationFolder", "AddPluginKind" }
            .ToFrozenSet(StringComparer.Ordinal);

    /// <summary>A minimal identity for builder tests.</summary>
    private static readonly ApplicationIdentity _Identity = new("Test.PluginSwitch", "Plugin Switch",
        "PluginSwitchTest", "1.0.0");

    [Test, Property("Card", "TEST-PLUGIN-ENABLE-REQUIRED")]
    public async Task PluginDeclarationsExistOnlyOnPluginSetups()
    {
        HashSet<Type> visited = [];
        Queue<Type> queue = new();
        queue.Enqueue(typeof(CoreBuilder));
        queue.Enqueue(typeof(BaseApplicationBuilder));
        List<string> violations = [];

        while (queue.Count > 0)
        {
            Type type = queue.Dequeue();
            if (!visited.Add(type) || type.Namespace is null
                || !type.Namespace.StartsWith("NetworkInspector.", StringComparison.Ordinal))
            {
                continue;
            }

            bool isSetup = type == typeof(CorePluginSetup) || type == typeof(PluginSetup);
            foreach (MethodInfo method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance
                | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                if (!isSetup && _DeclarationMethods.Contains(method.Name))
                {
                    violations.Add(Invariant($"{type.FullName}.{method.Name}"));
                }

                _EnqueueType(queue, method.ReturnType);
            }

            foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance
                | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                if (!isSetup && (property.PropertyType == typeof(CorePluginSetup)
                    || property.PropertyType == typeof(PluginSetup)
                    || string.Equals(property.PropertyType.Name, "PluginKindRegistry", StringComparison.Ordinal)))
                {
                    violations.Add(Invariant($"{type.FullName}.{property.Name} ({property.PropertyType.Name})"));
                }

                _EnqueueType(queue, property.PropertyType);
            }
        }

        await Assert.That(violations).IsEmpty().Because(string.Join('\n', violations));
    }

    [Test, Property("Card", "TEST-PLUGIN-ENABLE-NO-KIND")]
    public async Task EnablePluginsSharesOneSetupAndRefusesNoKindBeforeTouchingDisk()
    {
        string folder = TestRunTemp.CreateFolder("ni-plugin-nokind-").FullName;
        try
        {
            // CoreBuilder: twice returns the same instance; no kind fails with exit 1 and touches no disk.
            CoreBuilder coreOnly = new(new CoreOptions(_Identity, StartMode.NoUi, folder, null, [], null));
            CorePluginSetup first = coreOnly.EnablePlugins();
            CorePluginSetup second = coreOnly.EnablePlugins();
            CoreStartResult coreResult = await coreOnly.BuildAsync(CancellationToken.None);

            await Assert.That(first).IsSameReferenceAs(second);
            await Assert.That(coreOnly.PluginsEnabled).IsTrue();
            await Assert.That(first.HasKinds).IsFalse();
            await Assert.That(coreResult.Composition).IsNull();
            await Assert.That(coreResult.ExitCode).IsEqualTo(1);
            await Assert.That(coreResult.Problem).IsEqualTo(CoreBuilder.NoPluginKindsSentence);
            await Assert.That(Directory.EnumerateFileSystemEntries(folder)).IsEmpty();

            // Calling EnablePlugins after build throws InvalidOperationException.
            string builtFolder = TestRunTemp.CreateFolder("ni-plugin-built-").FullName;
            try
            {
                CoreBuilder built = new(new CoreOptions(_Identity, StartMode.NoUi, builtFolder, null, [], null));
                CoreStartResult ok = await built.BuildAsync(CancellationToken.None);
                await using CoreComposition composition = ok.Composition!;
                await Assert.That(() => built.EnablePlugins()).Throws<InvalidOperationException>();
            }
            finally
            {
                Directory.Delete(builtFolder, recursive: true);
            }

            // BaseApplicationBuilder: web-first and core-first share the same CorePluginSetup; no kind throws on Build.
            BaseApplicationBuilder webFirst = BaseApplication.CreateBuilder([], _Identity);
            PluginSetup webSetup1 = webFirst.EnablePlugins();
            PluginSetup webSetup2 = webFirst.EnablePlugins();
            CorePluginSetup coreFromWebFirst = webFirst.Core.EnablePlugins();

            await Assert.That(webSetup1).IsSameReferenceAs(webSetup2);
            await Assert.That(webSetup1.Core).IsSameReferenceAs(coreFromWebFirst);
            InvalidOperationException? webFirstError = await Assert.That(() => webFirst.Build())
                .Throws<InvalidOperationException>();
            await Assert.That(webFirstError!.Message).IsEqualTo(CoreBuilder.NoPluginKindsSentence);

            BaseApplicationBuilder coreFirst = BaseApplication.CreateBuilder([], _Identity);
            CorePluginSetup coreSetupFirst = coreFirst.Core.EnablePlugins();
            PluginSetup webFromCoreFirst = coreFirst.EnablePlugins();

            await Assert.That(webFromCoreFirst.Core).IsSameReferenceAs(coreSetupFirst);
            InvalidOperationException? coreFirstError = await Assert.That(() => coreFirst.Build())
                .Throws<InvalidOperationException>();
            await Assert.That(coreFirstError!.Message).IsEqualTo(CoreBuilder.NoPluginKindsSentence);
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    /// <summary>Enqueues a type and its generic arguments when inside <c>NetworkInspector.*</c>.</summary>
    /// <param name="queue">The queue.</param>
    /// <param name="type">The type.</param>
    private static void _EnqueueType(Queue<Type> queue, Type type)
    {
        if (type.IsGenericType)
        {
            foreach (Type argument in type.GetGenericArguments())
            {
                _EnqueueType(queue, argument);
            }
        }

        if (type.IsArray && type.GetElementType() is { } element)
        {
            _EnqueueType(queue, element);
        }

        if (type.Namespace is not null && type.Namespace.StartsWith("NetworkInspector.", StringComparison.Ordinal))
        {
            queue.Enqueue(type);
        }
    }
}
