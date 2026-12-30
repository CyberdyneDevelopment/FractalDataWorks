using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Commands.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Commands;
using Fdw.Services.Workspaces.Logging;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>
/// Places a new data set, data store, pipeline or calculation in the default workspace of its owner's default organization (FDW-3692): one
/// <c>Owns</c> resource row, written in the unit of work that makes the thing, so nothing is made that sits in no workspace.
/// </summary>
/// <remarks>
/// The owner of a thing is the tenant the caller is acting in. The tenant's default organization names its default workspace
/// (<c>DefaultWorkspaceId</c>), and the thing goes there. Nothing here guesses: a caller in no tenant, a tenant without a default
/// organization, a default workspace that is not there and a kind that is not a workspace resource kind each fail with a code that says
/// so, and the failure takes the thing with it. Every organization has a default workspace, so one that names none is a failure too. The default organization is read from <c>tenant.Organization</c> in the same unit of work,
/// not through <c>IOrganizationConfigurationProvider</c>, whose reads are not part of that unit. The
/// row is inserted under the workspace's current configuration row without re-saving the workspace, so making a thousand data sets does not
/// rewrite the workspace a thousand times.
/// </remarks>
public sealed class DefaultWorkspacePlacement : IConfigurationPlacement
{
    private const string OrganizationContainer = "Organization";
    private const string ConfigurationContainer = "WorkspaceConfiguration";
    private const string ResourceContainer = "WorkspaceResource";
    private const string ItemTypeContainer = "WorkspaceItemType";
    private const string OwnsRelationship = "Owns";

    private readonly IAuthenticationContextAccessor _authentication;
    private readonly string _dataStoreName;
    private readonly string _pathName;
    private readonly string _organizationPathName;
    private readonly IServiceScopeFactory? _scopes;
    private readonly ILogger<DefaultWorkspacePlacement> _logger;

    /// <summary>Initializes a new instance of the <see cref="DefaultWorkspacePlacement"/> class.</summary>
    /// <param name="authentication">The accessor of the caller's authentication context: the tenant it acts in and the user it is.</param>
    /// <param name="dataStoreName">The configuration connection the workspace and organization rows live on.</param>
    /// <param name="pathName">The schema the workspace rows live in.</param>
    /// <param name="organizationPathName">The schema the organization rows live in.</param>
    /// <param name="logger">The logger.</param>
    /// <remarks>A placement built here places no member in a place its write states: <see cref="PlaceIn"/> refuses, as it cannot ask who may add to a workspace.</remarks>
    public DefaultWorkspacePlacement(
        IAuthenticationContextAccessor authentication,
        string dataStoreName,
        string pathName,
        string organizationPathName,
        ILogger<DefaultWorkspacePlacement>? logger = null)
        : this(authentication, null, dataStoreName, pathName, organizationPathName, logger)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="DefaultWorkspacePlacement"/> class that also places a member in the workspace its write states (FDW-9475).</summary>
    /// <param name="authentication">The accessor of the caller's authentication context: the tenant it acts in and the user it is.</param>
    /// <param name="scopes">Opens the scope a stated workspace is read and judged in: the workspace provider and <see cref="IWorkspaceAccessPolicy"/>, which is scoped.
    /// <see langword="null"/> when the host gives none, and then a stated workspace is refused.</param>
    /// <param name="dataStoreName">The configuration connection the workspace and organization rows live on.</param>
    /// <param name="pathName">The schema the workspace rows live in.</param>
    /// <param name="organizationPathName">The schema the organization rows live in.</param>
    /// <param name="logger">The logger.</param>
    public DefaultWorkspacePlacement(
        IAuthenticationContextAccessor authentication,
        IServiceScopeFactory? scopes,
        string dataStoreName,
        string pathName,
        string organizationPathName,
        ILogger<DefaultWorkspacePlacement>? logger = null)
    {
        _authentication = authentication;
        _scopes = scopes;
        _dataStoreName = dataStoreName;
        _pathName = pathName;
        _organizationPathName = organizationPathName;
        _logger = logger ?? NullLogger<DefaultWorkspacePlacement>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Place(PlacementRequest request, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        var refused = KindRefusal(request);
        if (!refused.IsSuccess) return refused;

        var caller = Caller(request);
        if (!caller.HasSucceeded(out var callerValue)) return caller.PassUp();

        var organization = await DefaultOrganization(request, callerValue.TenantId, unit, cancellationToken).ConfigureAwait(false);
        if (!organization.HasSucceeded(out var organizationValue) || organizationValue is not { } defaultOrganization) return organization.PassUp();

        // Every organization has a default workspace. One that names none is refused, so nothing is made that sits in no workspace.
        if (defaultOrganization.DefaultWorkspaceId is not { } workspaceId || workspaceId == Guid.Empty)
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("DefaultWorkspaceMissing"), _logger,
                ResultDetails.Create("name", request.Name, "organization", defaultOrganization.Name, "reason", "it names no default workspace"));
        }

        var parent = await ParentKeys(request, defaultOrganization.Name, workspaceId, unit, cancellationToken).ConfigureAwait(false);
        if (!parent.HasSucceeded(out var parentValue) || parentValue is not { } foreignKey) return parent.PassUp();

        DefaultWorkspaceLog<DefaultWorkspacePlacement>.Placing(_logger, request.Name, request.Kind, workspaceId, defaultOrganization.Id);
        return await Insert(request, callerValue.UserId, foreignKey, unit, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The stated workspace is read by its name as the caller, so a workspace that is not there or is another tenant's is the same refusal (<c>WorkspaceNotVisible</c>), and the
    /// caller must be one who may add items of the type to it (<see cref="IWorkspaceAccessPolicy.MayAddItems"/>): its owner, a member whose role adds them, or a holder of <c>workspaces:write</c>. Asked
    /// before the unit that makes the member opens: the read and the policy use connections of their own, and one opened while the unit holds locks can wait on a second write that
    /// waits on the unit, a deadlock the server cannot see (FDW-9475, scn4). Every refusal refuses the member; none places it in the default workspace.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<Guid>> ResolvePlace(PlacementRequest request, string place, CancellationToken cancellationToken = default)
    {
        var refused = KindRefusal(request);
        if (!refused.IsSuccess) return refused.PassUp<Guid>();

        var caller = Caller(request);
        if (!caller.HasSucceeded(out _)) return caller.PassUp<Guid>();

        DefaultWorkspaceLog<DefaultWorkspacePlacement>.PlacingInStated(_logger, request.Name, request.Kind, place);
        return await StatedWorkspace(request, place, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <remarks>
    /// One <c>Owns</c> row is inserted under the workspace's current configuration row, read in the unit, as a default placement would be. Nothing is read outside the unit.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> PlaceIn(PlacementRequest request, Guid workspaceId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        var refused = KindRefusal(request);
        if (!refused.IsSuccess) return refused;

        var caller = Caller(request);
        if (!caller.HasSucceeded(out var callerValue)) return caller.PassUp();

        var place = workspaceId.ToString("D");
        var parent = await ParentKeys(request, place, workspaceId, unit, cancellationToken).ConfigureAwait(false);
        if (!parent.HasSucceeded(out var parentValue) || parentValue is not { } foreignKey) return parent.PassUp();

        DefaultWorkspaceLog<DefaultWorkspacePlacement>.PlacedInStated(_logger, request.Name, request.Kind, place, workspaceId);
        return await Insert(request, callerValue.UserId, foreignKey, unit, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IFilterNode>> InWorkspace(IReadOnlyList<string> kinds, string workspace, CancellationToken cancellationToken = default)
    {
        var viewed = await Judged(
            workspace, (access, read) => SeesAll(access, read, kinds, cancellationToken), () => DefaultWorkspaceLog<DefaultWorkspacePlacement>.WorkspaceReadUnavailable(_logger, workspace), cancellationToken)
            .ConfigureAwait(false);
        return !viewed.HasSucceeded(out var workspaceId)
            ? viewed.PassUp<IFilterNode>()
            : Result<IFilterNode>.Succeeded(new RelatedRowsFilter
            {
                TargetContainerName = ResourceContainer,
                KeyConditions = [(nameof(WorkspaceResourceConfiguration.Id), nameof(WorkspaceResourceConfiguration.ResourceId))],
                TargetFilter = new FilterGroup
                {
                    Operator = LogicalOperator.And,
                    Nodes =
                    [
                        Condition("IsCurrent", "Equal", true),
                        Condition("IsDeleted", "Equal", false),
                        Condition("WorkspaceConfigurationId", "Equal", workspaceId),
                        Condition(nameof(WorkspaceResourceConfiguration.ResourceType), "In", kinds.Cast<object?>().ToList()),
                    ],
                },
            });
    }

    private static FilterCondition Condition(string column, string comparison, object value)
        => new() { PropertyName = column, Operator = FilterOperators.ByName(comparison), Value = value };

    // The workspace a write states, which the caller must be allowed to add to. Its Id, or the refusal.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Task<Result<Guid>> StatedWorkspace(PlacementRequest request, string place, CancellationToken cancellationToken)
        => Judged(
            place, (access, workspace) => access.MayAddItems(workspace, request.Kind, cancellationToken),
            () => DefaultWorkspaceLog<DefaultWorkspacePlacement>.StatedPlacementUnavailable(_logger, request.Name, request.Kind, place), cancellationToken);

    // A list limited to a workspace names what the workspace holds, so the caller must be shown the items of every type it lists.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result> SeesAll(
        IWorkspaceAccessPolicy access, IWorkspaceImplementationConfiguration workspace, IReadOnlyList<string> kinds, CancellationToken cancellationToken)
    {
        foreach (var kind in kinds)
        {
            var seen = await access.MayViewItems(workspace, kind, cancellationToken).ConfigureAwait(false);
            if (!seen.IsSuccess) return seen;
        }

        return Result.Succeeded();
    }

    // A workspace read by its name as the caller and judged by the access policy, in a scope of its own (the policy is scoped). Its Id, or the refusal.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<Guid>> Judged(
        string place, Func<IWorkspaceAccessPolicy, IWorkspaceImplementationConfiguration, Task<Result>> judge, Func<IGenericMessage> unavailable,
        CancellationToken cancellationToken)
    {
        if (_scopes is null)
            return Failure.From(unavailable());

        using var scope = _scopes.CreateScope();
        if (scope.ServiceProvider.GetService<IWorkspaceConfigurationProvider>() is not { } workspaces
            || scope.ServiceProvider.GetService<IWorkspaceAccessPolicy>() is not { } access)
            return Failure.From(unavailable());

        var read = await workspaces.Get(place, cancellationToken).ConfigureAwait(false);
        if (read.IsCancelled || read.IsFailure) return read.PassUp<Guid>();
        if (!read.HasSucceeded(out var readValue) || readValue is not { } workspace) return WorkspaceAccessRefusals.Absent<Guid>(place, _logger);

        var permitted = await judge(access, workspace).ConfigureAwait(false);
        return permitted.IsSuccess ? Result<Guid>.Succeeded(workspace.Id) : permitted.PassUp<Guid>();
    }

    // The tenant the caller acts in and the user it is, which the placement records as the one who placed the thing.
    [ReturnsResultCodeRange(101000, 101001)]
    private Result<(Guid TenantId, Guid UserId)> Caller(PlacementRequest request)
    {
        if (_authentication.Current is not { ActiveTenantId: { } tenantId } caller)
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("PlacementTenantUnknown"), _logger, ResultDetails.Create("name", request.Name));
        }

        return Guid.TryParse(caller.UserId, out var userId)
            ? Result<(Guid TenantId, Guid UserId)>.Succeeded((tenantId, userId))
            : Failure.From(
                WorkspacesResultCodes.ByName("PlacementUserUnknown"), _logger, ResultDetails.Create("name", request.Name));
    }

    // The tenant's default organization, which names the default workspace. The organization is a real row the tenant's founding made.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<DefaultOrganizationRow>> DefaultOrganization(
        PlacementRequest request, Guid tenantId, ConfigurationWriteScope unit, CancellationToken cancellationToken)
    {
        var read = await unit.Read<IEnumerable<DefaultOrganizationRow>>(
            DefaultOrganizationQuery(tenantId), new DataStoreTarget(_dataStoreName, _organizationPathName, OrganizationContainer), cancellationToken).ConfigureAwait(false);
        return DefaultOrganizationOf(request, read);
    }

    private IDataCommand DefaultOrganizationQuery(Guid tenantId) =>
        new QueryCommandBuilder<DefaultOrganizationRow>(_dataStoreName, _organizationPathName, OrganizationContainer)
            .Where("TenantId", tenantId)
            .Where("IsDefault", true)
            .Where("IsCurrent", true)
            .Where("IsDeleted", false)
            .Build().Command;

    // The answer of the default organization's read, from a unit or from a gateway.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result<DefaultOrganizationRow> DefaultOrganizationOf(PlacementRequest request, Result<IEnumerable<DefaultOrganizationRow>> read)
    {
        if (read.IsNone)
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("DefaultOrganizationMissing"), _logger,
                ResultDetails.Create("name", request.Name, "reason", "the tenant has no default organization"));
        }

        if (read.IsCancelled || read.IsFailure) return read.PassUp<DefaultOrganizationRow>();

        // No rows is a None, and it is the not-found below, as a 1.x null was (FDW-8934).
        if (!read.HasSucceeded(out var readValue) || readValue?.FirstOrDefault() is not { } organization)
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("DefaultOrganizationMissing"), _logger,
                ResultDetails.Create("name", request.Name, "reason", "the tenant has no default organization"));
        }

        return Result<DefaultOrganizationRow>.Succeeded(organization);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<bool>> JudgeDefaultPlace(PlacementRequest request, CancellationToken cancellationToken = default)
    {
        var refused = KindRefusal(request);
        if (!refused.IsSuccess) return refused.PassUp<bool>();

        var caller = Caller(request);
        if (!caller.HasSucceeded(out var callerValue)) return caller.PassUp<bool>();

        if (_scopes is null)
            return Failure.From(DefaultWorkspaceLog<DefaultWorkspacePlacement>.DefaultPlaceUnjudged(_logger, request.Name, request.Kind));

        using var scope = _scopes.CreateScope();
        if (scope.ServiceProvider.GetService<IConfigurationGatewayProvider>() is not { } gateways
            || scope.ServiceProvider.GetService<IWorkspaceConfigurationProvider>() is not { } workspaces
            || scope.ServiceProvider.GetService<IWorkspaceAccessPolicy>() is not { } access)
            return Failure.From(DefaultWorkspaceLog<DefaultWorkspacePlacement>.DefaultPlaceUnjudged(_logger, request.Name, request.Kind));

        var found = await DefaultWorkspaceId(gateways, request, callerValue.TenantId, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var workspaceId)) return found.PassUp<bool>();

        var read = await workspaces.Get(workspaceId, cancellationToken).ConfigureAwait(false);
        if (read.IsCancelled || read.IsFailure) return read.PassUp<bool>();
        if (!read.HasSucceeded(out var readValue) || readValue is not { } workspace) return Result<bool>.Succeeded(false);

        var permitted = await access.MayAddItems(workspace, request.Kind, cancellationToken).ConfigureAwait(false);
        if (permitted.IsSuccess) return Result<bool>.Succeeded(true);
        if (!permitted.IsFailure || !WorkspaceAccessRefusals.IsRefusal(permitted)) return permitted.PassUp<bool>();

        permitted.LogAndEnd(reason => DefaultWorkspaceLog<DefaultWorkspacePlacement>.DefaultPlaceRefused(_logger, request.Name, request.Kind, reason.Message));
        return Result<bool>.Succeeded(false);
    }

    // The default workspace of the tenant's default organization, read outside a unit of work.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<Guid>> DefaultWorkspaceId(
        IConfigurationGatewayProvider gateways, PlacementRequest request, Guid tenantId, CancellationToken cancellationToken)
    {
        var gateway = gateways.Get(_dataStoreName);
        if (!gateway.HasSucceeded(out var gatewayValue)) return gateway.PassUp<Guid>();

        var rows = await gatewayValue!.Execute<IEnumerable<DefaultOrganizationRow>>(
            DefaultOrganizationQuery(tenantId), new DataStoreTarget(_dataStoreName, _organizationPathName, OrganizationContainer), useCache: false, cancellationToken).ConfigureAwait(false);
        var organization = DefaultOrganizationOf(request, rows);
        if (!organization.HasSucceeded(out var organizationValue) || organizationValue is not { } defaultOrganization) return organization.PassUp<Guid>();

        return defaultOrganization.DefaultWorkspaceId is { } workspaceId && workspaceId != Guid.Empty
            ? Result<Guid>.Succeeded(workspaceId)
            : Failure.From(
                WorkspacesResultCodes.ByName("DefaultWorkspaceMissing"), _logger,
                ResultDetails.Create("name", request.Name, "organization", defaultOrganization.Name, "reason", "it names no default workspace"));
    }

    // The key values of the workspace's current configuration row, read in the unit, then the foreign key the resource container
    // declares to it, filled from them.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyDictionary<string, object?>>> ParentKeys(
        PlacementRequest request, string organizationName, Guid workspaceId, ConfigurationWriteScope unit, CancellationToken cancellationToken)
    {
        var container = unit.Container(_pathName, ConfigurationContainer);
        if (!container.HasSucceeded(out var containerValue) || containerValue is not { } parentContainer) return container.PassUp<IReadOnlyDictionary<string, object?>>();

        var query = new QueryCommandBuilder<Dictionary<string, object?>>(_dataStoreName, _pathName, ConfigurationContainer)
            .Where("Id", workspaceId)
            .Where("IsCurrent", true)
            .Where("IsDeleted", false)
            .Build().Command;
        var rows = await unit.Read<IEnumerable<Dictionary<string, object?>>>(
            query,
            new DataStoreTarget(_dataStoreName, _pathName, ConfigurationContainer), cancellationToken).ConfigureAwait(false);
        if (rows.IsCancelled || rows.IsFailure) return rows.PassUp<IReadOnlyDictionary<string, object?>>();

        if (!rows.HasSucceeded(out var rowsValue) || rowsValue?.FirstOrDefault() is not { } current)
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("DefaultWorkspaceMissing"), _logger,
                ResultDetails.Create("name", request.Name, "organization", organizationName, "reason", workspaceId.ToString("D")));
        }

        var held = await HoldsType(request, organizationName, workspaceId, unit, cancellationToken).ConfigureAwait(false);
        return !held.IsSuccess
            ? held.PassUp<IReadOnlyDictionary<string, object?>>()
            : unit.ForeignKeyValues(parentContainer, ResourceContainer, current);
    }

    // A thing goes only into a workspace that holds things of its type, read in the unit like the rest of the workspace.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> HoldsType(
        PlacementRequest request, string place, Guid workspaceId, ConfigurationWriteScope unit, CancellationToken cancellationToken)
    {
        var query = new QueryCommandBuilder<Dictionary<string, object?>>(_dataStoreName, _pathName, ItemTypeContainer)
            .Where("WorkspaceConfigurationId", workspaceId)
            .Where("IsCurrent", true)
            .Where("IsDeleted", false)
            .Build().Command;
        var rows = await unit.Read<IEnumerable<Dictionary<string, object?>>>(
            query, new DataStoreTarget(_dataStoreName, _pathName, ItemTypeContainer), cancellationToken).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue)) return rows.PassUp();

        var itemType = WorkspaceItemTypes.ByName(request.Kind);
        List<string> held = [.. (rowsValue ?? []).Select(row => row.TryGetValue("Name", out var name) ? name as string : null).OfType<string>()];
        return held.Contains(WorkspaceItemTypes.Governing(itemType).Name, StringComparer.Ordinal)
            ? Result.Succeeded()
            : WorkspaceItemAllowance.Refusal(place, itemType, held, _logger);
    }

    // One Owns row under the default workspace's current configuration row. It is inserted, never saved over a current row, so the workspace
    // keeps its version and every resource it already holds.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Insert(
        PlacementRequest request, Guid userId, IReadOnlyDictionary<string, object?> foreignKey, ConfigurationWriteScope unit, CancellationToken cancellationToken)
    {
        var resource = new WorkspaceResourceConfiguration
        {
            Id = Guid.CreateVersion7(),
            Name = request.Name,
            ResourceType = request.Kind,
            ResourceId = request.Id,
            Relationship = OwnsRelationship,
            AddedByUserId = userId,
            // Stamped here for the reason the attach endpoint stamps it: the insert writes every mapped column, so an unset value would
            // overwrite the column default (FDW-793).
            CreateDate = DateTimeOffset.UtcNow,
        };

        return (await unit.Write(
            new WorkspaceResourceConfigurationCommand().Insert(_dataStoreName, _pathName, resource, foreignKey),
            new DataStoreTarget(_dataStoreName, _pathName, ResourceContainer),
            cancellationToken).ConfigureAwait(false)).WithoutValue();
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Reads the current links of the thing in the unit (every relationship: an attachment is a link as the owning row is), then retires each, marked
    /// deleted, in the same unit.  Read as the caller, so
    /// a link the caller's tenant may not see is left by that read (FDW-8470); after the delete commits, the platform retires those in a unit of its own (FDW-8740).
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Unplace(PlacementRequest request, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        if (ReferenceEquals(WorkspaceItemTypes.ByName(request.Kind), WorkspaceItemTypes.NotFound))
            return UnknownKind(request);

        var retired = await RetireLinks(request, null, unit, cancellationToken).ConfigureAwait(false);
        if (!retired.IsSuccess) return retired;

        // The read above is the caller's, so a link in a workspace of another tenant is invisible to it and stays (FDW-8740). Once the delete has committed, the platform
        // looks for what is left and retires it in a unit of its own: a write that must not run on the caller's session.
        unit.AfterCommit(committed => RetireOtherTenantLinks(request, unit, committed));
        return retired;
    }

    // Every current link still naming the deleted thing, in any tenant, read and retired as the platform in a unit of its own. The delete has committed, so a failure says
    // so: the thing is gone and its links are not.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> RetireOtherTenantLinks(PlacementRequest request, ConfigurationWriteScope unit, CancellationToken cancellationToken)
    {
        DefaultWorkspaceLog<DefaultWorkspacePlacement>.UnplacingAsPlatform(_logger, request.Name, request.Kind);
        Result done;
        using (new SystemAuthenticationContextScope(_authentication))
            done = await unit.InOwnUnit(own => RetireLinks(request, null, own, cancellationToken), cancellationToken).ConfigureAwait(false);

        return done.IsFailure
            ? Failure.From(DefaultWorkspaceLog<DefaultWorkspacePlacement>.OtherTenantLinksNotRetired(_logger, request.Name, request.Kind, done.FailureReason().Message))
            : done;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// A member that already has exactly one current <c>Owns</c> link, under the stated workspace, is left as it is. A member with an <c>Owns</c> link under the stated workspace and
    /// others besides keeps that link and the others are retired (an attach as owned writes the link first, then asks this in its unit; FDW-9475, scn4). Otherwise its
    /// <c>Owns</c> links are retired and one is inserted under the stated workspace's current configuration row (the rows an attachment made are left). Either way the member ends with one owner.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Reown(PlacementRequest request, Guid workspaceId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        var refused = KindRefusal(request);
        if (!refused.IsSuccess) return refused;

        var caller = Caller(request);
        if (!caller.HasSucceeded(out var callerValue)) return caller.PassUp();

        var owning = await CurrentLinks(request, OwnsRelationship, unit, cancellationToken).ConfigureAwait(false);
        if (!owning.HasSucceeded(out var owningValue) || owningValue is not { } links) return owning.PassUp();

        var held = links.FirstOrDefault(link => IsUnder(link, workspaceId));
        if (held is not null && links.Count == 1)
        {
            DefaultWorkspaceLog<DefaultWorkspacePlacement>.AlreadyOwnedBy(_logger, request.Name, request.Kind, workspaceId);
            return Result.Succeeded();
        }

        if (held is not null)
        {
            DefaultWorkspaceLog<DefaultWorkspacePlacement>.OtherOwnersRetired(_logger, request.Name, request.Kind, workspaceId, links.Count - 1);
            return await RetireListed(request, [.. links.Where(link => !ReferenceEquals(link, held))], unit, cancellationToken).ConfigureAwait(false);
        }

        var retired = await RetireListed(request, links, unit, cancellationToken).ConfigureAwait(false);
        if (!retired.IsSuccess) return retired;

        var parent = await ParentKeys(request, workspaceId.ToString("D"), workspaceId, unit, cancellationToken).ConfigureAwait(false);
        if (!parent.HasSucceeded(out var parentValue) || parentValue is not { } foreignKey) return parent.PassUp();

        DefaultWorkspaceLog<DefaultWorkspacePlacement>.Reowning(_logger, request.Name, request.Kind, workspaceId);
        return await Insert(request, callerValue.UserId, foreignKey, unit, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Disown(PlacementRequest request, Guid workspaceId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        var refused = KindRefusal(request);
        if (!refused.IsSuccess) return refused;

        var owning = await CurrentLinks(request, OwnsRelationship, unit, cancellationToken).ConfigureAwait(false);
        if (!owning.HasSucceeded(out var owningValue) || owningValue is not { } links) return owning.PassUp();

        var held = links.Where(link => IsUnder(link, workspaceId)).ToList();
        DefaultWorkspaceLog<DefaultWorkspacePlacement>.Disowned(_logger, request.Name, request.Kind, workspaceId, held.Count);
        return await RetireListed(request, held, unit, cancellationToken).ConfigureAwait(false);
    }

    // Whether a link read from the store is one of the workspace's own.
    private static bool IsUnder(Dictionary<string, object?> link, Guid workspaceId)
        => link.TryGetValue("WorkspaceConfigurationId", out var under) && under is Guid id && id == workspaceId;

    // The member's current links, retired in the unit: those of one relationship, or every relationship (an attachment is a link as the owning row is) when none is stated.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> RetireLinks(PlacementRequest request, string? relationship, ConfigurationWriteScope unit, CancellationToken cancellationToken)
    {
        var links = await CurrentLinks(request, relationship, unit, cancellationToken).ConfigureAwait(false);
        return !links.HasSucceeded(out var linksValue) || linksValue is not { } listed
            ? links.PassUp()
            : await RetireListed(request, listed, unit, cancellationToken).ConfigureAwait(false);
    }

    // The member's current links read in the unit: those of one relationship, or of every relationship when none is stated.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<Dictionary<string, object?>>>> CurrentLinks(
        PlacementRequest request, string? relationship, ConfigurationWriteScope unit, CancellationToken cancellationToken)
    {
        var builder = new QueryCommandBuilder<Dictionary<string, object?>>(_dataStoreName, _pathName, ResourceContainer)
            .Where("ResourceType", request.Kind)
            .Where("ResourceId", request.Id);
        if (relationship is not null)
            builder = builder.Where("Relationship", relationship);

        var query = builder.Where("IsCurrent", true).Where("IsDeleted", false).Build().Command;
        var read = await unit.Read<IEnumerable<Dictionary<string, object?>>>(
            query, new DataStoreTarget(_dataStoreName, _pathName, ResourceContainer), cancellationToken).ConfigureAwait(false);
        return read.HasSucceeded(out var readValue) && readValue is not null
            ? Result<IReadOnlyList<Dictionary<string, object?>>>.Succeeded([.. readValue])
            : read.PassUp<IReadOnlyList<Dictionary<string, object?>>>();
    }

    // Each listed link retired in the unit, marked deleted.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> RetireListed(
        PlacementRequest request, IReadOnlyList<Dictionary<string, object?>> links, ConfigurationWriteScope unit, CancellationToken cancellationToken)
    {
        var target = new DataStoreTarget(_dataStoreName, _pathName, ResourceContainer);
        var linkIds = links.Select(link => link.TryGetValue("Id", out var id) ? id : null).OfType<Guid>().ToList();
        if (linkIds.Count != links.Count)
            return Failure.From(DefaultWorkspaceLog<DefaultWorkspacePlacement>.LinkIdNotAnswered(_logger, request.Name, request.Kind));

        DefaultWorkspaceLog<DefaultWorkspacePlacement>.Unplacing(_logger, request.Name, request.Kind, linkIds.Count);
        foreach (var linkId in linkIds)
        {
            var retired = await unit.Write(
                new ConfigurationRetireCommand((KeyTypeBase)KeyTypes.ByName("Logical"), [linkId], markDeleted: true), target, cancellationToken).ConfigureAwait(false);
            if (!retired.HasSucceeded(out _)) return retired.PassUp();
        }

        return Result.Succeeded();
    }

    // A placement and a re-owning both write an Owns link, so both ask the kind (FDW-8980): a kind that is not a workspace resource kind is refused first, then one that
    // states it cannot be owned, each with a code of its own, and nothing is written in its place.
    [ReturnsResultCodes(20045, 90014)]
    private Result KindRefusal(PlacementRequest request)
    {
        var kind = WorkspaceItemTypes.ByName(request.Kind);
        if (ReferenceEquals(kind, WorkspaceItemTypes.NotFound))
            return UnknownKind(request);

        return kind.CanBeOwned
            ? Result.Succeeded()
            : Failure.From(
                WorkspacesResultCodes.ByName("PlacementKindNotOwnable"), _logger,
                ResultDetails.Create("name", request.Name, "kind", request.Kind, "kinds", OwnableItemTypes.Names()));
    }

    [ReturnsResultCodes(20045)]
    private Result UnknownKind(PlacementRequest request) =>
        Failure.From(
            WorkspacesResultCodes.ByName("PlacementKindUnknown"), _logger,
            ResultDetails.Create(
                "name", request.Name,
                "kind", request.Kind,
                "kinds", string.Join(", ", WorkspaceItemTypes.All().Select(kind => kind.Name).OrderBy(name => name, StringComparer.Ordinal))));
}
