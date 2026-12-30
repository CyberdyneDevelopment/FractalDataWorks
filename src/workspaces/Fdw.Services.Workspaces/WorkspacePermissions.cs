using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authorization;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.Workspaces.Logging;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>
/// Creates and removes a workspace's own permissions through the permission and role-permission providers.
/// </summary>
/// <remarks>
/// <para>
/// Written as ordinary permission rows, domain and implementation <c>Permission</c> like every seeded
/// one, with <c>PermissionDomain</c> <c>workspaces</c>, <c>Resource</c> <c>workspaces/{id}</c> and
/// <c>Action</c> <c>view</c> or <c>query</c>, so the name is <c>{Resource}:{Action}</c> as every seeded
/// permission's is. Scope is <c>tenant</c>: a workspace belongs to one tenant, and so do its permissions.
/// </para>
/// <para>
/// Removal takes the grants first and the permission second. The other order leaves grants pointing
/// at nothing; this order can at worst leave a permission nobody holds, which grants nothing.
/// </para>
/// </remarks>
public sealed class WorkspacePermissions : IWorkspacePermissions
{
    private const string PermissionDomainName = "Permission";

    private readonly IPermissionConfigurationProvider _permissions;
    private readonly IRolePermissionConfigurationProvider _grants;
    private readonly ILogger<WorkspacePermissions> _logger;

    /// <summary>Initializes a new instance of the <see cref="WorkspacePermissions"/> class.</summary>
    /// <param name="permissions">Reads and writes permission rows.</param>
    /// <param name="grants">Reads and removes role grants of them.</param>
    /// <param name="logger">The logger.</param>
    public WorkspacePermissions(
        IPermissionConfigurationProvider permissions,
        IRolePermissionConfigurationProvider grants,
        ILogger<WorkspacePermissions>? logger = null)
    {
        _permissions = permissions;
        _grants = grants;
        _logger = logger ?? NullLogger<WorkspacePermissions>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Create(Guid workspaceId, string workspaceName, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(workspaceName))
            return Failure.From(WorkspacePermissionsLog<WorkspacePermissions>.WorkspaceNameRequired(_logger, workspaceId));

        WorkspacePermissionsLog<WorkspacePermissions>.CreatingPermissions(_logger, workspaceName, workspaceId.ToString("D", CultureInfo.InvariantCulture));

        var view = await Ensure(workspaceId, workspaceName, WorkspacePermissionNames.ViewAction, "View", cancellationToken).ConfigureAwait(false);
        return view.IsSuccess
            ? await Ensure(workspaceId, workspaceName, WorkspacePermissionNames.QueryAction, "Query the data sets of", cancellationToken).ConfigureAwait(false)
            : view;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Remove(Guid workspaceId, CancellationToken cancellationToken = default)
    {
        WorkspacePermissionsLog<WorkspacePermissions>.RemovingPermissions(_logger, workspaceId.ToString("D", CultureInfo.InvariantCulture));

        var view = await Retire(WorkspacePermissionNames.For(workspaceId, WorkspacePermissionNames.ViewAction), cancellationToken).ConfigureAwait(false);
        return view.IsSuccess
            ? await Retire(WorkspacePermissionNames.For(workspaceId, WorkspacePermissionNames.QueryAction), cancellationToken).ConfigureAwait(false)
            : view;
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Ensure(Guid workspaceId, string workspaceName, string action, string verb, CancellationToken cancellationToken)
    {
        var name = WorkspacePermissionNames.For(workspaceId, action);
        var existing = await _permissions.Get(name, cancellationToken).ConfigureAwait(false);
        // A None is a permission not yet made: the Ensure goes on to create it (the 1.x null). A failure or cancel is passed on.
        if (!existing.HasSucceeded(out var existingValue) && !existing.IsNone) return Failed("read", name, existing);
        if (existingValue is not null)
        {
            WorkspacePermissionsLog<WorkspacePermissions>.PermissionAlreadyExists(_logger, name);
            return Result.Succeeded();
        }

        var permission = new PermissionImplementationConfiguration
        {
            Name = name,
            Domain = PermissionDomainName,
            Implementation = PermissionDomainName,
            PermissionDomain = "workspaces",
            Resource = WorkspacePermissionNames.Resource(workspaceId),
            Action = action,
            Scope = "tenant",
            DisplayName = $"{verb} workspace {workspaceName}",
            Description = $"{verb} the workspace '{workspaceName}' only. Created with the workspace and removed with it.",
            Category = "Workspaces",
        };

        var saved = await _permissions.Save(permission, PermissionDomainName, PermissionDomainName, name, cancellationToken).ConfigureAwait(false);
        if (!saved.IsSuccess) return Failed("create", name, saved);

        WorkspacePermissionsLog<WorkspacePermissions>.PermissionCreated(_logger, name, permission.DisplayName);
        return saved;
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Retire(string permissionName, CancellationToken cancellationToken)
    {
        var existing = await _permissions.Get(permissionName, cancellationToken).ConfigureAwait(false);
        if (!existing.HasSucceeded(out var existingValue)) return Failed("read", permissionName, existing);
        if (existingValue is not { } permission)
        {
            WorkspacePermissionsLog<WorkspacePermissions>.PermissionAbsent(_logger, permissionName);
            return Result.Succeeded();
        }

        var grants = await _grants
            .Find<RolePermissionImplementationConfiguration>(grant => grant.PermissionId == permission.Id, cancellationToken)
            .ConfigureAwait(false);
        if (!grants.HasSucceeded(out var grantsValue)) return Failed("read the grants of", permissionName, grants);
        if (grantsValue is not { } held)
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceLoadReturnedNoValue"), _logger,
                ResultDetails.Create("name", permissionName));
        }

        foreach (var grant in held)
        {
            var removed = await _grants.Delete(grant.Id, cancellationToken).ConfigureAwait(false);
            if (!removed.IsSuccess) return Failed("remove a grant of", permissionName, removed);
            WorkspacePermissionsLog<WorkspacePermissions>.GrantRemoved(_logger, permissionName, grant.RoleId.ToString("D", CultureInfo.InvariantCulture));
        }

        var deleted = await _permissions.Delete(permission.Id, cancellationToken).ConfigureAwait(false);
        if (!deleted.IsSuccess) return Failed("remove", permissionName, deleted);

        WorkspacePermissionsLog<WorkspacePermissions>.PermissionRemoved(_logger, permissionName, held.Count);
        return deleted;
    }

    // The provider has already logged its own failure; this records which step of which permission it
    // was, with the failure's own message (a failure the connection answers, such as a deadlock, carries no result code), and hands the failure back unchanged.
    // The caller reads the message inside its check that the step failed (FDW057).
    // The step's answer, passed on as it came. A failure is logged as the step that failed, with its reason; a cancel is not a failed step and is passed on unlogged.
    [ReturnsResultCodes]
    [ReturnsCodesOfArgument(nameof(failure))]
    private Result Failed(string step, string permissionName, Result failure)
    {
        if (failure.IsFailure)
            WorkspacePermissionsLog<WorkspacePermissions>.PermissionStepFailed(_logger, step, permissionName, failure.FailureReason().Message);
        return failure;
    }

    [ReturnsResultCodes]
    [ReturnsCodesOfArgument(nameof(failure))]
    private Result Failed<T>(string step, string permissionName, Result<T> failure) => Failed(step, permissionName, failure.WithoutValue());
}
