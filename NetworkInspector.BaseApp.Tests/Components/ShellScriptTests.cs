// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>The tooltip note, scale note, and part scroll calls of <see cref="ShellScript"/>: the module function each
/// names, their
/// argument guards, and the quiet end on a gone circuit.</summary>
public sealed class ShellScriptTests
{
    [Test]
    public async Task SetTipNoteCallsTheModuleWithTheText()
    {
        RecordingScript js = new(failCalls: false);
        await using ShellScript script = new(js);

        await script.SetTipNoteAsync("… the text continues.");

        await Assert.That(js.Calls).IsEquivalentTo(["import " + ShellScript.ModuleUrl, "setTipNote … the text continues."],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task SetTipNoteRefusesNull()
    {
        RecordingScript js = new(failCalls: false);
        await using ShellScript script = new(js);

        await Assert.That(async () => await script.SetTipNoteAsync(null!)).Throws<ArgumentNullException>();
        await Assert.That(js.Calls).IsEmpty();
    }

    [Test]
    public async Task SetTipNoteEndsQuietlyWhenTheCircuitIsGone()
    {
        RecordingScript js = new(failCalls: true);
        await using ShellScript script = new(js);

        await script.SetTipNoteAsync("note");

        await Assert.That(js.Calls).IsEquivalentTo(["import " + ShellScript.ModuleUrl, "setTipNote note"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task FillScaleNotesCallsTheModuleWithoutArguments()
    {
        RecordingScript js = new(failCalls: false);
        await using ShellScript script = new(js);

        await script.FillScaleNotesAsync();

        await Assert.That(js.Calls).IsEquivalentTo(["import " + ShellScript.ModuleUrl, "fillScaleNotes "], CollectionOrdering.Matching);
    }

    [Test]
    public async Task FillScaleNotesEndsQuietlyWhenTheCircuitIsGone()
    {
        RecordingScript js = new(failCalls: true);
        await using ShellScript script = new(js);

        await script.FillScaleNotesAsync();

        await Assert.That(js.Calls).IsEquivalentTo(["import " + ShellScript.ModuleUrl, "fillScaleNotes "], CollectionOrdering.Matching);
    }

    [Test]
    public async Task ScrollToPartCallsTheModuleWithTheRootAndThePartId()
    {
        RecordingScript js = new(failCalls: false);
        await using ShellScript script = new(js);

        await script.ScrollToPartAsync(default, "licenses");

        await Assert.That(js.Calls.Count).IsEqualTo(2);
        await Assert.That(js.Calls[1]).StartsWith("scrollToPart ");
        await Assert.That(js.Calls[1]).EndsWith(" licenses");
    }

    [Test]
    public async Task ScrollToPartRefusesANullPartId()
    {
        RecordingScript js = new(failCalls: false);
        await using ShellScript script = new(js);

        await Assert.That(async () => await script.ScrollToPartAsync(default, null!)).Throws<ArgumentNullException>();
        await Assert.That(js.Calls).IsEmpty();
    }

    [Test]
    public async Task ShellScriptRetriesAfterCanceledImportAndDisposesOnce()
    {
        RecoveringImportScript js = new();
        await using (ShellScript script = new(js))
        {
            await script.SetTipNoteAsync("first-canceled");
            await script.SetTipNoteAsync("second-works");
            await script.FillScaleNotesAsync();
        }

        await Assert.That(js.ImportAttempts).IsEqualTo(2);
        await Assert.That(js.Calls).IsEquivalentTo(["setTipNote second-works", "fillScaleNotes ", "dispose "],
            CollectionOrdering.Matching);
        await Assert.That(js.Disposals).IsEqualTo(1);
    }

    [Test]
    public async Task ClipboardWriterRetriesAfterCanceledImportAndDisposesOnce()
    {
        RecoveringImportScript js = new();
        await using (ClipboardWriter writer = new(js))
        {
            bool first = await writer.TryWriteAsync("one", CancellationToken.None);
            bool second = await writer.TryWriteAsync("two", CancellationToken.None);
            bool third = await writer.TryWriteAsync("three", CancellationToken.None);

            await Assert.That(first).IsFalse();
            await Assert.That(second).IsTrue();
            await Assert.That(third).IsTrue();
        }

        await Assert.That(js.ImportAttempts).IsEqualTo(2);
        await Assert.That(js.Calls).IsEquivalentTo(["writeText two", "writeText three"], CollectionOrdering.Matching);
        await Assert.That(js.Disposals).IsEqualTo(1);
    }

    /// <summary>A fake runtime whose first <c>import</c> returns a canceled task and whose later imports
    /// succeed.</summary>
    private sealed class RecoveringImportScript : IJSRuntime, IJSObjectReference
    {
        public int ImportAttempts { get; private set; }

        public int Disposals { get; private set; }

        public List<string> Calls { get; } = [];

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => _Answer<TValue>(identifier,
            args);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken,
            object?[]? args) => _Answer<TValue>(identifier, args);

        public ValueTask DisposeAsync()
        {
            Disposals++;
            return ValueTask.CompletedTask;
        }

        private ValueTask<TValue> _Answer<TValue>(string identifier, object?[]? args)
        {
            if (identifier == "import")
            {
                ImportAttempts++;
                if (ImportAttempts == 1)
                {
                    return new ValueTask<TValue>(Task.FromCanceled<TValue>(new CancellationToken(canceled: true)));
                }

                return ValueTask.FromResult((TValue)(object)this);
            }

            Calls.Add(identifier + " " + string.Join(' ', args ?? []));
            if (typeof(TValue) == typeof(bool))
            {
                return ValueTask.FromResult((TValue)(object)true);
            }

            return ValueTask.FromResult(default(TValue)!);
        }
    }

    /// <summary>A script runtime whose import answers itself as the module; it records every call as its identifier and
    /// its
    /// arguments, each after a space, and fails module calls with <see cref="JSDisconnectedException"/> when asked to
    /// (a gone
    /// circuit).</summary>
    /// <param name="failCalls">Whether module calls fail as on a gone circuit.</param>
    /// <remarks>Not thread-safe: one test drives it.</remarks>
    private sealed class RecordingScript(bool failCalls) : IJSRuntime, IJSObjectReference
    {
        /// <summary>The calls in order: identifier and each argument, separated by a space.</summary>
        public List<string> Calls { get; } = [];

        /// <inheritdoc/>
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => _Answer<TValue>(identifier,
            args);

        /// <inheritdoc/>
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken,
            object?[]? args) =>
            _Answer<TValue>(identifier, args);

        /// <inheritdoc/>
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        /// <summary>Records the call; the module for <c>import</c>, else nothing or the configured failure.</summary>
        /// <typeparam name="TValue">The answer type.</typeparam>
        /// <param name="identifier">The call.</param>
        /// <param name="args">Its arguments.</param>
        /// <returns>The answer.</returns>
        /// <exception cref="JSDisconnectedException">A module call while <paramref name="failCalls"/> is
        /// set.</exception>
        private ValueTask<TValue> _Answer<TValue>(string identifier, object?[]? args)
        {
            Calls.Add(identifier + " " + string.Join(' ', args ?? []));
            if (identifier == "import")
            {
                return ValueTask.FromResult((TValue)(object)this);
            }

            return failCalls
                ? throw new JSDisconnectedException("The circuit is gone.")
                : ValueTask.FromResult(default(TValue)!); // Non-null not needed: void calls discard the answer.
        }
    }
}
