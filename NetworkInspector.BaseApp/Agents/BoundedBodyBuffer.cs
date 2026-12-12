// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Agents;

/// <summary>Owns one rented byte buffer across bounded stream reads and growth so every rent is returned exactly once,
/// including when a read cancels or throws after growing.</summary>
/// <param name="pool">The pool to rent from and return to.</param>
/// <param name="initialCapacity">The initial buffer size to rent.</param>
internal sealed class BoundedBodyBuffer(ArrayPool<byte> pool, int initialCapacity) : IDisposable
{
    /// <summary>The currently rented buffer, or null after disposal.</summary>
    private byte[]? _Buffer = pool.Rent(initialCapacity);

    /// <summary>The active rented buffer.</summary>
    /// <exception cref="ObjectDisposedException">The buffer was already disposed.</exception>
    internal byte[] Buffer => _Buffer is { } buffer
        ? buffer
        : throw new ObjectDisposedException(nameof(BoundedBodyBuffer));

    /// <summary>Reads at most <paramref name="bound"/> bytes from <paramref name="body"/>, doubling the rented buffer
    /// as needed while keeping single ownership of the active lease.</summary>
    /// <param name="body">The stream to read.</param>
    /// <param name="bound">The maximum number of bytes to read.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The total number of bytes read into <see cref="Buffer"/>.</returns>
    internal async ValueTask<int> ReadAsync(Stream body, int bound, CancellationToken cancellationToken)
    {
        int read = 0;
        while (read < bound)
        {
            byte[] current = Buffer;
            if (read == current.Length)
            {
                byte[] larger = pool.Rent((int)Math.Min((long)current.Length * 2, bound));
                current.AsSpan(0, read).CopyTo(larger);
                _Buffer = larger;
                pool.Return(current);
                current = larger;
            }

            int n = await body.ReadAsync(current.AsMemory(read, Math.Min(current.Length, bound) - read),
                cancellationToken).ConfigureAwait(false);
            if (n == 0)
            {
                break;
            }

            read += n;
        }

        return read;
    }

    /// <summary>Returns the currently owned buffer to the pool once.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _Buffer, null) is { } rented)
        {
            pool.Return(rented);
        }
    }
}
