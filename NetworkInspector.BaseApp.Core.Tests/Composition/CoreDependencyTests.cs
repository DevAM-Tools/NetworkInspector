// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Composition;

/// <summary>The core stays free of web, desktop, and extension frameworks.</summary>
[Category("Slow")] // Slow by design: loads every NetworkInspector assembly the core reaches.
internal sealed class CoreDependencyTests
{
    /// <summary>Assembly name prefixes the core and its NetworkInspector dependencies must not reference.</summary>
    private static readonly string[] _Forbidden = ["Microsoft.AspNetCore", "Microsoft.Extensions", "Microsoft.JSInterop", "Avalonia"];

    [Test]
    public async Task CoreReferencesNoWebDesktopOrExtensionsAssembly()
    {
        // Walk the references of the core and of every NetworkInspector assembly it reaches.
        HashSet<string> seen = new(StringComparer.Ordinal);
        Queue<System.Reflection.Assembly> pending = new([typeof(CoreBuilder).Assembly]);
        List<string> referenced = [];
        while (pending.TryDequeue(out System.Reflection.Assembly? assembly))
        {
            foreach (System.Reflection.AssemblyName reference in assembly.GetReferencedAssemblies())
            {
                string name = reference.Name ?? string.Empty;
                referenced.Add(name);
                if (name.StartsWith("NetworkInspector.", StringComparison.Ordinal) && seen.Add(name))
                {
                    pending.Enqueue(System.Reflection.Assembly.Load(reference));
                }
            }
        }

        string[] offending = [.. referenced.Where(name => _Forbidden.Any(prefix => name.StartsWith(prefix,
            StringComparison.Ordinal))).Distinct()];
        await Assert.That(offending).IsEmpty();
        await Assert.That(seen).Contains("NetworkInspector.Plugins.Loader");
    }
}
