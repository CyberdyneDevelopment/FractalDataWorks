using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.MessageLogging;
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
using Microsoft.Extensions.Http;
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

        RegisterApiHttpClientServices(services);
        services.AddHttpClient(clientName);
        services.AddOptions<HttpClientFactoryOptions>(clientName)
            .Configure<IServiceProvider>((options, sp) => ConfigureApiHttpClient(options, clientName, sp));

        return services;
    }

    /// <summary>
    /// Registers what every API HTTP client needs, whether its name is registered at start or chosen at runtime: the HTTP client
    /// factory, the bearer-token handler and the authentication context accessor the endpoint read elevates on.
    /// </summary>
    /// <param name="services">The service collection.</param>
    public static void RegisterApiHttpClientServices(IServiceCollection services)
    {
        // Why here: ResolveEndpoint elevates to system context to read the connection, so this client
        // needs the accessor and must not depend on some other domain having registered it. TryAdd
        // follows the current pattern (five other domains do the same) but is a stopgap, not the
        // design: which single place owns the ambient accessor is open under board item
        // auth-accessor-owned-by-leaf, and this line moves with the others when that lands.
        services.TryAddSingleton<IAuthenticationContextAccessor, AuthenticationContextAccessor>();
        services.TryAddTransient<BearerTokenHandler>();
        services.AddHttpClient();
    }

    /// <summary>
    /// Configures the named HTTP client options of an API client sent over the HTTP connection <paramref name="connectionName"/>: the base
    /// address that connection declares, read on each CreateClient, the allowed-address primary handler and the bearer-token handler in front of it.
    /// </summary>
    /// <param name="options">The options of the named client.</param>
    /// <param name="connectionName">The HTTP connection whose address the client is sent to.</param>
    /// <param name="services">The service provider the endpoint is read through.</param>
    /// <remarks>
    /// <see cref="AddApiHttpClient"/> configures its client through this, and so does any client whose connection is chosen at runtime, so both
    /// carry the same address and the same handlers.
    /// </remarks>
    public static void ConfigureApiHttpClient(HttpClientFactoryOptions options, string connectionName, IServiceProvider services)
    {
        options.HttpClientActions.Add(client =>
        {
            var declared = ReadEndpoint(connectionName, services);

            if (declared.IsNone)
            {
                ApiEndpointLog<HttpConnectionConfigurationBase>.EndpointNotDeclared(Logger(services), connectionName);
                return;
            }

            if (declared.HasSucceeded(out var httpRead) && httpRead is { } http)
                client.BaseAddress = new Uri(http.BaseUrl);

            // Ended here (FDW-10710): this action answers nobody, and an exception from it would stop the host's endpoint mapping. The client gets no base address.
            declared.LogAndEnd(reason => ApiEndpointLog<HttpConnectionConfigurationBase>.EndpointNotRead(Logger(services), connectionName, reason.Message));
        });

        // Why the primary handler is the allowed-address handler (FDW-9298): the base address is whatever the stored Http connection row states, and this client attaches
        // the host's bearer token, so a row stored before FDW-9221's list, or written by a path its gate does not cover, would send the token to any address. The handler
        // checks every request and every connection against AllowedOutboundAddresses and refuses before a socket is opened; the bearer handler stays in front of it.
        options.HttpMessageHandlerBuilderActions.Add(builder =>
            builder.PrimaryHandler = OutboundAddressHandlers.Create(builder.Services.GetRequiredService<IOutboundAddressPolicy>()));
        options.HttpMessageHandlerBuilderActions.Add(builder =>
            builder.AdditionalHandlers.Add(builder.Services.GetRequiredService<BearerTokenHandler>()));
    }

    /// <summary>
    /// Reads the address the platform's HTTP connection <paramref name="connectionName"/> declares, as a client sent over it would be given it.
    /// </summary>
    /// <param name="connectionName">The HTTP connection's name.</param>
    /// <param name="services">The service provider the connection is read through.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>
    /// The declared base URL with its slot placeholders filled, or a failure with its message when the platform has no connection of that name,
    /// when the connection is not an Http connection, when it states no address, or when a placeholder it states cannot be filled.
    /// </returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<string>> ReadDeclaredEndpoint(string connectionName, IServiceProvider services, CancellationToken cancellationToken = default)
    {
        var logger = Logger(services);
        if (services.GetService(typeof(IConnectionConfigurationProvider)) is not IPlatformOwnedReader<IConnectionImplementationConfiguration> connections)
            return Failure.From(ApiEndpointLog<HttpConnectionConfigurationBase>.EndpointNotDeclared(logger, connectionName));

        Result<IConnectionImplementationConfiguration> read;
        using (new SystemAuthenticationContextScope(services.GetRequiredService<IAuthenticationContextAccessor>()))
        {
            read = await connections.GetPlatformOwned(connectionName, cancellationToken).ConfigureAwait(false);
        }

        // A read that failed says why with its own code; only a read that answered with no connection is reported as a missing one.
        // On the unions that is a None: GetPlatformOwned answers one for a name the platform does not hold.
        if (!read.IsSuccess && !read.IsNone)
            return read.PassUp<string>();

        if (!read.HasSucceeded(out var readValue) || readValue is not { } connection)
            return Failure.From(ApiEndpointLog<HttpConnectionConfigurationBase>.EndpointConnectionMissing(logger, connectionName, string.Empty));

        if (connection is not HttpConnectionConfigurationBase http)
            return Failure.From(ApiEndpointLog<HttpConnectionConfigurationBase>.EndpointConnectionNotHttp(logger, connectionName, connection.Implementation));

        if (string.IsNullOrWhiteSpace(http.BaseUrl))
            return Failure.From(ApiEndpointLog<HttpConnectionConfigurationBase>.EndpointNotDeclared(logger, connectionName));

        var filled = SlotPlaceholderFilling.FillOnACopy(http, services.GetService<ISlotValues>(), connectionName, nameof(ApiEndpointRegistration), logger);
        if (filled.IsCancelled)
            return filled.PassUp<string>();

        return !filled.HasSucceeded(out var filledValue) || filledValue is not { } address
            ? filled.Caused(ApiEndpointLog<HttpConnectionConfigurationBase>.EndpointNotFilled(logger, connectionName, filled.CurrentMessage ?? string.Empty)).PassUp<string>()
            : Result<string>.Succeeded(address.BaseUrl);
    }

    /// <summary>
    /// Resolves the base address declared for <paramref name="clientName"/> by the platform's HTTP connection of
    /// that name (the row a platform tenant owns, never a tenant's), or a None when none is declared.
    /// </summary>
    /// <param name="clientName">The API client's name.</param>
    /// <param name="services">The scope resolving this client.</param>
    /// <returns>
    /// The declared base URL with its slot placeholders filled; a None when nothing declares one; or the failure when it could not be read, or when it states a
    /// placeholder that cannot be filled.
    /// </returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="clientName"/> is empty.</exception>
    /// <remarks>
    /// None stays a real answer. A host registers a client for every package it references and calls a
    /// few — reference-api registers around thirty-five and uses two — so requiring an endpoint for each
    /// would mean declaring URLs nobody resolves, and the only way to satisfy that is to invent them.
    /// None means "nothing declares one" and the caller reports it through EndpointNotDeclared; no
    /// endpoint is ever invented.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Result<string> ResolveEndpoint(string clientName, IServiceProvider? services = null)
    {
        if (string.IsNullOrEmpty(clientName)) throw new ArgumentException("A client name is required.", nameof(clientName));

        var declared = ReadEndpoint(clientName, services);
        return declared.HasSucceeded(out var httpRead) && httpRead is { } http
            ? Result<string>.Succeeded(http.BaseUrl)
            : declared.PassUp<string>();
    }

    // The HTTP connection that declares the client's endpoint, its slot placeholders filled on a copy; a None when nothing declares one; a failure when it
    // cannot be read or filled.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static Result<HttpConnectionConfigurationBase> ReadEndpoint(string clientName, IServiceProvider? services)
    {
        // The connection provider is asked for the platform's own read (FDW-9322): the one object is both the domain provider and an IPlatformOwnedReader, which every provider
        // of this framework is. A provider that is not one cannot say which row is the platform's, so it declares nothing.
        if (services?.GetService(typeof(IConnectionConfigurationProvider)) is not IPlatformOwnedReader<IConnectionImplementationConfiguration> connections)
            return Result<HttpConnectionConfigurationBase>.NoValue();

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

        // A read that failed is not a client nothing declares (FDW-10710).
        if (!result.IsSuccess && !result.IsNone)
            return result.PassUp<HttpConnectionConfigurationBase>();

        // A connection of another kind under this name declares something else, not an endpoint.
        // A read through the domain is already dispatched, so what comes back IS the implementation.
        if (!result.HasSucceeded(out var resultValue) || resultValue is not HttpConnectionConfigurationBase http || string.IsNullOrWhiteSpace(http.BaseUrl))
            return Result<HttpConnectionConfigurationBase>.NoValue();

        // Why here (FDW-8433): this reads the row's address itself and builds no connection, so it fills the placeholders the row states.
        return SlotPlaceholderFilling.FillOnACopy(
            http, services.GetService<ISlotValues>(), clientName, nameof(ApiEndpointRegistration), Logger(services));
    }

    // A static class owns no logger, so the lines belong to the connection that declares the endpoint; their category stays this class.
    private static ILogger<HttpConnectionConfigurationBase> Logger(IServiceProvider services)
        => services.GetService<ILoggerFactory>() is ILoggerFactory factory
            ? factory.CreateLogger(typeof(ApiEndpointRegistration)).ForOwner<HttpConnectionConfigurationBase>()
            : NullLogger<HttpConnectionConfigurationBase>.Instance;
}
