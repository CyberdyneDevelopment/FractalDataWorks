using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Endpoints.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Web.RestEndpoints.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Connections.Endpoints;

/// <summary>Gives a connection to an organization, or to its tenant as a whole: <c>PATCH /connections/{Name}/organization</c> (FDW-10001).</summary>
/// <remarks>
/// <see cref="ConnectionOwner"/> decides whether the caller may: they hold <c>connections:write</c> where the connection is and where it goes. A connection that acts as the host is changed
/// by a platform administrator only, as every other change of one is (<see cref="HostIdentityGate"/>). Nothing else of the connection changes. Giving a connection to the organization it
/// belongs to already writes nothing.
/// </remarks>
public abstract class SetConnectionOrganizationEndpointBase : Endpoint<SetConnectionOrganizationRequest, ConnectionDetailDto>
{
    private readonly IConnectionConfigurationProvider _connections;
    private readonly IConnectionTenants _tenants;
    private readonly ConnectionOwner _owner;
    private readonly ISystemRoleConfiguration _systemRoles;
    private readonly ILogger<SetConnectionOrganizationEndpointBase> _logger;

    /// <summary>Initializes a new instance of the <see cref="SetConnectionOrganizationEndpointBase"/> class.</summary>
    /// <param name="connections">Reads and saves the connection.</param>
    /// <param name="tenants">Says which tenant the connection is in.</param>
    /// <param name="owner">Decides whether the caller may move the connection.</param>
    /// <param name="systemRoles">Says whether the caller is a platform administrator.</param>
    /// <param name="logger">The logger.</param>
    protected SetConnectionOrganizationEndpointBase(
        IConnectionConfigurationProvider connections,
        IConnectionTenants tenants,
        ConnectionOwner owner,
        ISystemRoleConfiguration systemRoles,
        ILogger<SetConnectionOrganizationEndpointBase>? logger = null)
    {
        _connections = connections;
        _tenants = tenants;
        _owner = owner;
        _systemRoles = systemRoles;
        _logger = logger ?? NullLogger<SetConnectionOrganizationEndpointBase>.Instance;
    }

    /// <inheritdoc/>
    public override void Configure()
    {
        Patch("/connections/{Name}/organization");
#if DEVELOP
        AllowAnonymous();
#else
        Policies("connections:write");
#endif
        Summary(s =>
        {
            s.Summary = "Give a connection to an organization, or to its tenant as a whole";
            s.Description = "States organizationId, or wholeTenant as true; a request that states neither or both is refused. The caller must hold connections:write where the connection is and where it goes, and the organization must be an active one of the connection's own tenant.";
        });
        ConfigureEndpoint();
    }

    /// <summary>Lets the concrete endpoint add its own tags and metadata.</summary>
    protected virtual void ConfigureEndpoint()
    {
    }

    /// <inheritdoc/>
    public override async Task HandleAsync(SetConnectionOrganizationRequest req, CancellationToken ct)
    {
        var moved = await Move(req, ct).ConfigureAwait(false);
        if (!moved.HasSucceeded(out var movedValue) || movedValue is not { } detail)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(moved, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(detail, ct).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<ConnectionDetailDto>> Move(SetConnectionOrganizationRequest request, CancellationToken ct)
    {
        if (request.OrganizationId is not null == (request.WholeTenant is true))
            return Failure.From(ConnectionEndpointLog<SetConnectionOrganizationEndpointBase>.ConnectionOrganizationNotStated(_logger, request.Name));

        var read = (await _connections.Get(request.Name, ct).ConfigureAwait(false)).WhenAbsent(
            () => Failure.From(ConnectionEndpointLog<SetConnectionOrganizationEndpointBase>.ConnectionNotFound(_logger, request.Name)));
        if (!read.HasSucceeded(out var readValue) || readValue is not { } connection)
            return read.PassUp<ConnectionDetailDto>();

        var connectionType = ConnectionTypes.ByName(connection.Implementation);
        if (connection.OrganizationId != request.OrganizationId)
        {
            var saved = await Save(connectionType, connection, request, ct).ConfigureAwait(false);
            if (!saved.IsSuccess)
                return saved.PassUp<ConnectionDetailDto>();
        }

        var detail = ConnectionDetailMapper.Map(connectionType, connection, _logger);
        if (detail.HasSucceeded(out var detailValue) && detailValue is { } shown)
            shown.SchemaDiscovery = SchemaDiscoveryTypeInfo.Of(connection.SchemaDiscovery);

        return detail;
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Save(
        IConnectionType connectionType, IConnectionImplementationConfiguration connection, SetConnectionOrganizationRequest request, CancellationToken ct)
    {
        var admitted = HostIdentityGate.Admit(connectionType, connection, _systemRoles.IsPlatformAdmin(User), _logger);
        if (!admitted.IsSuccess)
            return admitted;

        var tenant = await _tenants.TenantOf(connection.Id, ct).ConfigureAwait(false);
        if (!tenant.HasSucceeded(out var tenantValue))
            return tenant.PassUp();

        var may = await _owner.MayMove(connection.Name, tenantValue, connection.OrganizationId, request.OrganizationId, ct).ConfigureAwait(false);
        if (!may.IsSuccess)
            return may;

        connection.OrganizationId = request.OrganizationId;
        return await _connections.Update(connection, "Connection", connection.Implementation, connection.Name, ct).ConfigureAwait(false);
    }
}
