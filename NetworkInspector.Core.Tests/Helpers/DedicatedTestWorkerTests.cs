// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core.Tests;

/// <summary>Exercises exception propagation from the named threads used by concurrency tests.</summary>
internal sealed class DedicatedTestWorkerTests
{
    [Test]
    public async Task AwaitingTheWorkerReportsTheOriginalExceptionAfterCleanup()
    {
        int callerThread = Environment.CurrentManagedThreadId;
        int workerThread = callerThread;
        string? name = null;
        bool cleanedUp = false;
        InvalidOperationException expected = new("worker failure");

        void FailOnWorker()
        {
            try
            {
                workerThread = Environment.CurrentManagedThreadId;
                name = Thread.CurrentThread.Name;
                throw expected;
            }
            finally
            {
                cleanedUp = true;
            }
        }

        Exception? observed = null;
        try
        {
            await DedicatedTestWorker.Start("failing-test-worker", FailOnWorker);
        }
        catch (InvalidOperationException ex)
        {
            observed = ex;
        }

        await Assert.That(ReferenceEquals(observed, expected)).IsTrue();
        await Assert.That(observed?.StackTrace?.Contains(nameof(FailOnWorker), StringComparison.Ordinal)).IsTrue();
        await Assert.That(workerThread).IsNotEqualTo(callerThread);
        await Assert.That(name).IsEqualTo("failing-test-worker");
        await Assert.That(cleanedUp).IsTrue();
    }
}
