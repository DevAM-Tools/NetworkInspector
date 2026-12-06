// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Hosting;

/// <summary>The stop signal ends a web-mode process with exit code 0 after it saved the UI state.</summary>
[Category("Slow")] // Slow by design: a sample process.
[NotInParallel("console")] // Ctrl+Break attaches this process to the child's console; two at once would race.
// Process test: the subject is the process's signal handling.
[ParallelLimiter<NetworkInspector.Testing.TestRun.ProcessTestLimit>]
public sealed class StopSignalTests
{
    [Test, Property("Card", "TEST-APP-CLOSE")]
    public async Task StopSignalSavesStateAndExitsZero()
    {
        string folder = TestRunTemp.CreateFolder("ni-stop-").FullName;
        try
        {
            int code;
            await using (RunningSample sample = await RunningSample.StartInAsync(folder))
            {
                await sample.AcceptLicensesAsync();
                using (JsonDocument move = await sample.PostCommandAsync("dashboard.move", "{\"widget\":1,\"index\":2}"))
                {
                    RunningSample.ThrowUnlessOk(move);
                }

                using Process process = Process.GetProcessById(sample.ProcessId);
                await StopSignal.SendAsync(process);
                code = await sample.WaitForExitAsync(TimeSpan.FromSeconds(30));
            }

            string state = await File.ReadAllTextAsync(Directory.EnumerateFiles(folder, "ui-state.json", SearchOption.AllDirectories)
                .Single());
            int first = state.IndexOf("\"widget\":2", StringComparison.Ordinal);
            int moved = state.IndexOf("\"widget\":1", StringComparison.Ordinal);

            await Assert.That(code).IsEqualTo(0);
            await Assert.That(first >= 0 && moved > first).IsTrue().Because(state);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
