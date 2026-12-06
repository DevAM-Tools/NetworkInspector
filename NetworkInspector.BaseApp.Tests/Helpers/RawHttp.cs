// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Helpers;

/// <summary>
/// Sends hand-written HTTP/1.1 request heads over a raw TCP connection, so a test controls every header (a missing
/// <c>Host</c>, a
/// foreign <c>Host</c>, a <c>Content-Length</c> whose body never comes) that <see cref="HttpClient"/> would fix up.
/// </summary>
/// <remarks>Stateless; thread-safe. Each call opens and closes its own connection.</remarks>
internal static class RawHttp
{
    /// <summary>How long a call waits for the status line: the guard answers before the body, so a wait this long means
    /// it did not.</summary>
    private static readonly TimeSpan _Wait = TimeSpan.FromSeconds(5);

    /// <summary>Sends <paramref name="head"/> (request line and headers, the blank line included) and returns the
    /// status code of the
    /// answer without sending any body.</summary>
    /// <param name="port">The loopback port.</param>
    /// <param name="head">The request head.</param>
    /// <returns>The status code.</returns>
    /// <exception cref="TimeoutException">No status line within five seconds.</exception>
    public static async Task<int> StatusAsync(int port, string head)
    {
        using TcpClient client = new();
        using CancellationTokenSource wait = new(_Wait);
        await client.ConnectAsync(IPAddress.Loopback, port, wait.Token).ConfigureAwait(false);
        NetworkStream stream = client.GetStream();
        byte[] request = Encoding.ASCII.GetBytes(head);
        await stream.WriteAsync(request, wait.Token).ConfigureAwait(false);
        byte[] buffer = new byte[256];
        int filled = 0;

        // Read until the status line is complete: "HTTP/1.1 400 ...\r\n".
        while (filled < buffer.Length)
        {
            int read;
            try
            {
                read = await stream.ReadAsync(buffer.AsMemory(filled), wait.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException exception)
            {
                throw new TimeoutException("No status line within five seconds.", exception);
            }

            if (read == 0)
            {
                break;
            }

            filled += read;
            if (Array.IndexOf(buffer, (byte)'\n', 0, filled) >= 0)
            {
                break;
            }
        }

        string line = Encoding.ASCII.GetString(buffer, 0, filled);
        return int.Parse(line.AsSpan(9, 3), NumberStyles.None, CultureInfo.InvariantCulture);
    }

    /// <summary>Opens a connection, lets <paramref name="send"/> write the request (with pauses where a test needs
    /// them), and reads
    /// one answer: the head and a body of the stated <c>Content-Length</c>.</summary>
    /// <param name="port">The loopback port.</param>
    /// <param name="send">Writes the request; it may pause between writes.</param>
    /// <param name="wait">How long the whole exchange may take.</param>
    /// <returns>The status code and the body text.</returns>
    /// <exception cref="TimeoutException">No complete answer within <paramref name="wait"/>.</exception>
    public static async Task<(int Status, string Body)> ExchangeAsync(int port, Func<Stream, CancellationToken,
        Task> send, TimeSpan wait)
    {
        using TcpClient client = new();
        using CancellationTokenSource timeout = new(wait);
        await client.ConnectAsync(IPAddress.Loopback, port, timeout.Token).ConfigureAwait(false);
        NetworkStream stream = client.GetStream();

        // The writer may still be pausing when the server answers early; the answer is read in parallel.
        Task sending = Task.Run(async () =>
        {
            try
            {
                await send(stream, timeout.Token).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is IOException
                or OperationCanceledException
                or ObjectDisposedException)
            {
                // The server closed the connection while the test still wrote: the answer decides.
            }
        });
        List<byte> received = [];
        byte[] buffer = new byte[16 * 1_024];
        int headEnd = -1;
        int contentLength = 0;
        bool chunked = false;
        try
        {
            while (headEnd < 0 || (chunked
                ? !_ChunksEnded(received, headEnd)
                : received.Count < headEnd + contentLength))
            {
                int read = await stream.ReadAsync(buffer, timeout.Token).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }

                received.AddRange(buffer.AsSpan(0, read));
                if (headEnd < 0 && _HeadEnd(received) is { } end)
                {
                    headEnd = end;
                    string headText = Encoding.ASCII.GetString([.. received.Take(end)]);
                    contentLength = _ContentLength(headText);
                    chunked = headText.Contains("Transfer-Encoding: chunked", StringComparison.OrdinalIgnoreCase);
                }
            }
        }
        catch (OperationCanceledException exception)
        {
            throw new TimeoutException("No complete answer in time.", exception);
        }

        client.Close();
        await sending.ConfigureAwait(false);
        string text = Encoding.UTF8.GetString([.. received]);
        int status = int.Parse(text.AsSpan(9, 3), NumberStyles.None, CultureInfo.InvariantCulture);
        string body = headEnd < 0
            ? string.Empty
            : text[headEnd..];
        return (status, chunked ? _Dechunk(body) : body);
    }

    /// <summary>Whether a chunked body after <paramref name="headEnd"/> ended with its zero chunk.</summary>
    /// <param name="received">The bytes so far.</param>
    /// <param name="headEnd">Where the body starts.</param>
    /// <returns><see langword="true"/> when the last chunk arrived.</returns>
    private static bool _ChunksEnded(List<byte> received, int headEnd) =>
        Encoding.ASCII.GetString([.. received.Skip(headEnd)]).Contains("0\r\n\r\n", StringComparison.Ordinal);

    /// <summary>The body of a chunked text.</summary>
    /// <param name="chunked">The chunked text.</param>
    /// <returns>The joined chunks.</returns>
    private static string _Dechunk(string chunked)
    {
        StringBuilder body = new();
        int position = 0;
        while (position < chunked.Length)
        {
            int lineEnd = chunked.IndexOf("\r\n", position, StringComparison.Ordinal);
            int size = int.Parse(chunked.AsSpan(position, lineEnd - position), NumberStyles.HexNumber, CultureInfo
                .InvariantCulture);
            if (size == 0)
            {
                break;
            }

            _ = body.Append(chunked, lineEnd + 2, size);
            position = lineEnd + 2 + size + 2;
        }

        return body.ToString();
    }

    /// <summary>The index after the blank line that ends the head, or null.</summary>
    /// <param name="received">The bytes so far.</param>
    /// <returns>The index, or null.</returns>
    private static int? _HeadEnd(List<byte> received)
    {
        for (int index = 3; index < received.Count; index++)
        {
            if (received[index - 3] == '\r' && received[index - 2] == '\n' && received[index - 1] == '\r' && received[index]
                == '\n')
            {
                return index + 1;
            }
        }

        return null;
    }

    /// <summary>The Content-Length of a head, 0 when absent.</summary>
    /// <param name="head">The head.</param>
    /// <returns>The length.</returns>
    private static int _ContentLength(string head)
    {
        foreach (string line in head.Split("\r\n"))
        {
            if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
            {
                return int.Parse(line.AsSpan(15).Trim(), NumberStyles.None, CultureInfo.InvariantCulture);
            }
        }

        return 0;
    }
}
