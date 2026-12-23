using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Data.Abstractions;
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
/// so, and the failure takes the thing with it. With the setting <c>FoundingMakesDefaultWorkspace</c> off (FDW-4600) no organization has a
/// default workspace to name: nothing is placed and nothing is refused for the lack of one (a kind that is not a workspace resource kind
/// is still refused, as it is the request's own fault). The default organization is read from <c>tenant.Organization</c> in the same unit of work,
/// not through <c>IOrganizationConfigurationProvider</c>, whose reads are not part of that unit. The
/// row is inserted under the workspace's current configuration row without re-saving the workspace, so making a thousand data sets does not
/// rewrite the workspace a thousand times.
/// </remarks>
public sealed class DefaultWorkspacePlacement : IConfigurationPlacement
{
    private const string OrganizationContainer = "Organization";
    private const string WorkspaceContainer = "Workspace";
    private const string ResourceContainer = "WorkspaceResource";
    private const string OwnsRelationship = "Owns";

    private readonly IAuthenticationContextAccessor _authentication;
    private readonly IWorkspaceFoundingPolicy _policy;
    private readonly string _dataStoreName;
    private readonly string _pathName;
    private readonly string _organizationPathName;
    private readonly IServiceScopeFactory? _scopes;
    private readonly ILogger<DefaultWorkspacePlacement> _logger;

    /// <summary>Initializes a new instance of the <see cref="DefaultWorkspacePlacement"/> class.</summary>
    /// <param name="authentication">The accessor of the caller's authentication context: the tenant it acts in and the user it is.</param>
    /// <param name="policy">Says whether founding makes a default workspace; when it does not, nothing is placed.</param>
    /// <param name="dataStoreName">The configuration connection the workspace and organization rows live on.</param>
    /// <param name="pathName">The schema the workspace rows live in.</param>
    /// <param name="organizationPathName">The schema the organization rows live in.</param>
    /// <param name="logger">The logger.</param>
    /// <remarks>A placement built here places no member in a place its write states: <see cref="PlaceIn"/> refuses, as it cannot ask who may add to a workspace.</remarks>
    public DefaultWorkspacePlacement(
        IAuthenticationContextAccessor authentication,
        IWorkspaceFoundingPolicy policy,
        string dataStoreName,
        string pathName,
        string organizationPathName,
        ILogger<DefaultWorkspacePlacement>? logger = null)
        : this(authentication, policy, null, dataStoreName, pathName, organizationPathName, logger)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="DefaultWorkspacePlacement"/> class that also places a member in the workspace its write states (FDW-9475).</summary>
    /// <param name="authentication">The accessor of the caller's authentication context: the tenant it acts in and the user it is.</param>
    /// <param name="policy">Says whether founding makes a default workspace; when it does not, nothing is placed.</param>
    /// <param name="scopes">Opens the scope a stated workspace is read and judged in: the workspace provider and <see cref="IWorkspaceAccessPolicy"/>, which is scoped.
    /// <see langword="null"/> when the host gives none, and then a stated workspace is refused.</param>
    /// <param name="dataStoreName">The configuration connection the workspace and organization rows live on.</param>
    /// <param name="pathName">The schema the workspace rows live in.</param>
    /// <param name="organizationPathName">The schema the organization rows live in.</param>
    /// <param name="logger">The logger.</param>
    public DefaultWorkspacePlacement(
        IAuthenticationContextAccessor authentication,
        IWorkspaceFoundingPolicy policy,
        IServiceScopeFactory? scopes,
        string dataStoreName,
        string pathName,
        string organizationPathName,
        ILogger<DefaultWorkspacePlacement>? logger = null)
    {
        _authentication = authentication;
        _scopes = scopes;
        _policy = policy;
        _dataStoreName = dataStoreName;
        _pathName = pathName;
        _organizationPathName = organizationPathName;
        _logger = logger ?? NullLogger<DefaultWorkspacePlacement>.Instance;
    }

    /// <inheritdoc />
    public async Task<IGenericResult> Place(PlacementRequest request, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        var refused = KindRefusal(request);
        if (refused.IsFailure) return refused;

        var makesWorkspace = await _policy.FoundingMakesDefaultWorkspace(cancellationToken).ConfigureAwait(false);
        if (makesWorkspace.IsFailure) return makesWorkspace;

        if (!makesWorkspace.Value)
        {
            DefaultWorkspaceLog.NotPlaced(_logger, request.Name, request.Kind);
            return GenericResult.Success();
        }

        var caller = Caller(request);
        if (caller.IsFailure) return caller;

        var organization = await DefaultOrganization(request, caller.Value.TenantId, unit, cancellationToken).ConfigureAwait(false);
        if (organization.IsFailure || organization.Value is not { } defaultOrganization) return organization;

        // Setting on: every organization names its default workspace, and one that names none is a failure that says so, as before.
        if (defaultOrganization.DefaultWorkspaceId is not { } workspaceId || workspaceId == Guid.Empty)
        {
            return GenericResult.Failure(
                WorkspacesResultCodes.ByName("DefaultWorkspaceMissing"), _logger,
                ResultDetails.Create("name", request.Name, "organization", defaultOrganization.Name, "reason", "it names no default workspace"));
        }

        var parent = await ParentKeys(request, defaultOrganization.Name, workspaceId, unit, cancellationToken).ConfigureAwait(false);
        if (parent.IsFailure || parent.Value is not { } foreignKey) return parent;

        DefaultWorkspaceLog.Placing(_logger, request.Name, request.Kind, workspaceId, defaultOrganization.Id);
        return await Insert(request, caller.Value.UserId, foreignKey, unit, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The stated workspace is read by its name as the caller, so a workspace that is not there or is another tenant's is the same refusal (<c>WorkspaceNotVisible</c>), and the
    /// caller must be one who may change it (<see cref="IWorkspaceAccessPolicy.MayWrite"/>): its owner, a member whose role writes, or a holder of <c>workspaces:write</c>. Asked
    /// before the unit that makes the member opens: the read and the policy use connections of their own, and one opened while the unit holds locks can wait on a second write that
    /// waits on the unit, a deadlock the server cannot see (FDW-9475, scn4). Every refusal refuses the member; none places it in the default workspace.
    /// </remarks>
    public async Task<IGenericResult<Guid>> ResolvePlace(PlacementRequest request, string place, CancellationToken cancellationToken = default)
    {
        var refused = KindRefusal(request);
        if (refused.IsFailure) return refused.ToNewResult<Guid>();

        var caller = Caller(request);
        if (caller.IsFailure) return caller.ToNewResult<Guid>();

        DefaultWorkspaceLog.PlacingInStated(_logger, request.Name, request.Kind, place);
        return await StatedWorkspace(request, place, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <remarks>
    /// One <c>Owns</c> row is inserted under the workspace's current configuration row, read in the unit, as a default placement would be. Nothing is read outside the unit. The
    /// founding setting is not asked: a person stated the place.
    /// </remarks>
    public async Task<IGenericResult> PlaceIn(PlacementRequest request, Guid workspaceId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        var refused = KindRefusal(request);
        if (refused.IsFailure) return refused;

        var caller = Caller(request);
        if (caller.IsFailure) return caller;

        var place = workspaceId.ToString("D");
        var parent = await ParentKeys(request, place, workspaceId, unit, cancellationToken).ConfigureAwait(false);
        if (parent.IsFailure || parent.Value is not { } foreignKey) return parent;

        DefaultWorkspaceLog.PlacedInStated(_logger, request.Name, request.Kind, place, workspaceId);
        return await Insert(request, caller.Value.UserId, foreignKey, unit, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IFilterNode>> InWorkspace(IReadOnlyList<string> kinds, string workspace, CancellationToken cancellationToken = default)
    {
        var viewed = await Judged(
            workspace, (access, read) => access.MayView(read, cancellationToken), () => DefaultWorkspaceLog.WorkspaceReadUnavailable(_logger, workspace), cancellationToken)
            .ConfigureAwait(false);
        return viewed.IsFailure
            ? viewed.ToNewResult<IFilterNode>()
            : GenericResult<IFilterNode>.Success(new RelatedRowsFilter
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
                        Condition("WorkspaceConfigurationId", "Equal", viewed.Value),
                        Condition(nameof(WorkspaceResourceConfiguration.ResourceType), "In", kinds.Cast<object?>().ToList()),
                    ],
                },
            });
    }

    private static FilterCondition Condition(string column, string comparison, object value)
        => new() { PropertyName = column, Operator = FilterOperators.ByName(comparison), Value = value };

    // The workspace a write states, which the caller must be allowed to add to. Its Id, or the refusal.
    private Task<IGenericResult<Guid>> StatedWorkspace(PlacementRequest request, string place, CancellationToken cancellationToken)
        => Judged(
            place, (access, workspace) => access.MayWrite(workspace, cancellationToken),
            () => DefaultWorkspaceLog.StatedPlacementUnavailable(_logger, request.Name, request.Kind, place), cancellationToken);

    // A workspace read by its name as the caller and judged by the access policy, in a scope of its own (the policy is scoped). Its Id, or the refusal.
    private async Task<IGenericResult<Guid>> Judged(
        string place, Func<IWorkspaceAccessPolicy, IWorkspaceImplementationConfiguration, Task<IGenericResult>> judge, Func<IGenericMessage> unavailable,
        CancellationToken cancellationToken)
    {
        if (_scopes is null)
            return GenericResult<Guid>.Failure(unavailable());

        using var scope = _scopes.CreateScope();
        if (scope.ServiceProvider.GetService<IWorkspaceConfigurationProvider>() is not { } workspaces
            || scope.ServiceProvider.GetService<IWorkspaceAccessPolicy>() is not { } access)
            return GenericResult<Guid>.Failure(unavailable());

        var read = await workspaces.Get(place, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure) return read.ToNewResult<Guid>();
        if (read.Value is not { } workspace) return WorkspaceAccessRefusals.Absent<Guid>(place, _logger);

        var permitted = await judge(access, workspace).ConfigureAwait(false);
        return permitted.IsFailure ? permitted.ToNewResult<Guid>() : GenericResult<Guid>.Success(workspace.Id);
    }

    // The tenant the caller acts in and the user it is, which the placement records as the one who placed the thing.
    private IGenericResult<(Guid TenantId, Guid UserId)> Caller(PlacementRequest request)
    {
        if (_authentication.Current is not { ActiveTenantId: { } tenantId } caller)
        {
            return GenericResult<(Guid TenantId, Guid UserId)>.Failure(
                WorkspacesResultCodes.ByName("PlacementTenantUnknown"), _logger, ResultDetails.Create("name", request.Name));
        }

        return Guid.TryParse(caller.UserId, out var userId)
            ? GenericResult<(Guid TenantId, Guid UserId)>.Success((tenantId, userId))
            : GenericResult<(Guid TenantId, Guid UserId)>.Failure(
                WorkspacesResultCodes.ByName("PlacementUserUnknown"), _logger, ResultDetails.Create("name", request.Name));
    }

    // The tenant's default organization, which names the default workspace. The organization is a real row the tenant's founding made.
    private async Task<IGenericResult<DefaultOrganizationRow>> DefaultOrganization(
        PlacementRequest request, Guid tenantId, ConfigurationWriteScope unit, CancellationToken cancellationToken)
    {
        var query = new QueryCommandBuilder<DefaultOrganizationRow>(_dataStoreName, _organizationPathName, OrganizationContainer)
            .Where("TenantId", tenantId)
            .Where("IsDefault", true)
            .Where("IsCurrent", true)
            .Where("IsDeleted", false)
            .Build().Command;
        var read = await unit.Read<IEnumerable<DefaultOrganizationRow>>(
            query, new DataStoreTarget(_dataStoreName, _organizationPathName, OrganizationContainer), cancellationToken).ConfigureAwait(false);
        if (read.IsFailure) return read.ToNewResult<DefaultOrganizationRow>();

        if (read.Value?.FirstOrDefault() is not { } organization)
        {
            return GenericResult<DefaultOrganizationRow>.Failure(
                WorkspacesResultCodes.ByName("DefaultOrganizationMissing"), _logger,
                ResultDetails.Create("name", request.Name, "reason", "the tenant has no default organization"));
        }

        return GenericResult<DefaultOrganizationRow>.Success(organization);
    }

    // The key values of the workspace's current configuration row, read in the unit, then the foreign key the resource container
    // declares to it, filled from them.
    private async Task<IGenericResult<IReadOnlyDictionary<string, object?>>> ParentKeys(
        PlacementRequest request, string organizationName, Guid workspaceId, ConfigurationWriteScope unit, CancellationToken cancellationToken)
    {
        // A workspace's configuration row is in the table of its own type (FDW-9443), which its domain row's Implementation states: a DataDevelopmentWorkspace's rows are not
        // in the DataWorkspace table, so a stated or re-owning workspace of that type is read where it is.
        var type = await TypeOf(request, organizationName, workspaceId, unit, cancellationToken).ConfigureAwait(false);
        if (type.IsFailure || type.Value is not { } workspaceType) return type.ToNewResult<IReadOnlyDictionary<string, object?>>();

        var configurationContainer = workspaceType.Container;
        var container = unit.Container(_pathName, configurationContainer);
        if (container.IsFailure || container.Value is not { } parentContainer) return container.ToNewResult<IReadOnlyDictionary<string, object?>>();

        // The two types' configuration rows have the same columns (FDW-9443), so this command reads the row from either table; the table is the type's own.
        var configuration = new ImplementationConfigurationCommand<DataWorkspaceConfiguration>(configurationContainer);
        var rows = await unit.Read<IEnumerable<Dictionary<string, object?>>>(
            configuration.Get(_dataStoreName, _pathName, workspaceId),
            new DataStoreTarget(_dataStoreName, _pathName, configurationContainer), cancellationToken).ConfigureAwait(false);
        if (rows.IsFailure) return rows.ToNewResult<IReadOnlyDictionary<string, object?>>();

        if (rows.Value?.FirstOrDefault() is not { } current)
        {
            return GenericResult<IReadOnlyDictionary<string, object?>>.Failure(
                WorkspacesResultCodes.ByName("DefaultWorkspaceMissing"), _logger,
                ResultDetails.Create("name", request.Name, "organization", organizationName, "reason", workspaceId.ToString("D")));
        }

        return unit.ForeignKeyValues(parentContainer, ResourceContainer, current);
    }

    // The type of a workspace, from the Implementation its current domain row states, read in the unit.
    private async Task<IGenericResult<IWorkspaceType>> TypeOf(
        PlacementRequest request, string organizationName, Guid workspaceId, ConfigurationWriteScope unit, CancellationToken cancellationToken)
    {
        var query = new QueryCommandBuilder<Dictionary<string, object?>>(_dataStoreName, _pathName, WorkspaceContainer)
            .Where("Id", workspaceId)
            .Where("IsCurrent", true)
            .Where("IsDeleted", false)
            .Build().Command;
        var read = await unit.Read<IEnumerable<Dictionary<string, object?>>>(
            query, new DataStoreTarget(_dataStoreName, _pathName, WorkspaceContainer), cancellationToken).ConfigureAwait(false);
        if (read.IsFailure) return read.ToNewResult<IWorkspaceType>();

        if (read.Value?.FirstOrDefault() is not { } row)
        {
            return GenericResult<IWorkspaceType>.Failure(
                WorkspacesResultCodes.ByName("DefaultWorkspaceMissing"), _logger,
                ResultDetails.Create("name", request.Name, "organization", organizationName, "reason", workspaceId.ToString("D")));
        }

        var implementation = row.TryGetValue("Implementation", out var stated) ? stated as string : null;
        var type = string.IsNullOrEmpty(implementation) ? WorkspaceTypes.NotFound : WorkspaceTypes.ByName(implementation);
        return ReferenceEquals(type, WorkspaceTypes.NotFound)
            ? GenericResult<IWorkspaceType>.Failure(
                WorkspacesResultCodes.ByName("WorkspaceImplementationUnregistered"), _logger,
                ResultDetails.Create("name", workspaceId.ToString("D"), "value", implementation ?? string.Empty))
            : GenericResult<IWorkspaceType>.Success(type);
    }

    // One Owns row under the default workspace's current configuration row. It is inserted, never saved over a current row, so the workspace
    // keeps its version and every resource it already holds.
    private async Task<IGenericResult> Insert(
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

        return await unit.Write(
            new WorkspaceResourceConfigurationCommand().Insert(_dataStoreName, _pathName, resource, foreignKey),
            new DataStoreTarget(_dataStoreName, _pathName, ResourceContainer),
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Reads the current links of the thing in the unit (every relationship: an attachment is a link as the owning row is), then retires each, marked
    /// deleted, in the same unit. The founding setting is not asked: links made while it was on are taken away after it is off. Read as the caller, so
    /// a link the caller's tenant may not see is left by that read (FDW-8470); after the delete commits, the platform retires those in a unit of its own (FDW-8740).
    /// </remarks>
    public async Task<IGenericResult> Unplace(PlacementRequest request, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        if (ReferenceEquals(WorkspaceResourceKinds.ByName(request.Kind), WorkspaceResourceKinds.NotFound))
            return UnknownKind(request);

        var retired = await RetireLinks(request, null, unit, cancellationToken).ConfigureAwait(false);
        if (retired.IsFailure) return retired;

        // The read above is the caller's, so a link in a workspace of another tenant is invisible to it and stays (FDW-8740). Once the delete has committed, the platform
        // looks for what is left and retires it in a unit of its own: a write that must not run on the caller's session.
        unit.AfterCommit(committed => RetireOtherTenantLinks(request, unit, committed));
        return retired;
    }

    // Every current link still naming the deleted thing, in any tenant, read and retired as the platform in a unit of its own. The delete has committed, so a failure says
    // so: the thing is gone and its links are not.
    private async Task<IGenericResult> RetireOtherTenantLinks(PlacementRequest request, ConfigurationWriteScope unit, CancellationToken cancellationToken)
    {
        DefaultWorkspaceLog.UnplacingAsPlatform(_logger, request.Name, request.Kind);
        IGenericResult done;
        using (new SystemAuthenticationContextScope(_authentication))
            done = await unit.InOwnUnit(own => RetireLinks(request, null, own, cancellationToken), cancellationToken).ConfigureAwait(false);

        return done.IsFailure
            ? GenericResult.Failure(DefaultWorkspaceLog.OtherTenantLinksNotRetired(_logger, request.Name, request.Kind, done.FailureReason().Message))
            : done;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// A member that already has exactly one current <c>Owns</c> link, under the stated workspace, is left as it is. A member with an <c>Owns</c> link under the stated workspace and
    /// others besides keeps that link and the others are retired (an attach as owned writes the link first, then asks this in its unit; FDW-9475, scn4). Otherwise its
    /// <c>Owns</c> links are retired and one is inserted under the stated workspace's current configuration row (the rows an attachment made are left). Not asked of the founding
    /// setting: a person stated the owner. Either way the member ends with one owner.
    /// </remarks>
    public async Task<IGenericResult> Reown(PlacementRequest request, Guid workspaceId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        var refused = KindRefusal(request);
        if (refused.IsFailure) return refused;

        var caller = Caller(request);
        if (caller.IsFailure) return caller;

        var owning = await CurrentLinks(request, OwnsRelationship, unit, cancellationToken).ConfigureAwait(false);
        if (owning.IsFailure || owning.Value is not { } links) return owning;

        var held = links.FirstOrDefault(link => link.TryGetValue("WorkspaceConfigurationId", out var under) && under is Guid id && id == workspaceId);
        if (held is not null && links.Count == 1)
        {
            DefaultWorkspaceLog.AlreadyOwnedBy(_logger, request.Name, request.Kind, workspaceId);
            return GenericResult.Success();
        }

        if (held is not null)
        {
            DefaultWorkspaceLog.OtherOwnersRetired(_logger, request.Name, request.Kind, workspaceId, links.Count - 1);
            return await RetireListed(request, [.. links.Where(link => !ReferenceEquals(link, held))], unit, cancellationToken).ConfigureAwait(false);
        }

        var retired = await RetireListed(request, links, unit, cancellationToken).ConfigureAwait(false);
        if (retired.IsFailure) return retired;

        var parent = await ParentKeys(request, workspaceId.ToString("D"), workspaceId, unit, cancellationToken).ConfigureAwait(false);
        if (parent.IsFailure || parent.Value is not { } foreignKey) return parent;

        DefaultWorkspaceLog.Reowning(_logger, request.Name, request.Kind, workspaceId);
        return await Insert(request, caller.Value.UserId, foreignKey, unit, cancellationToken).ConfigureAwait(false);
    }

    // The member's current links, retired in the unit: those of one relationship, or every relationship (an attachment is a link as the owning row is) when none is stated.
    private async Task<IGenericResult> RetireLinks(PlacementRequest request, string? relationship, ConfigurationWriteScope unit, CancellationToken cancellationToken)
    {
        var links = await CurrentLinks(request, relationship, unit, cancellationToken).ConfigureAwait(false);
        return links.IsFailure || links.Value is not { } listed ? links : await RetireListed(request, listed, unit, cancellationToken).ConfigureAwait(false);
    }

    // The member's current links read in the unit: those of one relationship, or of every relationship when none is stated.
    private async Task<IGenericResult<IReadOnlyList<Dictionary<string, object?>>>> CurrentLinks(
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
        return read.IsFailure
            ? read.ToNewResult<IReadOnlyList<Dictionary<string, object?>>>()
            : GenericResult<IReadOnlyList<Dictionary<string, object?>>>.Success([.. read.Value ?? []]);
    }

    // Each listed link retired in the unit, marked deleted.
    private async Task<IGenericResult> RetireListed(
        PlacementRequest request, IReadOnlyList<Dictionary<string, object?>> links, ConfigurationWriteScope unit, CancellationToken cancellationToken)
    {
        var target = new DataStoreTarget(_dataStoreName, _pathName, ResourceContainer);
        var linkIds = links.Select(link => link.TryGetValue("Id", out var id) ? id : null).OfType<Guid>().ToList();
        if (linkIds.Count != links.Count)
            return GenericResult.Failure(DefaultWorkspaceLog.LinkIdNotAnswered(_logger, request.Name, request.Kind));

        DefaultWorkspaceLog.Unplacing(_logger, request.Name, request.Kind, linkIds.Count);
        foreach (var linkId in linkIds)
        {
            var retired = await unit.Write(
                new ConfigurationRetireCommand((KeyTypeBase)KeyTypes.ByName("Logical"), [linkId], markDeleted: true), target, cancellationToken).ConfigureAwait(false);
            if (retired.IsFailure) return retired;
        }

        return GenericResult.Success();
    }

    // A placement and a re-owning both write an Owns link, so both ask the kind (FDW-8980): a kind that is not a workspace resource kind is refused first, then one that
    // states it cannot be owned, each with a code of its own, and nothing is written in its place.
    private IGenericResult KindRefusal(PlacementRequest request)
    {
        var kind = WorkspaceResourceKinds.ByName(request.Kind);
        if (ReferenceEquals(kind, WorkspaceResourceKinds.NotFound))
            return UnknownKind(request);

        return kind.CanBeOwned
            ? GenericResult.Success()
            : GenericResult.Failure(
                WorkspacesResultCodes.ByName("PlacementKindNotOwnable"), _logger,
                ResultDetails.Create("name", request.Name, "kind", request.Kind, "kinds", OwnableResourceKinds.Names()));
    }

    private IGenericResult UnknownKind(PlacementRequest request) =>
        GenericResult.Failure(
            WorkspacesResultCodes.ByName("PlacementKindUnknown"), _logger,
            ResultDetails.Create(
                "name", request.Name,
                "kind", request.Kind,
                "kinds", string.Join(", ", WorkspaceResourceKinds.All().Select(kind => kind.Name).OrderBy(name => name, StringComparer.Ordinal))));
}
