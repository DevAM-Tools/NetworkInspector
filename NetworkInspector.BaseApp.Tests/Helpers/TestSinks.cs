// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Helpers;

/// <summary>A message sink that keeps every emitted text. Thread-safe: a concurrent queue.</summary>
internal sealed class RecordingSink : IMessageSink
{
    /// <summary>The emitted entries.</summary>
    public System.Collections.Concurrent.ConcurrentQueue<(MessageType Type, string Source,
        string Text)> Entries { get; } = new();

    /// <inheritdoc/>
    public void Emit(MessageType type, string source, string text, Exception? exception = null) => Entries.Enqueue((
        type, source, text));

    /// <inheritdoc/>
    public void Emit(MessageType type, string source, string text, string? instance, Exception? exception = null) =>
        Entries.Enqueue((type, source, text));
}

/// <summary>A writer that throws <see cref="IOException"/> on every line it is asked to write.</summary>
internal sealed class ThrowingWriter : StringWriter
{
    /// <inheritdoc/>
    public override void WriteLine(string? value) => throw new IOException("The pipe is closed.");
}
