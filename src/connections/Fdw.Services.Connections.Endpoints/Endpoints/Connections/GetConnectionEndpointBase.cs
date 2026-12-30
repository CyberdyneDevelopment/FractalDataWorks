using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.Endpoints;

/// <summary>
/// Base endpoint for retrieving a specific connection configuration by name. Type-agnostic: a read
/// through <see cref="IConnectionConfigurationProvider"/> is already dispatched, so what comes back is the
/// implementation itself, and <see cref="ConnectionDetailMapper"/> maps it through the connection type's own
/// <see cref="IConnectionType.EndpointBehavior"/> -- so one GET-by-name endpoint renders every connection
/// type, including one with no endpoint code of its own, rather than being locked to one provider.
/// </summary>
public abstract class GetConnectionEndpointBase : CrudGetEndpointBase<ConnectionNameRequest, ConnectionDetailDto>
{
    private readonly IConnectionConfigurationProvider _configProvider;
    private readonly IConnectionDisabledStates _states;

    /// <summary>Initializes a new instance of the <see cref="GetConnectionEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="configProvider">Reads the connection.</param>
    /// <param name="states">Where the disabled state of a connection is kept; read for every connection shown (FDW-4290).</param>
    protected GetConnectionEndpointBase(ILogger<GetConnectionEndpointBase> logger, IConnectionConfigurationProvider configProvider, IConnectionDisabledStates states) : base(logger)
    {
        _configProvider = configProvider;
        _states = states;
    }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "connections";

    /// <summary>Returns the connection name as the resource identifier.</summary>
    protected override string GetResourceIdentifier(ConnectionNameRequest request) => request.Name;

    /// <summary>
    /// Finds a connection by name (or Guid id) and maps it to a detail DTO. A read through the domain is
    /// already dispatched, so what comes back is the implementation itself.
    /// </summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<ConnectionDetailDto?>> FindByIdentifier(ConnectionNameRequest request, CancellationToken ct)
    {
        // Accept either Guid (connection Id) or string name as identifier.
        var domainResult = Guid.TryParse(request.Name, out var id)
            ? await _configProvider.Get(id, ct).ConfigureAwait(false)
            : await _configProvider.Get(request.Name, ct).ConfigureAwait(false);
        if (!domainResult.HasSucceeded(out var domain)) return domainResult.PassUp<ConnectionDetailDto?>();

        var connection = domain;
        if (connection is null) return Result<ConnectionDetailDto?>.NoValue();

        var detail = ConnectionDetailMapper.Map(ConnectionTypes.ByName(connection.Implementation), connection, Logger);
        if (!detail.HasSucceeded(out var detailValue)) return detail.PassUp<ConnectionDetailDto?>();

        // A state that cannot be read fails the read: a connection is never shown as enabled because its state could not be asked (FDW-4290).
        var state = await _states.Read(connection.Id, ct).ConfigureAwait(false);
        if (!state.HasSucceeded(out var stateValue)) return state.PassUp<ConnectionDetailDto?>();

        var found = detailValue!;
        found.SchemaDiscovery = SchemaDiscoveryTypeInfo.Of(connection.SchemaDiscovery);
        found.Disabled = stateValue is { } disabled ? ConnectionDisabledDto.Of(disabled) : null;
        return Result<ConnectionDetailDto?>.Succeeded(found, [.. detail.Messages]);
    }
}
