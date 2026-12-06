// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core.Tests;

/// <summary>Runs a synchronous test body on its own named thread and delivers its completion or exception to the
/// awaiting test.</summary>
internal static class DedicatedTestWorker
{
    /// <summary>Starts the worker immediately. Await the returned task before disposing resources used by the
    /// body.</summary>
    /// <param name="name">The name of the dedicated background thread.</param>
    /// <param name="body">The synchronous work, including any thread-affine operations.</param>
    /// <returns>A task that completes after the body exits and preserves the worker exception and its original
    /// stack.</returns>
    internal static Task Start(string name, Action body)
    {
        TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Thread thread = new(() =>
        {
            try
            {
                body();
                completion.SetResult();
            }
            catch (Exception ex)
            {
                completion.SetException(ex);
            }
        })
        {
            Name = name,
            IsBackground = true,
        };
        thread.Start();
        return completion.Task;
    }
}
