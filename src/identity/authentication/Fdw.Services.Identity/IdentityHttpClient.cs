using Fdw.Services.Outbound;
using Microsoft.Extensions.DependencyInjection;

namespace Fdw.Services.Identity;

/// <summary>
/// The named <c>HttpClient</c> every identity mechanism uses to reach its OAuth 2.0 token endpoint.
/// </summary>
/// <remarks>
/// Registered through <c>IHttpClientFactory</c> rather than constructed per service so that socket
/// handlers are pooled and recycled. A service that news up its own <c>HttpClient</c> per identity
/// either exhausts sockets or pins stale DNS, and the identity provider is exactly the dependency
/// that must not become the reason outbound calls stop working.
/// </remarks>
public static class IdentityHttpClient
{
    /// <summary>The name this client is registered and resolved under.</summary>
    public const string Name = "Fdw.Identity.OAuth2";

    /// <summary>
    /// Registers the named client, idempotently — every identity option calls this, and a deployment
    /// running several mechanisms must not end up with competing registrations.
    /// </summary>
    /// <param name="services">The service collection to register into.</param>
    public static void Register(IServiceCollection services)
        => services
            .AddHttpClient(Name, client => client.Timeout = IdentityServiceTypes.TokenEndpointTimeout)
            .ConfigurePrimaryHttpMessageHandler(provider => OutboundAddressHandlers.Create(provider.GetRequiredService<IOutboundAddressPolicy>()));
}
