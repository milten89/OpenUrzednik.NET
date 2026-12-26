using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

#if !NET
using OpenUrzednik.MF.WhiteList.FlatFile;
#endif

namespace OpenUrzednik.Benchmarks.Components;

/// <summary>
/// A minimal HTTP/1.1 server on a loopback port that serves one payload from memory at <c>/payload.bin</c>, so the download benchmark
/// measures the client side only and never touches the ministry's host. It listens on port 0, so the operating system picks a free
/// port and the server holds it from the start: no probe, no race with other processes. It answers <c>GET /payload.bin</c> with 200 and
/// anything else with 404, and keeps connections alive, as <see cref="HttpClient"/> expects.
/// </summary>
internal sealed class LocalFileServer : IDisposable
{
    internal const string PayloadName = "payload.bin";

    private const int Chunk = 256 * 1024;
    private const int MaxHeadLength = 16 * 1024;

    private static readonly byte[] HeadEnd = [(byte)'\r', (byte)'\n', (byte)'\r', (byte)'\n'];
    private static readonly byte[] NotFound = Encoding.ASCII.GetBytes("HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\n\r\n");

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly ConcurrentDictionary<TcpClient, byte> _clients = new();
    private readonly byte[] _payload;
    private readonly byte[] _payloadHead;
    private readonly Task _loop;

    internal LocalFileServer(byte[] payload)
    {
        _payload = payload;
        _payloadHead = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/x-7z-compressed\r\nContent-Length: "
            + payload.Length.ToString(CultureInfo.InvariantCulture) + "\r\n\r\n");
        _listener.Start();
        var port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        BaseAddress = new Uri("http://127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture) + "/");
        _loop = Task.Run(AcceptAsync);
    }

    internal Uri BaseAddress { get; }

    internal Uri PayloadAddress => new(BaseAddress, PayloadName);

    public void Dispose()
    {
        _listener.Stop();
        // TcpListener is IDisposable on .NET only; Stop() already closed the socket, so this just releases the rest where there is more.
        (_listener as IDisposable)?.Dispose();
        foreach (var client in _clients.Keys)
            client.Close();
        try
        {
            _loop.Wait(TimeSpan.FromSeconds(5));
        }
        catch (AggregateException)
        {
            // The accept loop ends with the listener's exception once it stops.
        }
    }

    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP003:Dispose previous before re-assigning", Justification = "Each accepted client goes to its own ServeAsync, which closes it; the variable only carries it there.")]
    private async Task AcceptAsync()
    {
        while (true)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync().ConfigureAwait(false);
            }
            catch (SocketException)
            {
                return;
            }
            catch (ObjectDisposedException)
            {
                return;
            }

            _clients.TryAdd(client, 0);
            _ = Task.Run(() => ServeAsync(client));
        }
    }

    // Answers the requests of one connection until the client closes it.
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP007:Don't dispose injected", Justification = "AcceptAsync hands each accepted client to its ServeAsync, which closes it.")]
    private async Task ServeAsync(TcpClient client)
    {
        try
        {
            using (client)
            {
                client.NoDelay = true;
                using var stream = client.GetStream();
                var buffer = new byte[MaxHeadLength];
                var filled = 0;
                while (true)
                {
                    (var headLength, filled) = await ReadHeadAsync(stream, buffer, filled).ConfigureAwait(false);
                    if (headLength < 0)
                        return;
                    var requestLine = Encoding.ASCII.GetString(buffer, 0, Array.IndexOf(buffer, (byte)'\r', 0, headLength));
                    await RespondAsync(stream, requestLine).ConfigureAwait(false);

                    // A GET has no body: whatever follows the head is the start of the next request.
                    filled = Shift(buffer, headLength, filled);
                }
            }
        }
        catch (IOException)
        {
            // The client went away.
        }
        catch (SocketException)
        {
            // The client went away.
        }
        catch (ObjectDisposedException)
        {
            // The server stopped.
        }
        finally
        {
            _clients.TryRemove(client, out _);
        }
    }

    private async Task RespondAsync(NetworkStream stream, string requestLine)
    {
        if (!requestLine.StartsWith("GET /" + PayloadName + " ", StringComparison.Ordinal))
        {
            await stream.WriteAsync(NotFound.AsMemory(), CancellationToken.None).ConfigureAwait(false);
            return;
        }

        await stream.WriteAsync(_payloadHead.AsMemory(), CancellationToken.None).ConfigureAwait(false);
        for (var offset = 0; offset < _payload.Length; offset += Chunk)
            await stream.WriteAsync(_payload.AsMemory(offset, Math.Min(Chunk, _payload.Length - offset)), CancellationToken.None).ConfigureAwait(false);
    }

    // Reads until the buffer holds a whole request head. Returns the head's length (up to and including the blank line), or -1 when
    // the client closed the connection between requests, and how many bytes the buffer now holds.
    private static async Task<(int HeadLength, int Filled)> ReadHeadAsync(NetworkStream stream, byte[] buffer, int filled)
    {
        while (true)
        {
            var end = IndexOf(buffer, filled, HeadEnd);
            if (end >= 0)
                return (end + HeadEnd.Length, filled);
            if (filled == buffer.Length)
                throw new IOException("The request head is longer than " + MaxHeadLength.ToString(CultureInfo.InvariantCulture) + " bytes.");
            var read = await stream.ReadAsync(buffer.AsMemory(filled), CancellationToken.None).ConfigureAwait(false);
            if (read == 0)
                return (-1, filled);
            filled += read;
        }
    }

    // Moves the bytes after the handled head to the start of the buffer; returns how many there are.
    private static int Shift(byte[] buffer, int headLength, int filled)
    {
        var rest = filled - headLength;
        Buffer.BlockCopy(buffer, headLength, buffer, 0, rest);
        return rest;
    }

    private static int IndexOf(byte[] buffer, int length, byte[] value)
    {
        for (var i = 0; i + value.Length <= length; i++)
        {
            if (buffer.AsSpan(i, value.Length).SequenceEqual(value))
                return i;
        }

        return -1;
    }
}
