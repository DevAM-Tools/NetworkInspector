// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>The read window over a plugin file: exactly N bytes, read-only, forward-only, and the inner stream stays
/// open.</summary>
internal sealed class BoundedReadStreamTests
{
    [Test]
    public async Task ReadsExactlyTheWindowThenNothing()
    {
        using MemoryStream inner = new([1, 2, 3, 4, 5, 6, 7, 8, 9, 10]);
        inner.Position = 2;
        using BoundedReadStream window = new(inner, 4);
        byte[] buffer = new byte[10];

        int first = window.Read(buffer, 0, buffer.Length);
        int second = window.Read(buffer.AsSpan());

        await Assert.That(first).IsEqualTo(4);
        await Assert.That(buffer.AsSpan(0, 4).ToArray()).IsEquivalentTo(new byte[] { 3, 4, 5, 6 });
        await Assert.That(second).IsEqualTo(0);
        await Assert.That(inner.Position).IsEqualTo(6L);
    }

    [Test]
    public async Task SeekLengthPositionAndWriteThrow()
    {
        using MemoryStream inner = new(new byte[8]);
        using BoundedReadStream window = new(inner, 4);

        await Assert.That(window.CanRead).IsTrue();
        await Assert.That(window.CanSeek).IsFalse();
        await Assert.That(window.CanWrite).IsFalse();
        await Assert.That(() => window.Seek(0, SeekOrigin.Begin)).Throws<NotSupportedException>();
        await Assert.That(() => window.Length).Throws<NotSupportedException>();
        await Assert.That(() => window.Position).Throws<NotSupportedException>();
        await Assert.That(() => window.SetLength(1)).Throws<NotSupportedException>();
        await Assert.That(() => window.Write([1], 0, 1)).Throws<NotSupportedException>();
    }

    [Test]
    public async Task DisposingTheWindowLeavesTheInnerStreamOpen()
    {
        using MemoryStream inner = new(new byte[8]);
        BoundedReadStream window = new(inner, 4);

        window.Dispose();

        await Assert.That(inner.CanRead).IsTrue();
        await Assert.That(inner.ReadByte()).IsEqualTo(0);
    }
}
