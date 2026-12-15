using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Fdw.Data.DataStores.Rest.Tests;

/// <summary>
/// A listener on the loopback address that answers every request with one body and counts the requests it receives, so a test can say whether an importer reached it.
/// </summary>
internal sealed class LocalSource : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly string _body;
    private readonly string _contentType;
    private readonly CancellationTokenSource _stop = new();
    private int _requests;

    /// <summary>Initializes a new instance of the <see cref="LocalSource"/> class and starts listening.</summary>
    /// <param name="body">What every request is answered with.</param>
    /// <param name="contentType">The content type of the answer.</param>
    public LocalSource(string body, string contentType)
    {
        _body = body;
        _contentType = contentType;
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        BaseAddress = new Uri($"http://127.0.0.1:{port}/");
        _listener.Prefixes.Add(BaseAddress.ToString());
        _listener.Start();
        _ = Task.Run(Serve);
    }

    /// <summary>Gets the address the listener answers at.</summary>
    public Uri BaseAddress { get; }

    /// <summary>Gets how many requests the listener has received.</summary>
    public int Requests => Volatile.Read(ref _requests);

    /// <inheritdoc />
    public void Dispose()
    {
        _stop.Cancel();
        _listener.Close();
        _stop.Dispose();
    }

    private async Task Serve()
    {
        while (!_stop.IsCancellationRequested)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException)
            {
                return;
            }

            _ = Interlocked.Increment(ref _requests);
            var bytes = Encoding.UTF8.GetBytes(_body);
            context.Response.ContentType = _contentType;
            context.Response.ContentLength64 = bytes.Length;
            if (!string.Equals(context.Request.HttpMethod, "HEAD", StringComparison.Ordinal))
                await context.Response.OutputStream.WriteAsync(bytes).ConfigureAwait(false);

            context.Response.Close();
        }
    }
}
