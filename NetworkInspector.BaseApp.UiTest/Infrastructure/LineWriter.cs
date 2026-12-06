// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Infrastructure;

/// <summary>A text writer that hands every completed line to a callback: the standard output and error of an in-process
/// run, read
/// line by line as the process tests read a child's output.</summary>
/// <remarks>Thread-safe: the host writes from several threads; the buffer is guarded by a short lock, and the callback
/// runs outside
/// it. A last line without a line break is never handed on (the host ends every line).</remarks>
/// <param name="onLine">Receives each line without its line break.</param>
internal sealed class LineWriter(Action<string> onLine) : TextWriter
{
    /// <summary>Guards <see cref="_Line"/>.</summary>
    private readonly Lock _Lock = new();

    /// <summary>The characters of the current line.</summary>
    private readonly StringBuilder _Line = new();

    /// <inheritdoc/>
    public override Encoding Encoding => Encoding.UTF8;

    /// <inheritdoc/>
    public override void Write(char value)
    {
        string? completed = null;
        lock (_Lock)
        {
            if (value == '\n')
            {
                completed = _Line.ToString().TrimEnd('\r');
                _ = _Line.Clear();
            }
            else
            {
                _ = _Line.Append(value);
            }
        }

        if (completed is not null)
        {
            onLine(completed);
        }
    }

    /// <inheritdoc/>
    public override void Write(string? value)
    {
        foreach (char character in value ?? string.Empty)
        {
            Write(character);
        }
    }

    /// <inheritdoc/>
    public override void WriteLine(string? value)
    {
        Write(value);
        Write('\n');
    }
}
