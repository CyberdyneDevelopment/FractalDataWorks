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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<ConnectionAssignmentView>> Assign(
        Guid organizationId, string purpose, Guid grantId, string? baseFolder, CancellationToken cancellationToken = default)
    {
        var tenant = await _scope.TenantOf(OrganizationRights.Write, organizationId, cancellationToken).ConfigureAwait(false);
        if (!tenant.HasSucceeded(out var tenantValue))
        {
            return tenant.PassUp<ConnectionAssignmentView>();
        }

        var parsedFolder = BaseFolderOf(purpose, baseFolder);
        if (!parsedFolder.HasSucceeded(out var parsedFolderValue))
        {
            return parsedFolder.PassUp<ConnectionAssignmentView>();
        }

        var grant = await CheckGrant(organizationId, tenantValue, purpose, grantId, cancellationToken).ConfigureAwait(false);
        if (!grant.HasSucceeded(out var grantValue) || grantValue is null)
        {
            return grant.PassUp<ConnectionAssignmentView>();
        }

        var existing = await Find(organizationId, purpose, cancellationToken).ConfigureAwait(false);
        if (!existing.HasSucceeded(out var existingValue))
        {
            return existing.PassUp<ConnectionAssignmentView>();
        }

        var parsedBase = parsedFolderValue.Value;
        var storedBase = parsedBase.Length == 0 ? null : parsedBase;
        var view = new ConnectionAssignmentView(organizationId, purpose, grantId, grantValue.ConnectionName, grantValue.FolderPath, storedBase);
        if (existingValue is { } same && same.GrantId == grantId && string.Equals(same.BaseFolder, storedBase, StringComparison.Ordinal))
        {
            ConnectionGrantsLog<ConnectionAssignments>.AssignmentKept(_logger, grantId, organizationId, purpose);
            return Result<ConnectionAssignmentView>.Succeeded(view);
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
        var saved = existingValue is { } current
            ? await _assignments.Supersede(SupersededCopy(current, now), replacement, cancellationToken).ConfigureAwait(false)
            : await _assignments.Save(replacement, AssignmentDomain, AssignmentDomain, replacement.Name, cancellationToken).ConfigureAwait(false);
        if (saved.IsCancelled)
        {
            return saved.PassUp<ConnectionAssignmentView>();
        }

        if (!saved.IsSuccess)
        {
            return saved.Caused(ConnectionGrantsLog<ConnectionAssignments>.WriteFailed(_logger, $"The assignment '{replacement.Name}'", saved.CurrentMessage)).PassUp<ConnectionAssignmentView>();
        }

        ConnectionGrantsLog<ConnectionAssignments>.Assigned(_logger, grantId, organizationId, purpose, parsedBase);
        return Result<ConnectionAssignmentView>.Succeeded(view);
    }

    // The assignment's base folder, parsed. A purpose that takes no folder, such as DocumentRecords, is refused a base folder rather than given one it
    // ignores (FDW-3673); a folder that does not parse is refused as an invalid base folder, and a cancel of the parse is passed up whole.
    [ReturnsResultCodes(20451, 22811, 22813)]
    private Result<DocumentPath> BaseFolderOf(string purpose, string? baseFolder)
    {
        if (PurposeLookup.Named(purpose) is { TakesFolder: false } && !string.IsNullOrWhiteSpace(baseFolder))
        {
            return Failure.From(ConnectionGrantsLog<ConnectionAssignments>.FolderNotTaken(_logger, "assignment", purpose, baseFolder));
        }

        var parsed = DocumentPath.Parse(baseFolder, _logger);
        if (parsed.IsCancelled || parsed.IsSuccess)
        {
            return parsed;
        }

        return Failure.From(ConnectionGrantsLog<ConnectionAssignments>.FolderInvalid(_logger, "base", baseFolder, parsed.CurrentMessage));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<ConnectionAssignmentView>> Unassign(Guid organizationId, string purpose, CancellationToken cancellationToken = default)
    {
        var tenant = await _scope.TenantOf(OrganizationRights.Write, organizationId, cancellationToken).ConfigureAwait(false);
        if (!tenant.HasSucceeded(out _))
        {
            return tenant.PassUp<ConnectionAssignmentView>();
        }

        var existing = await Find(organizationId, purpose, cancellationToken).ConfigureAwait(false);
        if (existing.IsCancelled)
        {
            return existing.PassUp<ConnectionAssignmentView>();
        }

        if (!existing.HasSucceeded(out var assignment) || assignment is null)
        {
            return existing.IsNone
                ? Failure.From(ConnectionGrantsLog<ConnectionAssignments>.AssignmentNotFound(_logger, organizationId, purpose))
                : existing.PassUp<ConnectionAssignmentView>();
        }

        var removed = await _assignments.Save(
            SupersededCopy(assignment, DateTimeOffset.UtcNow), AssignmentDomain, AssignmentDomain, assignment.Name, cancellationToken).ConfigureAwait(false);
        if (removed.IsCancelled)
        {
            return removed.PassUp<ConnectionAssignmentView>();
        }

        if (!removed.IsSuccess)
        {
            return removed.Caused(ConnectionGrantsLog<ConnectionAssignments>.WriteFailed(_logger, "The assignment", removed.CurrentMessage)).PassUp<ConnectionAssignmentView>();
        }

        ConnectionGrantsLog<ConnectionAssignments>.Unassigned(_logger, purpose, organizationId);

        // The assignment is taken off whatever the read of its grant answers, so a grant that cannot be read is in the success's messages.
        var view = await ViewOf(assignment, cancellationToken).ConfigureAwait(false);
        if (view.IsCancelled)
            return view;

        return view.IsFailure ? Result<ConnectionAssignmentView>.Succeeded(Shown(assignment, grant: null), [.. view.WithoutValue().Messages]) : view;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<ConnectionAssignmentView>>> List(Guid organizationId, CancellationToken cancellationToken = default)
    {
        var tenant = await _scope.TenantOf(OrganizationRights.Read, organizationId, cancellationToken).ConfigureAwait(false);
        if (!tenant.HasSucceeded(out _))
        {
            return tenant.PassUp<IReadOnlyList<ConnectionAssignmentView>>();
        }

        var all = await _assignments.Get(cancellationToken).ConfigureAwait(false);
        // 2.0 (FDW-7030): a failed or cancelled read passes up whole with Caused, keeping its code; only a read with no rows is a new failure.
        if (!all.HasSucceeded(out var allValue))
        {
            return all.Caused(ConnectionGrantsLog<ConnectionAssignments>.ReadFailed(_logger, $"The assignments of organization '{organizationId}'", all.CurrentMessage)).WithoutValue().PassUp<IReadOnlyList<ConnectionAssignmentView>>();
        }

        if (allValue is null)
        {
            return Failure.From(ConnectionGrantsLog<ConnectionAssignments>.ReadFailed(_logger, $"The assignments of organization '{organizationId}'", all.CurrentMessage));
        }

        var views = new List<ConnectionAssignmentView>();
        foreach (var assignment in allValue.Where(row => row.OrganizationId == organizationId && InForce(row)))
        {
            var view = await ViewOf(assignment, cancellationToken).ConfigureAwait(false);
            if (!view.HasSucceeded(out var viewValue))
            {
                return view.PassUp<IReadOnlyList<ConnectionAssignmentView>>();
            }

            views.Add(viewValue!);
        }

        return Result<IReadOnlyList<ConnectionAssignmentView>>.Succeeded(views);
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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IConnectionGrantImplementationConfiguration>> CheckGrant(
        Guid organizationId, Guid tenantId, string purpose, Guid grantId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(purpose))
        {
            return Failure.From(ConnectionGrantsLog<ConnectionAssignments>.FieldRequired(_logger, "purpose"));
        }

        // A failed read is passed up with its own code; only a grant that is not there answers GrantIdNotFound (FDW-8952).
        var read = (await _grants.Get(grantId, cancellationToken).ConfigureAwait(false)).WhenAbsent(
            () => Failure.From(ConnectionGrantsLog<ConnectionAssignments>.GrantIdNotFound(_logger, grantId)));
        if (!read.HasSucceeded(out var readValue))
        {
            return read;
        }

        var grant = readValue!;
        if (grant.GranteeTenantId != tenantId)
        {
            return Failure.From(ConnectionGrantsLog<ConnectionAssignments>.NotTheTenantsGrant(_logger, grantId, organizationId));
        }

        return string.Equals(grant.Purpose, purpose, StringComparison.OrdinalIgnoreCase)
            ? read
            : Failure.From(ConnectionGrantsLog<ConnectionAssignments>.PurposeDiffers(_logger, grantId, grant.Purpose, purpose));
    }

    // The assignment in force of an organization for a purpose; Success with a null value when there is none.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IConnectionAssignmentImplementationConfiguration?>> Find(Guid organizationId, string purpose, CancellationToken cancellationToken)
    {
        var all = await _assignments.Get(cancellationToken).ConfigureAwait(false);
        // 2.0 (FDW-7030): a failed or cancelled read passes up whole with Caused, keeping its code; only a read with no rows is a new failure.
        if (!all.HasSucceeded(out var allValue))
        {
            return all.Caused(ConnectionGrantsLog<ConnectionAssignments>.ReadFailed(_logger, $"The assignments of organization '{organizationId}'", all.CurrentMessage)).WithoutValue().PassUp<IConnectionAssignmentImplementationConfiguration?>();
        }

        if (allValue is null)
        {
            return Failure.From(ConnectionGrantsLog<ConnectionAssignments>.ReadFailed(_logger, $"The assignments of organization '{organizationId}'", all.CurrentMessage));
        }

        return allValue.FirstOrDefault(row => row.OrganizationId == organizationId && InForce(row)
                && string.Equals(row.Purpose, purpose, StringComparison.OrdinalIgnoreCase)) is { } found
            ? Result<IConnectionAssignmentImplementationConfiguration?>.Succeeded(found)
            : Result<IConnectionAssignmentImplementationConfiguration?>.NoValue();
    }

    // The assignment with the connection and folder of its grant; when the grant is gone the connection and folder are not stated. A grant that could not
    // be read is not one that is gone, and passes up.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<ConnectionAssignmentView>> ViewOf(IConnectionAssignmentImplementationConfiguration assignment, CancellationToken cancellationToken)
    {
        var grant = await _grants.Get(assignment.GrantId, cancellationToken).ConfigureAwait(false);
        if (grant.IsCancelled)
            return grant.PassUp<ConnectionAssignmentView>();

        if (grant.IsFailure && !FailureCategory.IsMissing(grant))
            return grant.PassUp<ConnectionAssignmentView>();

        _ = grant.HasSucceeded(out var found);
        return Result<ConnectionAssignmentView>.Succeeded(Shown(assignment, found));
    }

    private static ConnectionAssignmentView Shown(IConnectionAssignmentImplementationConfiguration assignment, IConnectionGrantImplementationConfiguration? grant) =>
        new(assignment.OrganizationId, assignment.Purpose, assignment.GrantId, grant?.ConnectionName, grant?.FolderPath, assignment.BaseFolder);
}
