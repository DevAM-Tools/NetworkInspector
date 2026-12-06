// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>Cost of the cold pre-scan. Runs only on demand (category Perf): timing assertions do not belong in the
/// default run.</summary>
internal sealed class PrescanPerformanceTests
{
    [Test]
    [Explicit]
    [Category("Perf")]
    [ClassDataSource<RuntimeDllFolder>(Shared = SharedType.PerTestSession)]
    [NotInParallel] // Measures elapsed time: tests beside it would stretch the measured time.
    public async Task TwoHundredAndOneColdCandidatesAreInspectedInAtMostOneSecond(RuntimeDllFolder runtime)
    {
        // One warm-up scan of a different copy pays the one-time JIT and file cache costs; the measured scan is cold
        // for its files.
        using LoaderHarness warmUp = new("perf-warmup");
        string warmFolder = warmUp.Folder.FilePath("plugins");
        runtime.CopyTo(warmFolder);
        TestPluginFiles.CopyInto(TestPluginFiles.Sample, warmFolder);
        _ = await warmUp.LoadAsync([warmFolder, Path.Combine(warmFolder, "a"), Path.Combine(warmFolder, "b")]);

        using LoaderHarness harness = new("perf");
        string folder = harness.Folder.FilePath("plugins");
        runtime.CopyTo(folder);
        TestPluginFiles.CopyInto(TestPluginFiles.Sample, folder);

        PluginLoadReport report = await harness.LoadAsync([folder, Path.Combine(folder, "a"), Path.Combine(folder, "b")]);

        TestContext.Current?.OutputWriter.WriteLine(
            Invariant($"Pre-scan of {report.Summary.CandidateFiles} cold candidates: {report.Summary.InspectionTime.TotalMilliseconds:0.0} ms"));
        await Assert.That(report.Summary.InspectionTime).IsLessThanOrEqualTo(TimeSpan.FromSeconds(1));
    }
}
