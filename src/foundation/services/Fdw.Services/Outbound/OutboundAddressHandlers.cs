using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;

namespace Fdw.Services.Outbound;

/// <summary>
/// Makes the message handler that lets a client call only the addresses the platform administrator allows (FDW-9221).
/// </summary>
/// <remarks>
/// The check runs where the host connects, so it judges what the host will call and not the text it was given. For every connection the
/// handler takes the scheme from the request and the host and port from the connect step, asks the <see cref="IOutboundAddressPolicy"/>,
/// resolves the host itself and connects only to an address it resolved in that step: what was checked is what is connected to, and the
/// driver never resolves the name a second time. A redirect is not followed (the client answers the 3xx), and no proxy is used, so nothing
/// else changes where the request goes. A request the list does not allow is not sent: the connect step throws
/// <see cref="OutboundAddressRefusedException"/> carrying the refusal's message.
/// </remarks>
public static class OutboundAddressHandlers
{
    /// <summary>
    /// The name of the request header a connection's client carries to state the connection's own address (FDW-9244).
    /// </summary>
    /// <remarks>
    /// The factory that builds a connection's client sets it last, to the connection's address. The handler reads it, removes it before the
    /// request is sent, and refuses a request whose scheme, host or port are not that address, so a path, a source address or a next link that names
    /// another host cannot take the connection's headers there. It must appear once, with an absolute address; otherwise the request is refused.
    /// </remarks>
    public const string BoundAddressHeader = "X-Fdw-Connection-Address";

    /// <summary>Makes a handler that calls only addresses the policy allows.</summary>
    /// <param name="policy">The platform administrator's list of allowed addresses.</param>
    /// <param name="clientCertificate">The certificate the client presents for mutual TLS, or <see langword="null"/> for none.</param>
    /// <returns>The handler, ready to be a client's primary handler; the caller owns it.</returns>
    /// <remarks>
    /// Two checks, both against the policy: the outer one refuses the request before anything is opened, with the refusal's own message; the
    /// inner one runs in the connect step on the address that is connected to, which a redirect or a second name resolution cannot change.
    /// </remarks>
    public static HttpMessageHandler Create(IOutboundAddressPolicy policy, X509Certificate2? clientCertificate = null)
    {
        var connecting = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false,
            ConnectCallback = (context, cancellationToken) => Connect(policy, context, cancellationToken),
        };

        if (clientCertificate is not null)
            connecting.SslOptions = new SslClientAuthenticationOptions { ClientCertificates = [clientCertificate] };

        return new AllowedAddressHandler(policy) { InnerHandler = connecting };
    }

    private sealed class AllowedAddressHandler : DelegatingHandler
    {
        private readonly IOutboundAddressPolicy _policy;

        internal AllowedAddressHandler(IOutboundAddressPolicy policy)
        {
            _policy = policy;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri is not { IsAbsoluteUri: true } requested)
                throw new OutboundAddressRefusedException("A request with no absolute address is refused: only an address the platform administrator allows is called.");

            if (request.Headers.TryGetValues(BoundAddressHeader, out var stated))
            {
                _ = request.Headers.Remove(BoundAddressHeader);
                var states = new List<string>(stated);
                if (states.Count != 1 || !Uri.TryCreate(states[0], UriKind.Absolute, out var connectionAddress))
                    throw new OutboundAddressRefusedException("A request that does not state its connection's address exactly once, as an absolute address, is refused.");

                var bound = _policy.CheckBound(connectionAddress, requested);
                if (bound.IsFailure)
                    throw new OutboundAddressRefusedException(bound);
            }

            var allowed = await _policy.Check(requested, cancellationToken).ConfigureAwait(false);
            if (!allowed.IsSuccess)
                throw new OutboundAddressRefusedException(allowed);

            return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async ValueTask<Stream> Connect(IOutboundAddressPolicy policy, SocketsHttpConnectionContext context, CancellationToken cancellationToken)
    {
        if (context.InitialRequestMessage?.RequestUri is not { } requested)
            throw new OutboundAddressRefusedException("A connection with no request to state its address is refused: only an address the platform administrator allows is called.");

        var address = new UriBuilder(requested.Scheme, context.DnsEndPoint.Host, context.DnsEndPoint.Port).Uri;
        var allowed = await policy.Check(address, cancellationToken).ConfigureAwait(false);
        if (!allowed.IsSuccess)
            throw new OutboundAddressRefusedException(allowed);

        var resolved = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, cancellationToken).ConfigureAwait(false);
        var failures = new List<Exception>();
        foreach (var resolvedAddress in resolved)
        {
            var socket = new Socket(resolvedAddress.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(new IPEndPoint(resolvedAddress, context.DnsEndPoint.Port), cancellationToken).ConfigureAwait(false);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (SocketException ex)
            {
                socket.Dispose();
                failures.Add(ex);
            }
        }

        throw new HttpRequestException(
            "The host could not connect to any address the allowed host resolved to.",
            failures.Count == 0 ? null : new AggregateException(failures));
    }
}
