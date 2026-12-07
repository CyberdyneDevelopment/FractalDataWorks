using System;
using System.Threading;
using Fdw.Results;
using Fdw.Services;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Http;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Outbound;
using Fdw.Web.Http.Authentication;
using Fdw.Web.Http.Authentication.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Web.Clients.Abstractions.Registration;

/// <summary>
/// Registers the named <see cref="System.Net.Http.HttpClient"/> that backs an API client, resolving its
/// base address from the HTTP connection declared under the same name.
/// </summary>
/// <remarks>
/// <para>
/// Why this is a standalone helper rather than a method on <c>ApiClientTypeBase</c>: three options
/// register a named API client from a DIFFERENT base — the session-state and health-monitor clients —
/// and each re-implemented the rule by hand and drifted, one of them omitting the bearer handler and
/// issuing unauthenticated requests. Registering an endpoint is a property of registering an API
/// client, not of a place in the type hierarchy.
/// </para>
/// <para>
/// Why it lives here rather than beside the bearer handler: an endpoint IS a connection, so resolving
/// one means reading the connection domain. <c>Fdw.Web.Http.Authentication</c> deliberately knows
/// nothing about connections, and the previous answer to that was an <c>IApiEndpointSource</c>
/// interface it declared for someone else to implement. Nobody did — it had zero implementations, so
/// every client registered here was handed out with no BaseAddress and every request failed with an
/// invalid URI. An interface whose only implementation is the one you are about to write is not an
/// abstraction, it is an indirection; this package already references both halves, so it does the work.
/// </para>
/// </remarks>
public static class ApiEndpointRegistration
{
    /// <summary>
    /// Registers the named HTTP client for <paramref name="clientName"/> with the base address declared
    /// for it, and attaches the bearer-token handler.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="clientName">The API client's name, which is also the connection's name.</param>
    /// <returns>The service collection.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="clientName"/> is empty.</exception>
    public static IServiceCollection AddApiHttpClient(
        this IServiceCollection services,
        string clientName)
    {
        if (string.IsNullOrEmpty(clientName)) throw new ArgumentException("A client name is required.", nameof(clientName));

        // Why here: ResolveEndpoint elevates to system context to read the connection, so this client
        // needs the accessor and must not depend on some other domain having registered it. TryAdd
        // follows the current pattern (five other domains do the same) but is a stopgap, not the
        // design: which single place owns the ambient accessor is open under board item
        // auth-accessor-owned-by-leaf, and this line moves with the others when that lands.
        services.TryAddSingleton<IAuthenticationContextAccessor, AuthenticationContextAccessor>();

        services.AddHttpClient(clientName, (sp, client) =>
        {
            var declared = ReadEndpoint(clientName, sp);

            if (declared is null)
            {
                ApiEndpointLog.EndpointNotDeclared(Logger(sp), clientName);
                return;
            }

            // A declared endpoint that could not be filled has been reported where it was read; the client gets no base address.
            if (declared is { IsSuccess: true, Value: { } http })
                client.BaseAddress = new Uri(http.BaseUrl);
        })
            // Why the primary handler is the allowed-address handler (FDW-9298): the base address is whatever the stored Http connection row states, and this client attaches
            // the host's bearer token, so a row stored before FDW-9221's list, or written by a path its gate does not cover, would send the token to any address. The handler
            // checks every request and every connection against AllowedOutboundAddresses and refuses before a socket is opened; the bearer handler stays in front of it.
            .ConfigurePrimaryHttpMessageHandler(sp => OutboundAddressHandlers.Create(sp.GetRequiredService<IOutboundAddressPolicy>()))
            .AddBearerTokenHandler();

        return services;
    }

    /// <summary>
    /// Resolves the base address declared for <paramref name="clientName"/> by the platform's HTTP connection of
    /// that name (the row a platform tenant owns, never a tenant's), or null when none is declared.
    /// </summary>
    /// <param name="clientName">The API client's name.</param>
    /// <param name="services">The scope resolving this client.</param>
    /// <returns>
    /// The declared base URL with its slot placeholders filled, or null when nothing declares one, or when it states a placeholder that cannot be filled (reported
    /// as an error).
    /// </returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="clientName"/> is empty.</exception>
    /// <remarks>
    /// Null stays a real answer. A host registers a client for every package it references and calls a
    /// few — reference-api registers around thirty-five and uses two — so requiring an endpoint for each
    /// would mean declaring URLs nobody resolves, and the only way to satisfy that is to invent them.
    /// Null means "nothing declares one" and the caller reports it through EndpointNotDeclared; no
    /// endpoint is ever invented.
    /// </remarks>
    public static string? ResolveEndpoint(string clientName, IServiceProvider? services = null)
    {
        if (string.IsNullOrEmpty(clientName)) throw new ArgumentException("A client name is required.", nameof(clientName));

        return ReadEndpoint(clientName, services) is { IsSuccess: true, Value: { } http } ? http.BaseUrl : null;
    }

    // The HTTP connection that declares the client's endpoint, its slot placeholders filled on a copy; null when nothing declares one; a failure, already logged,
    // when a declared one cannot be filled.
    private static IGenericResult<HttpConnectionConfigurationBase>? ReadEndpoint(string clientName, IServiceProvider? services)
    {
        // The connection provider is asked for the platform's own read (FDW-9322): the one object is both the domain provider and an IPlatformOwnedReader, which every provider
        // of this framework is. A provider that is not one cannot say which row is the platform's, so it declares nothing.
        if (services?.GetService(typeof(IConnectionConfigurationProvider)) is not IPlatformOwnedReader<IConnectionImplementationConfiguration> connections)
            return null;

        // Why sync-over-async: this runs inside AddHttpClient's configure delegate, which the factory
        // invokes per CreateClient and which has no asynchronous form. Keeping the throw contained
        // matters here — an exception from this delegate surfaces during MapFastEndpoints and takes
        // endpoint mapping down for the whole host rather than failing one client.
        // Why system context: where this host reaches another service is platform configuration, read
        // whenever a client is created -- while the pipeline is built, with no context at all, or
        // inside a request, as that caller. Neither is the identity to read it as; without elevating it
        // opened as the deny principal and resolved only because the endpoint rows happen to be shared.
        // Why the platform's own row (FDW-9322): the system context sees every tenant's rows, so a read by name would see a row a tenant created under a client's name beside
        // the platform's. This host states where it reaches its peers; a tenant does not, and its row of that name is neither read nor counted, so it can neither redirect
        // the call nor make the name ambiguous for everyone. A client the platform has not declared stays undeclared; no tenant's row stands in for it.
        using var systemScope = new SystemAuthenticationContextScope(services.GetRequiredService<IAuthenticationContextAccessor>());
#pragma warning disable VSTHRD002
        var result = connections.GetPlatformOwned(clientName, CancellationToken.None).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002

        // A connection of another kind under this name declares something else, not an endpoint.
        // A read through the domain is already dispatched, so what comes back IS the implementation.
        if (!result.IsSuccess || result.Value is not HttpConnectionConfigurationBase http || string.IsNullOrWhiteSpace(http.BaseUrl))
            return null;

        // Why here (FDW-8433): this reads the row's address itself and builds no connection, so it fills the placeholders the row states.
        var filled = SlotPlaceholderFilling.FillOnACopy(
            http, services.GetService<ISlotValues>(), clientName, nameof(ApiEndpointRegistration), Logger(services));
        if (filled.IsFailure)
            ApiEndpointLog.EndpointNotFilled(Logger(services), clientName, filled.CurrentMessage ?? string.Empty);

        return filled;
    }

    private static ILogger Logger(IServiceProvider services)
        => services.GetService<ILoggerFactory>() is ILoggerFactory factory
            ? factory.CreateLogger(typeof(ApiEndpointRegistration))
            : NullLogger.Instance;
}
