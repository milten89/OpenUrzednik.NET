using System.Net;
using System.Net.Sockets;

namespace OpenUrzednik.Benchmarks.Components;

/// <summary>
/// A local <see cref="HttpListener"/> on a free loopback port that serves one payload from memory at <c>/payload.bin</c>, so the
/// download benchmark measures the client side only and never touches the ministry's host.
/// </summary>
internal sealed class LocalFileServer : IDisposable
{
    internal const string PayloadName = "payload.bin";

    // HttpListener can't bind port 0, so a free port is probed first; another process can take it before the bind, so the bind is
    // retried on a new port.
    private const int BindAttempts = 10;

    private readonly HttpListener _listener;
    private readonly byte[] _payload;
    private readonly Task _loop;

    internal LocalFileServer(byte[] payload)
    {
        _payload = payload;
        (_listener, BaseAddress) = Bind();
        _loop = Task.Run(ServeAsync);
    }

    internal Uri BaseAddress { get; }

    internal Uri PayloadAddress => new(BaseAddress, PayloadName);

    public void Dispose()
    {
        _listener.Stop();
        _listener.Close();
        try
        {
            _loop.Wait(TimeSpan.FromSeconds(5));
        }
        catch (AggregateException)
        {
            // The loop ends with the listener's exception once it stops.
        }
    }

    private static (HttpListener Listener, Uri BaseAddress) Bind()
    {
        for (var attempt = 1; ; attempt++)
        {
            var address = new Uri("http://localhost:" + FreePort().ToString(System.Globalization.CultureInfo.InvariantCulture) + "/");
            var listener = new HttpListener();
            listener.Prefixes.Add(address.ToString());
            try
            {
                listener.Start();
                return (listener, address);
            }
            catch (HttpListenerException)
            {
                // The probed port was taken in between: try another one, up to BindAttempts.
                listener.Close();
                if (attempt == BindAttempts)
                    throw;
            }
        }
    }

    private static int FreePort()
    {
        using var probe = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        probe.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)probe.LocalEndPoint!).Port;
    }

    private async Task ServeAsync()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (HttpListenerException)
            {
                return;
            }
            catch (ObjectDisposedException)
            {
                return;
            }

            _ = Task.Run(() => RespondAsync(context));
        }
    }

    private async Task RespondAsync(HttpListenerContext context)
    {
        var response = context.Response;
        try
        {
            if (context.Request.Url?.AbsolutePath != "/" + PayloadName)
            {
                response.StatusCode = 404;
                return;
            }

            response.ContentType = "application/x-7z-compressed";
            response.ContentLength64 = _payload.Length;
            const int chunk = 256 * 1024;
            for (var offset = 0; offset < _payload.Length; offset += chunk)
                await response.OutputStream.WriteAsync(_payload, offset, Math.Min(chunk, _payload.Length - offset)).ConfigureAwait(false);
        }
        catch (HttpListenerException)
        {
            // The client went away.
        }
        catch (IOException)
        {
            // The client went away.
        }
        finally
        {
            try
            {
                response.Close();
            }
            catch (HttpListenerException)
            {
                // The client went away.
            }
            catch (ObjectDisposedException)
            {
                // The listener stopped.
            }
        }
    }
}
