// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Composition;

/// <summary>A console tool without UI composes the core, accepts the licenses, and lists the messages.</summary>
[Category("Slow")] // Slow by design: starts the tool as a process.
// Process test: the subject is a tool process without UI.
[ParallelLimiter<NetworkInspector.Testing.TestRun.ProcessTestLimit>]
internal sealed class CoreToolTests
{
    [Test, Property("Card", "TEST-BASE-UI-FREE-CORE")]
    public async Task ToolComposesAcceptsAndListsMessages()
    {
        // The core references no UI or web assembly.
        string[] references = [.. typeof(CoreBuilder).Assembly.GetReferencedAssemblies().Select(static name => name.Name
            ?? string.Empty)];
        await Assert.That(references.Any(static name => name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal)
            || name.StartsWith("Microsoft.JSInterop", StringComparison.Ordinal) || name.StartsWith("Avalonia", StringComparison.Ordinal)))
                .IsFalse();

        // The tool process: compose with StartMode.Tool, accept with the read hash, list the messages.
        string configuration = typeof(CoreToolTests).Assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyConfigurationAttribute), false)
            .OfType<System.Reflection.AssemblyConfigurationAttribute>().Single().Configuration;
        string tool = Path.Combine(RepositoryPaths.Root, "NetworkInspector.BaseApp.Core.Tests.Tool", "bin", configuration, "net10.0",
            "NetworkInspector.BaseApp.Core.Tests.Tool.dll");
        using TempFolder settings = new();
        ProcessStartInfo start = new("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        start.ArgumentList.Add(tool);
        start.ArgumentList.Add("--settings-path");
        start.ArgumentList.Add(settings.Path);

        using Process process = Expect.NotNull(Process.Start(start));
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromMinutes(2));
        string text = await output;

        await Assert.That(process.ExitCode).IsEqualTo(0).Because(await error);
        await Assert.That(text).Contains("hash sha256 ");
        await Assert.That(text).Contains("accept ok");
        await Assert.That(text).Contains("messages.list ok");
        await Assert.That(text).Contains("license.accept Ok");
        await Assert.That(Directory.GetFiles(Path.Combine(settings.Path, "licenses"), "accepted-*.txt").Length).IsEqualTo(1);
    }
}
