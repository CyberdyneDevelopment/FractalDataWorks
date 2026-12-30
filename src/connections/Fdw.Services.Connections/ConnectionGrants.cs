using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Documents.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Configuration;
using Fdw.Services.Connections.Logging;
using Fdw.Services.Multitenancy.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Connections;

/// <summary>
/// The connections granted to tenants, kept as managed configuration (FDW-1581).
/// </summary>
/// <remarks>
/// A grant is saved under the name <c>{TenantId}:{Purpose}:{ConnectionName}</c>. Who may grant is settled by the endpoint; this applies
/// the rules that do not depend on the caller.
/// </remarks>
public sealed class ConnectionGrants : IConnectionGrants
{
    private const string GrantDomain = "ConnectionGrant";

    private readonly IConnectionGrantConfigurationProvider _grants;
    private readonly IConnectionAssignmentConfigurationProvider _assignments;
    private readonly IAdministeredConnectionProvider _connections;
    private readonly ITenantProvider _tenants;
    private readonly ILogger<ConnectionGrants> _logger;

    /// <summary>Initializes a new instance of the <see cref="ConnectionGrants"/> class.</summary>
    /// <param name="grants">Reads and writes the grants.</param>
    /// <param name="assignments">Reads the assignments, to keep a grant that is in use.</param>
    /// <param name="connections">Opens the connection being granted, so the purpose can say whether it fits.</param>
    /// <param name="tenants">Finds the tenant being granted to.</param>
    /// <param name="logger">The logger.</param>
    public ConnectionGrants(
        IConnectionGrantConfigurationProvider grants,
        IConnectionAssignmentConfigurationProvider assignments,
        IAdministeredConnectionProvider connections,
        ITenantProvider tenants,
        ILogger<ConnectionGrants>? logger)
    {
        _grants = grants;
        _assignments = assignments;
        _connections = connections;
        _tenants = tenants;
        _logger = logger ?? NullLogger<ConnectionGrants>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<ConnectionGrantView>> Grant(
        Guid tenantId, string connectionName, string purpose, string? folder, bool mayRegisterOwn, CancellationToken cancellationToken = default)
    {
        var checkedInput = await CheckGrantInput(tenantId, connectionName, purpose, folder, cancellationToken).ConfigureAwait(false);
        if (!checkedInput.HasSucceeded(out var checkedInputValue))
        {
            return checkedInput.PassUp<ConnectionGrantView>();
        }

        var existing = await Find(tenantId, connectionName, purpose, cancellationToken).ConfigureAwait(false);
        if (!existing.HasSucceeded(out var existingValue) || existingValue is not null)
        {
            return !existing.IsSuccess
                ? existing.PassUp<ConnectionGrantView>()
                : Failure.From(ConnectionGrantsLog<ConnectionGrants>.GrantExists(_logger, tenantId, connectionName, purpose));
        }

        var name = NameOf(tenantId, connectionName, purpose);
        var saved = await _grants.Save(
            new ConnectionGrantImplementationConfiguration
            {
                Name = name,
                GranteeTenantId = tenantId,
                ConnectionName = connectionName,
                Purpose = purpose,
                FolderPath = checkedInputValue.Value.Length == 0 ? null : checkedInputValue.Value,
                MayRegisterOwn = mayRegisterOwn,
            },
            GrantDomain, GrantDomain, name, cancellationToken).ConfigureAwait(false);
        if (!saved.IsSuccess)
        {
            return saved.Caused(ConnectionGrantsLog<ConnectionGrants>.WriteFailed(_logger, $"The grant '{name}'", saved.CurrentMessage)).PassUp<ConnectionGrantView>();
        }

        ConnectionGrantsLog<ConnectionGrants>.Granted(_logger, connectionName, tenantId, purpose, checkedInputValue.Value);
        var created = await Find(tenantId, connectionName, purpose, cancellationToken).ConfigureAwait(false);
        if (!created.HasSucceeded(out var createdValue))
        {
            return created.Caused(ConnectionGrantsLog<ConnectionGrants>.ReadFailed(_logger, $"The grant '{name}' just made", created.CurrentMessage)).WithoutValue().PassUp<ConnectionGrantView>();
        }

        return createdValue is null
            ? Failure.From(ConnectionGrantsLog<ConnectionGrants>.ReadFailed(_logger, $"The grant '{name}' just made", created.CurrentMessage))
            : Result<ConnectionGrantView>.Succeeded(ViewOf(createdValue));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<ConnectionGrantView>> Revoke(Guid tenantId, string connectionName, string purpose, CancellationToken cancellationToken = default)
    {
        var existing = await Find(tenantId, connectionName, purpose, cancellationToken).ConfigureAwait(false);
        if (!existing.HasSucceeded(out var existingValue) || existingValue is not { } grant)
        {
            return !existing.IsNone
                ? existing.PassUp<ConnectionGrantView>()
                : Failure.From(ConnectionGrantsLog<ConnectionGrants>.GrantNotFound(_logger, connectionName, tenantId, purpose));
        }

        // Why a superseded assignment counts: files stored under it are still read through this grant (FDW-3396).
        var assigned = await _assignments.Find<ConnectionAssignmentImplementationConfiguration>(
            assignment => assignment.GrantId == grant.Id && assignment.IsCurrent && !assignment.IsDeleted, cancellationToken).ConfigureAwait(false);
        if (!assigned.HasSucceeded(out var assignedValue))
        {
            return assigned.Caused(ConnectionGrantsLog<ConnectionGrants>.ReadFailed(_logger, "The assignments of the grant", assigned.CurrentMessage)).WithoutValue().PassUp<ConnectionGrantView>();
        }

        if (assignedValue is null)
        {
            return Failure.From(ConnectionGrantsLog<ConnectionGrants>.ReadFailed(_logger, "The assignments of the grant", assigned.CurrentMessage));
        }

        if (assignedValue.Count > 0)
        {
            return Failure.From(ConnectionGrantsLog<ConnectionGrants>.GrantAssigned(_logger, connectionName, tenantId, assignedValue.Count));
        }

        var removed = await _grants.Delete(NameOf(tenantId, connectionName, purpose), cancellationToken).ConfigureAwait(false);
        if (!removed.IsSuccess)
        {
            return removed.Caused(ConnectionGrantsLog<ConnectionGrants>.WriteFailed(_logger, "The grant", removed.CurrentMessage)).PassUp<ConnectionGrantView>();
        }

        ConnectionGrantsLog<ConnectionGrants>.Revoked(_logger, connectionName, tenantId, purpose);
        return Result<ConnectionGrantView>.Succeeded(ViewOf(grant));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<ConnectionGrantView>>> List(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var all = await _grants.Get(cancellationToken).ConfigureAwait(false);
        if (!all.HasSucceeded(out var allValue))
        {
            return all.Caused(ConnectionGrantsLog<ConnectionGrants>.ReadFailed(_logger, $"The grants of tenant '{tenantId}'", all.CurrentMessage)).WithoutValue().PassUp<IReadOnlyList<ConnectionGrantView>>();
        }

        return allValue is { } grants
            ? Result<IReadOnlyList<ConnectionGrantView>>.Succeeded([.. grants.Where(grant => grant.GranteeTenantId == tenantId && grant.IsCurrent && !grant.IsDeleted).Select(ViewOf)])
            : Failure.From(ConnectionGrantsLog<ConnectionGrants>.ReadFailed(_logger, $"The grants of tenant '{tenantId}'", all.CurrentMessage));
    }

    private static string NameOf(Guid tenantId, string connectionName, string purpose) => $"{tenantId}:{purpose}:{connectionName}";

    private static ConnectionGrantView ViewOf(IConnectionGrantImplementationConfiguration grant)
        => new(grant.Id, grant.GranteeTenantId, grant.ConnectionName, grant.Purpose, grant.FolderPath, grant.MayRegisterOwn);

    // The checks every grant makes first: the texts are given, the purpose is one, the folder is a folder the purpose takes, the tenant exists,
    // and the connection fits the purpose (FDW-3673). The result carries the folder as parsed.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<DocumentPath>> CheckGrantInput(Guid tenantId, string connectionName, string purpose, string? folder, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(connectionName) || string.IsNullOrWhiteSpace(purpose))
        {
            return Failure.From(ConnectionGrantsLog<ConnectionGrants>.FieldRequired(_logger, string.IsNullOrWhiteSpace(connectionName) ? "connection name" : "purpose"));
        }

        if (PurposeLookup.Named(purpose) is not { } purposeOption)
        {
            return Failure.From(ConnectionGrantsLog<ConnectionGrants>.PurposeUnknown(_logger, purpose, PurposeLookup.Names()));
        }

        if (!purposeOption.TakesFolder && !string.IsNullOrWhiteSpace(folder))
        {
            return Failure.From(ConnectionGrantsLog<ConnectionGrants>.FolderNotTaken(_logger, "grant", purpose, folder));
        }

        var parsed = DocumentPath.Parse(folder, _logger);
        if (!parsed.HasSucceeded(out var parsedValue))
        {
            return parsed.Caused(ConnectionGrantsLog<ConnectionGrants>.FolderInvalid(_logger, "grant", folder, parsed.CurrentMessage)).WithoutValue().PassUp<DocumentPath>();
        }

        var tenant = await _tenants.Get(tenantId, cancellationToken).ConfigureAwait(false);
        if (!tenant.HasSucceeded(out _))
        {
            return tenant.Caused(ConnectionGrantsLog<ConnectionGrants>.TenantNotFound(_logger, tenantId)).WithoutValue().PassUp<DocumentPath>();
        }

        var connection = await _connections.Get(connectionName, cancellationToken).ConfigureAwait(false);
        if (!connection.HasSucceeded(out var connectionValue))
        {
            return connection.Caused(ConnectionGrantsLog<ConnectionGrants>.ConnectionNotOpened(_logger, connectionName, connection.CurrentMessage)).WithoutValue().PassUp<DocumentPath>();
        }

        if (connectionValue is not { } opened)
        {
            return Failure.From(ConnectionGrantsLog<ConnectionGrants>.ConnectionNotOpened(_logger, connectionName, connection.CurrentMessage));
        }

        return purposeOption.Unfit(opened) is { } reason
            ? Failure.From(ConnectionGrantsLog<ConnectionGrants>.UnfitForPurpose(_logger, connectionName, purpose, reason))
            : Result<DocumentPath>.Succeeded(parsedValue);
    }

    // The live grant of a connection to a tenant for a purpose; Success with a null value when there is none.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IConnectionGrantImplementationConfiguration?>> Find(Guid tenantId, string connectionName, string purpose, CancellationToken cancellationToken)
    {
        var all = await _grants.Get(cancellationToken).ConfigureAwait(false);
        if (!all.HasSucceeded(out var allValue))
        {
            return all.Caused(ConnectionGrantsLog<ConnectionGrants>.ReadFailed(_logger, $"The grants of tenant '{tenantId}'", all.CurrentMessage)).WithoutValue().PassUp<IConnectionGrantImplementationConfiguration?>();
        }

        if (allValue is null)
        {
            return Failure.From(ConnectionGrantsLog<ConnectionGrants>.ReadFailed(_logger, $"The grants of tenant '{tenantId}'", all.CurrentMessage));
        }

        return (allValue.FirstOrDefault(grant => grant.GranteeTenantId == tenantId && grant.IsCurrent && !grant.IsDeleted
                && string.Equals(grant.ConnectionName, connectionName, StringComparison.OrdinalIgnoreCase)
                && string.Equals(grant.Purpose, purpose, StringComparison.OrdinalIgnoreCase))) is { } found ? Result<IConnectionGrantImplementationConfiguration?>.Succeeded(found) : Result<IConnectionGrantImplementationConfiguration?>.NoValue();
    }
}
