using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Workspaces.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>
/// Retires one member, relationship, resource, role or item type row of a workspace by its Id through the gateway (FDW-7024, FDW-7093).
/// </summary>
public sealed class WorkspaceChildRetirement : IWorkspaceChildRetirement
{
    private const string MemberContainer = "WorkspaceMember";
    private const string RelationshipContainer = "WorkspaceRelationship";
    private const string ResourceContainer = "WorkspaceResource";
    private const string RoleContainer = "WorkspaceRole";
    private const string RoleRightContainer = "WorkspaceRoleRight";
    private const string ItemTypeContainer = "WorkspaceItemType";

    private readonly IConfigurationGatewayProvider _gateways;
    private readonly string _dataStoreName;
    private readonly string _pathName;
    private readonly ILogger<WorkspaceChildRetirement> _logger;

    /// <summary>Initializes a new instance of the <see cref="WorkspaceChildRetirement"/> class.</summary>
    /// <param name="gateways">Supplies the configuration gateway the workspace rows live on.</param>
    /// <param name="dataStoreName">The configuration connection the workspace rows live on.</param>
    /// <param name="pathName">The schema the workspace rows live in.</param>
    /// <param name="logger">The logger.</param>
    public WorkspaceChildRetirement(IConfigurationGatewayProvider gateways, string dataStoreName, string pathName, ILogger<WorkspaceChildRetirement>? logger = null)
    {
        _gateways = gateways;
        _dataStoreName = dataStoreName;
        _pathName = pathName;
        _logger = logger ?? NullLogger<WorkspaceChildRetirement>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> RemoveMember(
        IWorkspaceImplementationConfiguration workspace, WorkspaceMemberConfiguration member, CancellationToken cancellationToken = default)
    {
        var retired = await Retire(workspace.Name, MemberContainer, member.Id, cancellationToken).ConfigureAwait(false);
        if (retired.IsFailure) return retired;

        workspace.Members.Remove(member);
        return retired;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> DetachRelationship(
        IWorkspaceImplementationConfiguration workspace, WorkspaceRelationshipConfiguration relationship, CancellationToken cancellationToken = default)
    {
        var retired = await Retire(workspace.Name, RelationshipContainer, relationship.Id, cancellationToken).ConfigureAwait(false);
        if (retired.IsFailure) return retired;

        workspace.Relationships.Remove(relationship);
        return retired;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> DetachResource(
        IWorkspaceImplementationConfiguration workspace, WorkspaceResourceConfiguration resource, CancellationToken cancellationToken = default)
    {
        var retired = await Retire(workspace.Name, ResourceContainer, resource.Id, cancellationToken).ConfigureAwait(false);
        if (retired.IsFailure) return retired;

        workspace.Resources.Remove(resource);
        return retired;
    }

    /// <inheritdoc />
    /// <remarks>The role first: once it is gone its rights give nobody anything, so a failure after that leaves rows that mean nothing and is still reported.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> RemoveRole(
        IWorkspaceImplementationConfiguration workspace, WorkspaceRoleConfiguration role, CancellationToken cancellationToken = default)
    {
        var retired = await Retire(workspace.Name, RoleContainer, role.Id, cancellationToken).ConfigureAwait(false);
        if (!retired.IsSuccess) return retired;

        workspace.Roles.Remove(role);
        foreach (var right in WorkspaceRoles.RightsOf(workspace, role.Name))
        {
            var removed = await RemoveRoleRight(workspace, right, cancellationToken).ConfigureAwait(false);
            if (!removed.IsSuccess) return removed;
        }

        return retired;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> RemoveRoleRight(
        IWorkspaceImplementationConfiguration workspace, WorkspaceRoleRightConfiguration right, CancellationToken cancellationToken = default)
    {
        var retired = await Retire(workspace.Name, RoleRightContainer, right.Id, cancellationToken).ConfigureAwait(false);
        if (!retired.IsSuccess) return retired;

        workspace.RoleRights.Remove(right);
        return retired;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> RemoveItemType(
        IWorkspaceImplementationConfiguration workspace, WorkspaceItemTypeConfiguration itemType, CancellationToken cancellationToken = default)
    {
        var retired = await Retire(workspace.Name, ItemTypeContainer, itemType.Id, cancellationToken).ConfigureAwait(false);
        if (!retired.IsSuccess) return retired;

        workspace.ItemTypes.Remove(itemType);
        return retired;
    }

    // One row retired by its Logical key (its Id) on its own container, marked deleted.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Retire(string workspaceName, string container, Guid childId, CancellationToken cancellationToken)
    {
        if (_pathName.Length == 0)
            return Failure.From(WorkspaceChildRetirementLog<WorkspaceChildRetirement>.PathNotDeclared(_logger, _dataStoreName, container));

        var childText = childId.ToString("D", CultureInfo.InvariantCulture);
        var gateway = _gateways.Get(_dataStoreName);
        if (gateway.IsCancelled)
            return gateway.WithoutValue();

        if (!gateway.HasSucceeded(out var gatewayValue))
            return gateway.Caused(WorkspaceChildRetirementLog<WorkspaceChildRetirement>.RetireFailed(_logger, workspaceName, container, childText, gateway.FailureReason().Message)).WithoutValue();

        var retired = await gatewayValue!.Execute<ConfigurationWriteResult>(
            new ConfigurationRetireCommand((KeyTypeBase)KeyTypes.ByName("Logical"), [childId], markDeleted: true),
            new DataStoreTarget(_dataStoreName, _pathName, container), cancellationToken).ConfigureAwait(false);
        if (retired.IsCancelled)
            return retired.WithoutValue();

        if (retired.IsFailure)
            return retired.Caused(WorkspaceChildRetirementLog<WorkspaceChildRetirement>.RetireFailed(_logger, workspaceName, container, childText, retired.FailureReason().Message)).WithoutValue();

        WorkspaceChildRetirementLog<WorkspaceChildRetirement>.Retired(_logger, workspaceName, container, childText);
        return Result.Succeeded();
    }
}
