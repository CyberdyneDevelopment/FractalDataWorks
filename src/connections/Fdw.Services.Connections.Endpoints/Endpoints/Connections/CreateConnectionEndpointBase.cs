using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Outbound;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Endpoints.Logging;
using Fdw.Services.Settings;
using Fdw.Web.RestEndpoints.Crud;
using Fdw.Web.RestEndpoints.Security;
using Microsoft.AspNetCore.Http;
using Fdw.Services.Connections.Clients.Models;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.Endpoints;

/// <summary>
/// Generic base endpoint for creating a new connection configuration, for any connection type.
/// Builds the implementation configuration and saves it through the connection provider in ONE call.
/// </summary>
/// <remarks>
/// There is no second record to compose. The domain row is four columns the provider writes itself from
/// Save's domain/implementation/name arguments, so the implementation configuration this endpoint builds is
/// the whole of what an endpoint has to supply. The provider reads <c>Implementation</c>, resolves the
/// provider registered for it, and that provider writes the row and everything under it — so the endpoint
/// never holds an implementation provider, and the connection type stays invisible to the machinery.
///
/// Which connection type is being created comes from <see cref="CreateConnectionRequest.ServiceType"/>,
/// resolved via <c>ConnectionTypes.ByName(...)</c> — the same registry every other connection
/// capability comes from — whose <see cref="IConnectionType.EndpointBehavior"/> binds the body into the
/// type's own configuration. Never a cast and never a switch on the type name, so a type with no endpoint
/// code of its own can still be created. One concrete subclass per host is enough; it exists only to give FastEndpoints a
/// route via <c>ConfigureEndpoint</c>, since nothing else here varies by connection type any more.
/// </remarks>
public abstract class CreateConnectionEndpointBase : CrudCreateEndpointBase<CreateConnectionRequest, ConnectionDetailDto>
{
    private readonly IConnectionConfigurationProvider _connectionProvider;

    /// <summary>Initializes a new instance of the <see cref="CreateConnectionEndpointBase"/> class.</summary>
    /// <remarks>
    /// Creating a connection discovers nothing. It used to run the connection's schema discovery straight
    /// away when a schema service was supplied (no reference host supplied one) and dropped any failure;
    /// discovery is now something a person asks for, when they create or refresh a data store.
    /// </remarks>
    protected CreateConnectionEndpointBase(ILogger<CreateConnectionEndpointBase> logger, IConnectionConfigurationProvider connectionProvider) : base(logger)
    {
        _connectionProvider = connectionProvider;
    }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "connections";

    /// <summary>Returns the connection name from the create request.</summary>
    protected override string GetResourceName(CreateConnectionRequest request) => request.Name;

    /// <summary>Checks whether a connection with the requested name already exists.</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<bool>> CheckExists(CreateConnectionRequest request, CancellationToken ct)
    {
        var existingResult = await _connectionProvider.Get(request.Name, ct).ConfigureAwait(false);
        return !existingResult.HasSucceeded(out var existing) ? existingResult.PassUp<bool>() : Result<bool>.Succeeded(existing is not null);
    }

    // Health checking is common to every connection type, so it is set here rather than in each type's CreateConfiguration --
    // the same place the update endpoint sets it. A flag the request leaves out takes the caller's tenant's setting (FDW-3580).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> ApplyHealthCheck(
        IConnectionImplementationConfiguration connection, CreateConnectionRequest request, Lazy<IEffectiveSettingsProvider> settings, Guid? tenantId,
        CancellationToken ct)
    {
        var enabled = await InstanceDefault.Resolve(
            request.HealthCheckEnabled, settings, DefaultValueSettings.DefaultConnectionHealthCheckEnabled, tenantId, "connection", request.Name,
            nameof(request.HealthCheckEnabled), Logger, ct).ConfigureAwait(false);
        if (!enabled.HasSucceeded(out var enabledValue))
        {
            return enabled.PassUp();
        }

        var onStartup = await InstanceDefault.Resolve(
            request.HealthCheckOnStartup, settings, DefaultValueSettings.DefaultConnectionHealthCheckOnStartup, tenantId, "connection", request.Name,
            nameof(request.HealthCheckOnStartup), Logger, ct).ConfigureAwait(false);
        if (!onStartup.HasSucceeded(out var onStartupValue))
        {
            return onStartup.PassUp();
        }

        connection.HealthCheckEnabled = enabledValue;
        connection.HealthCheckOnStartup = onStartupValue;
        connection.HealthCheckIntervalSeconds = request.HealthCheckIntervalSeconds;
        return connection.HealthCheckEnabled && !connection.HealthCheckOnStartup && connection.HealthCheckIntervalSeconds is null
            ? Failure.From(ConnectionEndpointLog<CrudCreateEndpointBase<CreateConnectionRequest, ConnectionDetailDto>>.HealthCheckEnabledWithoutTrigger(Logger, request.Name))
            : Result.Succeeded();
    }

    // The organization is the request's own, whatever the configuration body carried: a connection is given to an organization by a caller whose right in it was asked for (FDW-9999).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Admit(
        IConnectionType connectionType, IConnectionImplementationConfiguration connection, CreateConnectionRequest request, Guid? tenantId, CancellationToken ct)
    {
        connection.OrganizationId = request.OrganizationId;
        var asHost = HostIdentityGate.Admit(connectionType, connection, Resolve<ISystemRoleConfiguration>().IsPlatformAdmin(User), Logger);
        if (!asHost.IsSuccess || request.OrganizationId is not { } organizationId)
            return asHost;

        return tenantId is { } actingIn
            ? await Resolve<ConnectionOwner>().MayMakeIn(request.Name, actingIn, organizationId, ct).ConfigureAwait(false)
            : Failure.From(ConnectionEndpointLog<CrudCreateEndpointBase<CreateConnectionRequest, ConnectionDetailDto>>.ConnectionOrganizationWithoutTenant(Logger, request.Name, organizationId));
    }

    /// <summary>Builds the connection's implementation configuration and saves it through the provider.</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<ConnectionDetailDto>> Create(CreateConnectionRequest request, CancellationToken ct)
    {
        // Whoever creates the connection states its discovery option, and it must be one the connection
        // type offers; nothing defaults it. Checked here rather than in a validator so every host that
        // uses this endpoint enforces it.
        var connectionType = ConnectionTypes.ByName(request.ServiceType);
        if (ReferenceEquals(connectionType, ConnectionTypes.NotFound))
        {
            return Failure.From(ConnectionEndpointLog<CrudCreateEndpointBase<CreateConnectionRequest, ConnectionDetailDto>>.ConnectionTypeNotFound(Logger, request.ServiceType));
        }

        var offered = connectionType.SupportedDiscoveryTypes;
        if (!offered.Any(option => string.Equals(option.Name, request.SchemaDiscovery, StringComparison.Ordinal)))
        {
            return SchemaDiscoveryRefusal.NotOffered<ConnectionDetailDto>(
                Logger, request.Name, request.SchemaDiscovery, request.ServiceType, offered.Select(option => option.Name));
        }

        // What the request leaves out takes the caller's tenant's setting (FDW-3580): "in configuration and not hardcoded".
        var settings = Resolve<Lazy<IEffectiveSettingsProvider>>();
        var tenantId = new ClaimsPrincipalAuthenticationContext(User).ActiveTenantId;
        var body = await ConnectionCreateDefaults.Fill(
            ConnectionRequestBody.ForCreate(request), connectionType.EndpointBehavior, connectionType, settings, tenantId, request.Name, Logger, ct).ConfigureAwait(false);
        if (!body.HasSucceeded(out var bodyValue))
        {
            return body.PassUp<ConnectionDetailDto>();
        }

        var bound = connectionType.EndpointBehavior.Bind(bodyValue, Logger);
        if (!bound.HasSucceeded(out var boundValue))
        {
            return bound.PassUp<ConnectionDetailDto>();
        }

        var connection = boundValue!;
        connection.SchemaDiscovery = request.SchemaDiscovery;

        // A connection that acts as the host reaches what the host reaches; only a platform administrator may make one. The organization the request states is one the caller may
        // write connections in.
        var admitted = await Admit(connectionType, connection, request, tenantId, ct).ConfigureAwait(false);
        if (!admitted.IsSuccess)
        {
            return admitted.PassUp<ConnectionDetailDto>();
        }

        // A connection that calls an address a caller stated is saved only when the platform administrator allows that address (FDW-9221).
        var reachable = await OutboundAddressGate.Admit(connectionType, connection, Resolve<IOutboundAddressPolicy>(), Logger, ct).ConfigureAwait(false);
        if (!reachable.IsSuccess)
        {
            return reachable.PassUp<ConnectionDetailDto>();
        }

        var health = await ApplyHealthCheck(connection, request, settings, tenantId, ct).ConfigureAwait(false);
        if (!health.IsSuccess)
        {
            return health.PassUp<ConnectionDetailDto>();
        }

        // Where a connection's credentials are stored is the server's choice, and their values arrive write-only: refuse
        // a request that names a secret, then store the values it sent and point the connection at them (FDW-1086). A
        // platform administrator alone may instead name a secret manager and secrets that something else keeps (FDW-1327).
        // Last before the save, so no refusal after it can leave stored secrets behind.
        var credentials = await ConnectionCredentialStore.Prepare(
            connectionType, before: null, connection, request.Credentials, Resolve<ISystemRoleConfiguration>().IsPlatformAdmin(User),
            HttpContext.RequestServices, Logger, ct).ConfigureAwait(false);
        if (!credentials.HasSucceeded(out var credentialsValue))
        {
            return credentials.PassUp<ConnectionDetailDto>();
        }

        // Whoever stated an external credential reference is kept with the connection, so it is read when the connection is opened (FDW-9302); the stamp
        // a request body carries is replaced, so a caller cannot state it.
        var stamped = ConnectionCredentialStore.Stamp(
            request.Name, connectionType, before: null, beforeStatedBy: null, connection, statedByRequest: true,
            Resolve<ISystemRoleConfiguration>().IsPlatformAdmin(User), SecretReferenceRoute.CallerId(User), Logger);
        if (!stamped.IsSuccess)
        {
            await ConnectionCredentialStore.Retire(
                credentialsValue!.Written, request.Name, HttpContext.RequestServices, Logger, ct).ConfigureAwait(false);
            return stamped.PassUp<ConnectionDetailDto>();
        }

        // Name, Domain and Implementation are not set on the record: Save stamps them from its own
        // arguments, and the implementation row does not persist them -- they belong to the domain row,
        // whose Id Save stamps back onto this instance.
        var connectionSave = await _connectionProvider.Create(connection, "Connection", request.ServiceType, request.Name, ct).ConfigureAwait(false);
        if (!connectionSave.IsSuccess)
        {
            // The connection was not saved, so nothing names the secrets just written.
            await ConnectionCredentialStore.Retire(
                credentialsValue!.Written, request.Name, HttpContext.RequestServices, Logger, ct).ConfigureAwait(false);
            return connectionSave.PassUp<ConnectionDetailDto>();
        }

        var detail = ConnectionDetailMapper.Map(connectionType, connection, Logger);
        if (!detail.HasSucceeded(out var detailValue))
        {
            return detail;
        }

        var created = detailValue!;
        created.CreatedAt = DateTimeOffset.UtcNow;
        created.UpdatedAt = DateTimeOffset.UtcNow;
        created.SchemaDiscovery = SchemaDiscoveryTypeInfo.Of(connection.SchemaDiscovery);
        return detail;
    }

    /// <summary>Sends a 201 Created response with the connection detail.</summary>
    protected override Task SendCreatedResponse(ConnectionDetailDto detail, CancellationToken ct)
    {
        return Send.ResponseAsync(detail, 201, ct);
    }
}
