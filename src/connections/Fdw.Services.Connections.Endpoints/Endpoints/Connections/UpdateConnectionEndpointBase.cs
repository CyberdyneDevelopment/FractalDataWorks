using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Outbound;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Endpoints.Logging;
using Fdw.Services.Connections.Abstractions.Authentication;
using Fdw.Web.RestEndpoints.Crud;
using Fdw.Web.RestEndpoints.Security;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.Endpoints;

/// <summary>
/// Generic base endpoint for updating an existing connection configuration, for any connection type.
/// Reads the composed aggregate through the connection provider, merges the request into it, and saves it
/// back in ONE call.
/// </summary>
/// <remarks>
/// Why one read and one save: <c>Get</c> already composes the header AND its typed body by dispatching on
/// <c>Implementation</c>, and <c>Save</c> writes the aggregate back the same way. Reading the two halves
/// through two providers let them drift apart, and saving them separately meant an update that touched only
/// the header left the body pointing at the previous version of it.
///
/// Which connection type is being updated comes from the EXISTING record's own
/// <see cref="IImplementationConfiguration.Implementation"/>, resolved via
/// <c>ConnectionTypes.ByName(...)</c>, whose <see cref="IConnectionType.EndpointBehavior"/> merges the change —
/// never from client input, since an update always targets a connection that already exists and
/// already knows what it is.
/// </remarks>
public abstract class UpdateConnectionEndpointBase : CrudUpdateEndpointBase<UpdateConnectionRequest, ConnectionDetailDto>
{
    private readonly IConnectionConfigurationProvider _connectionProvider;

    /// <summary>Initializes a new instance of the <see cref="UpdateConnectionEndpointBase"/> class.</summary>
    protected UpdateConnectionEndpointBase(ILogger<UpdateConnectionEndpointBase> logger, IConnectionConfigurationProvider connectionProvider) : base(logger)
    {
        _connectionProvider = connectionProvider;
    }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "connections";

    /// <summary>Returns the connection name as the resource identifier.</summary>
    protected override string GetResourceIdentifier(UpdateConnectionRequest request) => request.Name;

    /// <summary>Finds the existing connection to update, returning null if not found.</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<ConnectionDetailDto?>> FindForUpdate(UpdateConnectionRequest request, CancellationToken ct)
    {
        var connectionResult = await _connectionProvider.Get(request.Name, ct).ConfigureAwait(false);
        // A failed or cancelled read passes up as it came; only a connection that is not there answers None (FDW-8934, WhenAbsent).
        if (!connectionResult.HasSucceeded(out var existing) || existing is null)
        {
            return connectionResult.PassUp<ConnectionDetailDto?>();
        }

        var detail = ConnectionDetailMapper.Map(ConnectionTypes.ByName(existing.Implementation), existing, Logger);
        if (!detail.HasSucceeded(out var found))
        {
            return detail.PassUp<ConnectionDetailDto?>();
        }

        found!.SchemaDiscovery = SchemaDiscoveryTypeInfo.Of(existing.SchemaDiscovery);
        return Result<ConnectionDetailDto?>.Succeeded(found, [.. detail.Messages]);
    }

    /// <summary>Merges the update request with the existing configuration and persists via the configurationGateway.</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<ConnectionDetailDto>> Update(UpdateConnectionRequest request, ConnectionDetailDto existing, CancellationToken ct)
    {
        // A member the connection does not store is refused, never accepted and ignored (FDW-1177).
        var unsettable = UpdateConnectionChanges.CheckUnchangeable(request, Logger);
        if (!unsettable.IsSuccess) return unsettable.PassUp<ConnectionDetailDto>();

        // A failed read is passed up with its own code; only a connection that is not there answers ConnectionNotFound (FDW-8952).
        var connectionResult = (await _connectionProvider.Get(request.Name, ct).ConfigureAwait(false)).WhenAbsent(
            () => Failure.From(
                ConnectionEndpointLog<CrudUpdateEndpointBase<UpdateConnectionRequest, ConnectionDetailDto>>.ConnectionNotFound(Logger, request.Name)));
        if (!connectionResult.HasSucceeded(out var existingConnectionValue))
        {
            return connectionResult.PassUp<ConnectionDetailDto>();
        }

        var existingConnection = existingConnectionValue!;
        var connectionType = ConnectionTypes.ByName(existingConnection.Implementation);

        // What the connection names for its credentials before the request touches it: a merge may change the instance
        // in place, so this snapshot is what the request's own references are compared against (FDW-1086).
        var before = connectionType.CredentialSlots(existingConnection, Logger);
        if (!before.HasSucceeded(out var beforeValue)) return before.PassUp<ConnectionDetailDto>();

        // Read before the merge, which may change the instance: the stamp is the stored one, never what the request body carries (FDW-9302).
        var storedStatedBy = existingConnection.SecretReferenceStatedBy;
        var storedOrganization = existingConnection.OrganizationId;

        var merged = connectionType.EndpointBehavior.Merge(ConnectionRequestBody.ForUpdate(request), existingConnection, Logger);
        if (!merged.HasSucceeded(out var mergedValue)) return merged.PassUp<ConnectionDetailDto>();

        var updatedConnection = mergedValue!;

        var admitted = AdmitChange(connectionType, existingConnection, updatedConnection);
        if (!admitted.IsSuccess) return admitted.PassUp<ConnectionDetailDto>();

        // Only what the connection would call after the change is asked: turning a connection that called an unlisted address into one that
        // calls a listed one is allowed (FDW-9221).
        var reachable = await OutboundAddressGate.Admit(connectionType, updatedConnection, Resolve<IOutboundAddressPolicy>(), Logger, ct).ConfigureAwait(false);
        if (!reachable.IsSuccess) return reachable.PassUp<ConnectionDetailDto>();

        // Identity is restamped here, not left to the behaviour. An update changes fields; it never renames a
        // connection, gives it another Id or moves it to another implementation, so these four are the caller's to preserve --
        // whatever a type's merge does, a Save under a different name or implementation is never what an
        // update meant. (The per-type MergeUpdate this replaced dropped all three, and Save then asked for a
        // provider registered under "".)
        updatedConnection.Id = existingConnection.Id;
        updatedConnection.Name = existingConnection.Name;
        updatedConnection.Domain = existingConnection.Domain;
        updatedConnection.Implementation = existingConnection.Implementation;

        // The organization is the stored one whatever the body carried (FDW-9999); PATCH /connections/{Name}/organization changes it (SetConnectionOrganizationEndpointBase).
        updatedConnection.OrganizationId = storedOrganization;

        ApplyHealthCheckSettings(request, updatedConnection);

        var discovery = ChooseSchemaDiscovery(request, existingConnection);
        if (!discovery.HasSucceeded(out var discoveryValue)) return discovery.PassUp<ConnectionDetailDto>();
        updatedConnection.SchemaDiscovery = discoveryValue!;

        var trigger = RequireHealthCheckTrigger(request.Name, updatedConnection);
        if (!trigger.IsSuccess) return trigger.PassUp<ConnectionDetailDto>();

        // Credentials last before the save: refuse a request that names where they are stored, store the values it sent,
        // and after the save delete the secrets the connection no longer names (FDW-1086).
        var credentials = await ConnectionCredentialStore.Prepare(
            connectionType, beforeValue, updatedConnection, request.Credentials, Resolve<ISystemRoleConfiguration>().IsPlatformAdmin(User),
            HttpContext.RequestServices, Logger, ct).ConfigureAwait(false);
        if (!credentials.HasSucceeded(out var credentialsValue)) return credentials.PassUp<ConnectionDetailDto>();

        // Whoever stated an external credential reference is kept with the connection (FDW-9302): an administrator who changes it, or names it again in this
        // request, is recorded; any other update keeps the stored stamp, whatever the request body carried.
        var stamped = ConnectionCredentialStore.Stamp(
            request.Name, connectionType, beforeValue, storedStatedBy, updatedConnection,
            ConnectionRequestBody.Names(ConnectionRequestBody.ForUpdate(request), [.. beforeValue!.Fields, ConnectionCredentialProperties.SecretManager]),
            Resolve<ISystemRoleConfiguration>().IsPlatformAdmin(User), SecretReferenceRoute.CallerId(User), Logger);
        if (!stamped.IsSuccess)
        {
            await ConnectionCredentialStore.Retire(credentialsValue!.Written, request.Name, HttpContext.RequestServices, Logger, ct).ConfigureAwait(false);
            return stamped.PassUp<ConnectionDetailDto>();
        }

        // One save, one record: the provider versions the implementation row and writes everything under
        // it. The name identifies the member, so the existing domain row is the one this hangs from.
        var connectionSave = await _connectionProvider.Update(updatedConnection, "Connection", updatedConnection.Implementation, request.Name, ct).ConfigureAwait(false);
        await ConnectionCredentialStore.Retire(
            !connectionSave.IsSuccess ? credentialsValue!.Written : credentialsValue!.Retiring,
            request.Name, HttpContext.RequestServices, Logger, ct).ConfigureAwait(false);
        if (!connectionSave.IsSuccess) return connectionSave.PassUp<ConnectionDetailDto>();

        var detail = ConnectionDetailMapper.Map(connectionType, updatedConnection, Logger);
        if (!detail.HasSucceeded(out var detailValue)) return detail;

        var updated = detailValue!;
        updated.CreatedAt = existing.CreatedAt;
        updated.UpdatedAt = DateTimeOffset.UtcNow;
        updated.SchemaDiscovery = SchemaDiscoveryTypeInfo.Of(updatedConnection.SchemaDiscovery);
        return detail;
    }

    // The health-check settings the request states replace the connection's; the ones it leaves out stay as they were.
    private static void ApplyHealthCheckSettings(UpdateConnectionRequest request, IConnectionImplementationConfiguration updated)
    {
        updated.HealthCheckEnabled = request.HealthCheckEnabled ?? updated.HealthCheckEnabled;
        updated.HealthCheckOnStartup = request.HealthCheckOnStartup ?? updated.HealthCheckOnStartup;
        updated.HealthCheckIntervalSeconds = request.HealthCheckIntervalSeconds ?? updated.HealthCheckIntervalSeconds;
    }

    // A health check that is enabled needs something to run it: a check at startup or an interval.
    [ReturnsResultCodes(21007)]
    private Result RequireHealthCheckTrigger(string connectionName, IConnectionImplementationConfiguration updated)
        => updated.HealthCheckEnabled && !updated.HealthCheckOnStartup && updated.HealthCheckIntervalSeconds is null
            ? Failure.From(ConnectionEndpointLog<CrudUpdateEndpointBase<UpdateConnectionRequest, ConnectionDetailDto>>.HealthCheckEnabledWithoutTrigger(Logger, connectionName))
            : Result.Succeeded();

    // Both sides are asked: changing a connection that acts as the host, or turning one into such a connection, is a
    // platform administrator's decision either way (FDW-1068).
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private Result AdmitChange(
        IConnectionType connectionType,
        IConnectionImplementationConfiguration existing,
        IConnectionImplementationConfiguration updated)
    {
        var callerIsPlatformAdmin = Resolve<ISystemRoleConfiguration>().IsPlatformAdmin(User);
        var before = HostIdentityGate.Admit(connectionType, existing, callerIsPlatformAdmin, Logger);
        return !before.IsSuccess ? before : HostIdentityGate.Admit(connectionType, updated, callerIsPlatformAdmin, Logger);
    }

    // An update that names no option keeps the one the connection has; one that names an option must name
    // one the connection's type offers.
    [ReturnsResultCodes(20001)]
    private Result<string> ChooseSchemaDiscovery(
        UpdateConnectionRequest request, IConnectionImplementationConfiguration existing)
    {
        if (request.SchemaDiscovery is not { } chosen)
            return Result<string>.Succeeded(existing.SchemaDiscovery);

        var offered = ConnectionTypes.ByName(existing.Implementation).SupportedDiscoveryTypes;
        if (offered.Any(option => string.Equals(option.Name, chosen, StringComparison.Ordinal)))
            return Result<string>.Succeeded(chosen);

        return SchemaDiscoveryRefusal.NotOffered<string>(
            Logger, request.Name, chosen, existing.Implementation, offered.Select(option => option.Name));
    }
}
