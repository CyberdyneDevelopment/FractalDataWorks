using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Documents.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Configuration;
using Fdw.Services.Connections.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Connections;

/// <summary>
/// The connections assigned to organizations, kept as managed configuration (FDW-1581).
/// </summary>
/// <remarks>
/// <para>
/// The organization must be one the caller may administer (<see cref="IOrganizationScope"/>), the grant must be one the organization's
/// own tenant holds, and the base folder is placed inside the grant's folder when the store is resolved, so it cannot leave it.
/// </para>
/// <para>
/// An assignment is never written over or deleted (FDW-3396). Assigning another grant or base folder marks the assignment in force
/// superseded and adds a new one under a name of its own, <c>{OrganizationId}:{Purpose}:{instant}</c>; unassigning marks it superseded.
/// A superseded assignment takes no new files, and still reads the files stored under it through <see cref="IDocumentStores.Stored"/>.
/// Assignments made before FDW-3396 keep their name, <c>{OrganizationId}:{Purpose}</c>.
/// </para>
/// </remarks>
public sealed class ConnectionAssignments : IConnectionAssignments
{
    private const string AssignmentDomain = "ConnectionAssignment";

    private readonly IOrganizationScope _scope;
    private readonly IConnectionAssignmentConfigurationProvider _assignments;
    private readonly IConnectionGrantConfigurationProvider _grants;
    private readonly ILogger<ConnectionAssignments> _logger;

    /// <summary>Initializes a new instance of the <see cref="ConnectionAssignments"/> class.</summary>
    /// <param name="scope">Judges whether the caller may administer the organization and names its tenant.</param>
    /// <param name="assignments">Reads and writes the assignments.</param>
    /// <param name="grants">Reads the grants.</param>
    /// <param name="logger">The logger.</param>
    public ConnectionAssignments(
        IOrganizationScope scope,
        IConnectionAssignmentConfigurationProvider assignments,
        IConnectionGrantConfigurationProvider grants,
        ILogger<ConnectionAssignments>? logger)
    {
        _scope = scope;
        _assignments = assignments;
        _grants = grants;
        _logger = logger ?? NullLogger<ConnectionAssignments>.Instance;
    }

    /// <inheritdoc />
    public async Task<IGenericResult<ConnectionAssignmentView>> Assign(
        Guid organizationId, string purpose, Guid grantId, string? baseFolder, CancellationToken cancellationToken = default)
    {
        var tenant = await _scope.TenantOf(OrganizationRights.Write, organizationId, cancellationToken).ConfigureAwait(false);
        if (tenant.IsFailure)
        {
            return tenant.ToNewResult<ConnectionAssignmentView>();
        }

        // A purpose that takes no folder, such as DocumentRecords, is refused a base folder rather than given one it ignores (FDW-3673).
        if (PurposeLookup.Named(purpose) is { TakesFolder: false } && !string.IsNullOrWhiteSpace(baseFolder))
        {
            return GenericResult<ConnectionAssignmentView>.Failure(ConnectionGrantsLog.FolderNotTaken(_logger, "assignment", purpose, baseFolder));
        }

        var parsedFolder = DocumentPath.Parse(baseFolder, _logger);
        if (parsedFolder.IsFailure)
        {
            return GenericResult<ConnectionAssignmentView>.Failure(ConnectionGrantsLog.FolderInvalid(_logger, "base", baseFolder, parsedFolder.CurrentMessage));
        }

        var grant = await CheckGrant(organizationId, tenant.Value, purpose, grantId, cancellationToken).ConfigureAwait(false);
        if (grant.IsFailure || grant.Value is null)
        {
            return grant.ToNewResult<ConnectionAssignmentView>();
        }

        var existing = await Find(organizationId, purpose, cancellationToken).ConfigureAwait(false);
        if (existing.IsFailure)
        {
            return existing.ToNewResult<ConnectionAssignmentView>();
        }

        var parsedBase = parsedFolder.Value.Value;
        var storedBase = parsedBase.Length == 0 ? null : parsedBase;
        var view = new ConnectionAssignmentView(organizationId, purpose, grantId, grant.Value.ConnectionName, grant.Value.FolderPath, storedBase);
        if (existing.Value is { } same && same.GrantId == grantId && string.Equals(same.BaseFolder, storedBase, StringComparison.Ordinal))
        {
            ConnectionGrantsLog.AssignmentKept(_logger, grantId, organizationId, purpose);
            return GenericResult<ConnectionAssignmentView>.Success(view);
        }

        var now = DateTimeOffset.UtcNow;
        var replacement = new ConnectionAssignmentImplementationConfiguration
        {
            Name = NameOf(organizationId, purpose, now),
            OrganizationId = organizationId,
            Purpose = purpose,
            GrantId = grantId,
            BaseFolder = storedBase,
        };
        var saved = existing.Value is { } current
            ? await _assignments.Supersede(SupersededCopy(current, now), replacement, cancellationToken).ConfigureAwait(false)
            : await _assignments.Save(replacement, AssignmentDomain, AssignmentDomain, replacement.Name, cancellationToken).ConfigureAwait(false);
        if (saved.IsFailure)
        {
            return GenericResult<ConnectionAssignmentView>.Failure(ConnectionGrantsLog.WriteFailed(_logger, $"The assignment '{replacement.Name}'", saved.CurrentMessage));
        }

        ConnectionGrantsLog.Assigned(_logger, grantId, organizationId, purpose, parsedBase);
        return GenericResult<ConnectionAssignmentView>.Success(view);
    }

    /// <inheritdoc />
    public async Task<IGenericResult<ConnectionAssignmentView>> Unassign(Guid organizationId, string purpose, CancellationToken cancellationToken = default)
    {
        var tenant = await _scope.TenantOf(OrganizationRights.Write, organizationId, cancellationToken).ConfigureAwait(false);
        if (tenant.IsFailure)
        {
            return tenant.ToNewResult<ConnectionAssignmentView>();
        }

        var existing = await Find(organizationId, purpose, cancellationToken).ConfigureAwait(false);
        if (existing.IsFailure || existing.Value is not { } assignment)
        {
            return existing.IsFailure
                ? existing.ToNewResult<ConnectionAssignmentView>()
                : GenericResult<ConnectionAssignmentView>.Failure(ConnectionGrantsLog.AssignmentNotFound(_logger, organizationId, purpose));
        }

        var removed = await _assignments.Save(
            SupersededCopy(assignment, DateTimeOffset.UtcNow), AssignmentDomain, AssignmentDomain, assignment.Name, cancellationToken).ConfigureAwait(false);
        if (removed.IsFailure)
        {
            return GenericResult<ConnectionAssignmentView>.Failure(ConnectionGrantsLog.WriteFailed(_logger, "The assignment", removed.CurrentMessage));
        }

        ConnectionGrantsLog.Unassigned(_logger, purpose, organizationId);
        return GenericResult<ConnectionAssignmentView>.Success(await ViewOf(assignment, cancellationToken).ConfigureAwait(false));
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IReadOnlyList<ConnectionAssignmentView>>> List(Guid organizationId, CancellationToken cancellationToken = default)
    {
        var tenant = await _scope.TenantOf(OrganizationRights.Read, organizationId, cancellationToken).ConfigureAwait(false);
        if (tenant.IsFailure)
        {
            return tenant.ToNewResult<IReadOnlyList<ConnectionAssignmentView>>();
        }

        var all = await _assignments.Get(cancellationToken).ConfigureAwait(false);
        if (!all.IsSuccess || all.Value is null)
        {
            return GenericResult<IReadOnlyList<ConnectionAssignmentView>>.Failure(
                ConnectionGrantsLog.ReadFailed(_logger, $"The assignments of organization '{organizationId}'", all.CurrentMessage));
        }

        var views = new List<ConnectionAssignmentView>();
        foreach (var assignment in all.Value.Where(row => row.OrganizationId == organizationId && InForce(row)))
        {
            views.Add(await ViewOf(assignment, cancellationToken).ConfigureAwait(false));
        }

        return GenericResult<IReadOnlyList<ConnectionAssignmentView>>.Success(views);
    }

    // The name of a new assignment: the instant it was made keeps it apart from the assignments it supersedes, which keep their names.
    private static string NameOf(Guid organizationId, string purpose, DateTimeOffset assignedAt)
        => string.Concat(organizationId.ToString("D", CultureInfo.InvariantCulture), ":", purpose, ":", assignedAt.UtcDateTime.ToString("yyyyMMddHHmmssfffffff", CultureInfo.InvariantCulture));

    // The assignment that takes new files: the live version of the row, not deleted and not superseded.
    private static bool InForce(IConnectionAssignmentImplementationConfiguration row) => row.IsCurrent && !row.IsDeleted && row.SupersededAt is null;

    // The assignment as it is, marked superseded at an instant; its name, and so its Id, stay, so files stored under it keep resolving.
    private static ConnectionAssignmentImplementationConfiguration SupersededCopy(IConnectionAssignmentImplementationConfiguration assignment, DateTimeOffset supersededAt)
        => new()
        {
            Id = assignment.Id,
            Name = assignment.Name,
            OrganizationId = assignment.OrganizationId,
            Purpose = assignment.Purpose,
            GrantId = assignment.GrantId,
            BaseFolder = assignment.BaseFolder,
            SupersededAt = supersededAt,
        };

    // The checks every assignment makes first: a purpose, a grant that exists, is the organization's tenant's and is for the purpose. The result carries the grant.
    private async Task<IGenericResult<IConnectionGrantImplementationConfiguration>> CheckGrant(
        Guid organizationId, Guid tenantId, string purpose, Guid grantId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(purpose))
        {
            return GenericResult<IConnectionGrantImplementationConfiguration>.Failure(ConnectionGrantsLog.FieldRequired(_logger, "purpose"));
        }

        // A failed read is passed up with its own code; only a grant that is not there answers GrantIdNotFound (FDW-8952).
        var read = (await _grants.Get(grantId, cancellationToken).ConfigureAwait(false)).WhenAbsent(
            () => GenericResult<IConnectionGrantImplementationConfiguration>.Failure(ConnectionGrantsLog.GrantIdNotFound(_logger, grantId)));
        if (read.IsFailure)
        {
            return read;
        }

        var grant = read.Value!;
        if (grant.GranteeTenantId != tenantId)
        {
            return GenericResult<IConnectionGrantImplementationConfiguration>.Failure(ConnectionGrantsLog.NotTheTenantsGrant(_logger, grantId, organizationId));
        }

        return string.Equals(grant.Purpose, purpose, StringComparison.OrdinalIgnoreCase)
            ? read
            : GenericResult<IConnectionGrantImplementationConfiguration>.Failure(ConnectionGrantsLog.PurposeDiffers(_logger, grantId, grant.Purpose, purpose));
    }

    // The assignment in force of an organization for a purpose; Success with a null value when there is none.
    private async Task<IGenericResult<IConnectionAssignmentImplementationConfiguration?>> Find(Guid organizationId, string purpose, CancellationToken cancellationToken)
    {
        var all = await _assignments.Get(cancellationToken).ConfigureAwait(false);
        if (!all.IsSuccess || all.Value is null)
        {
            return GenericResult<IConnectionAssignmentImplementationConfiguration?>.Failure(
                ConnectionGrantsLog.ReadFailed(_logger, $"The assignments of organization '{organizationId}'", all.CurrentMessage));
        }

        return GenericResult<IConnectionAssignmentImplementationConfiguration?>.Success(
            all.Value.FirstOrDefault(row => row.OrganizationId == organizationId && InForce(row)
                && string.Equals(row.Purpose, purpose, StringComparison.OrdinalIgnoreCase)));
    }

    // The assignment with the connection and folder of its grant; when the grant is gone the connection and folder are not stated.
    private async Task<ConnectionAssignmentView> ViewOf(IConnectionAssignmentImplementationConfiguration assignment, CancellationToken cancellationToken)
    {
        var grant = await _grants.Get(assignment.GrantId, cancellationToken).ConfigureAwait(false);
        return grant.IsSuccess && grant.Value is { } found
            ? new ConnectionAssignmentView(assignment.OrganizationId, assignment.Purpose, assignment.GrantId, found.ConnectionName, found.FolderPath, assignment.BaseFolder)
            : new ConnectionAssignmentView(assignment.OrganizationId, assignment.Purpose, assignment.GrantId, null, null, assignment.BaseFolder);
    }
}
