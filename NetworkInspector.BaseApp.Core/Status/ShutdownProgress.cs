// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Status;

/// <summary>
/// The step the shutdown of one run is in, in words that complete the sentence <c>… ended at once while {step}.</c>,
/// for example
/// <c>running the closing work sample.flush</c> or <c>waiting for jobs: Export (job 3)</c>. The core sets it before
/// each stage of its
/// shutdown, the host before its own; a second stop signal reads it to say what it interrupted.
/// </summary>
/// <remarks>Thread safety: the step is one reference written with <see cref="Volatile.Write{T}(ref T, T)"/> by the
/// shutdown and read
/// with <see cref="Volatile.Read{T}(ref readonly T)"/> by the thread of a stop signal. Primitive: one word, so a
/// volatile swap is the
/// cheapest correct one (no lock, no allocation besides the step text); a reader sees the last step or the one before,
/// never a torn
/// value. One instance per composition, so runs side by side in one process (the in-process tests) never read each
/// other's step.</remarks>
/// <seealso cref="CoreComposition.Shutdown"/>
public sealed class ShutdownProgress
{
    /// <summary>The current step, or null before the shutdown started.</summary>
    private string? _Current;

    /// <summary>Creates the progress of one run; no step yet.</summary>
    internal ShutdownProgress()
    {
    }

    /// <summary>The step the shutdown is in now; <see langword="null"/> while the application runs and before the first
    /// stage.</summary>
    public string? Current => Volatile.Read(ref _Current);

    /// <summary>Records the stage the shutdown starts now.</summary>
    /// <param name="step">The stage in words that follow <c>while</c>, lower case, no final period, for example
    /// <c>stopping the web host</c>.</param>
    /// <exception cref="ArgumentException"><paramref name="step"/> is null, empty, or white space.</exception>
    public void Set(string step)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(step);
        Volatile.Write(ref _Current, step);
    }
}
