using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Data.Abstractions.Results;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Users;
using Fdw.Services.Workspaces.Logging;
using Fdw.Services.Workspaces.Results;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Creates a workspace.</summary>
public abstract class CreateWorkspaceEndpointBase : CrudCreateEndpointBase<CreateWorkspaceRequest, WorkspaceDetailResponse>
{
    private readonly IWorkspaceConfigurationProvider _provider;

    /// <inheritdoc />
    private readonly IAuthenticationContextAccessor _authContext;

    /// <summary>Initializes a new instance of the <see cref="CreateWorkspaceEndpointBase"/> class.</summary>
    protected CreateWorkspaceEndpointBase(
        ILogger<CreateWorkspaceEndpointBase> logger,
        IWorkspaceConfigurationProvider provider,
        IAuthenticationContextAccessor authContext) : base(logger)
    {
        _provider = provider;
        _authContext = authContext;
    }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "workspaces";

    /// <inheritdoc />
    protected override string GetResourceName(CreateWorkspaceRequest request) => request.Name;

    /// <inheritdoc />
    /// <remarks>The write refuses a name the tenant already has (409). A read by name here would find other tenants' workspaces too (FDW-10677).</remarks>
    protected override Task<IGenericResult<bool>> CheckExists(CreateWorkspaceRequest request, CancellationToken ct)
        => Task.FromResult(GenericResult<bool>.Success(false));

    /// <summary>
    /// Rejects a Status, Visibility or JoinPolicy that is not a registered option.
    /// </summary>
    /// <remarks>
    /// All three are required on create, and an empty string is not a registered option, so the
    /// same check that rejects a typo also rejects an omission. Nothing is substituted: a project
    /// silently created Private and Closed, or silently Open, is a decision the caller did not make.
    /// </remarks>
    /// <param name="request">The create request.</param>
    protected virtual IGenericResult ValidateLifecycle(CreateWorkspaceRequest request)
    {
        var status = WorkspaceLifecycleValidator.ValidateStatus(request.Name, request.Status, Logger);
        if (status.IsFailure) return status;

        var visibility = WorkspaceLifecycleValidator.ValidateVisibility(request.Name, request.Visibility, Logger);
        if (visibility.IsFailure) return visibility;

        var joinPolicy = WorkspaceLifecycleValidator.ValidateJoinPolicy(request.Name, request.JoinPolicy, Logger);
        return joinPolicy;
    }

    /// <inheritdoc />
    protected override async Task<IGenericResult<WorkspaceDetailResponse>> Create(
        CreateWorkspaceRequest request, CancellationToken ct)
    {
        var lifecycle = ValidateLifecycle(request);
        if (lifecycle.IsFailure) return lifecycle.ToNewResult<WorkspaceDetailResponse>();

        // Why Guid.CreateVersion7: the database has no DEFAULT on Id and never mints one. A
        // time-ordered id also keeps insert order and sort order the same thing.
        // Why this refuses rather than defaulting: OwnerUserId is a Guid and NOT NULL, so an
        // unresolved caller lands on Guid.Empty, stores cleanly, and reads back as an owner nobody
        // can resolve. Ownership is also what workspaces:write is to be scoped by (FDW-725), so a
        // workspace created with no real owner is one nobody can edit once that lands -- including
        // whoever created it. There are two ways to have no owner and neither is defaultable: no
        // authentication context at all, and a UserId that is not a Guid.
        if (_authContext.Current is not { } caller)
        {
            return GenericResult<WorkspaceDetailResponse>.Failure(
                WorkspacesResultCodes.ByName("WorkspaceOwnerUnresolved"), Logger,
                ResultDetails.Create("name", request.Name, "reason", "no authentication context"));
        }

        if (!Guid.TryParse(caller.UserId, out var ownerUserId))
        {
            return GenericResult<WorkspaceDetailResponse>.Failure(
                WorkspacesResultCodes.ByName("WorkspaceOwnerUnresolved"), Logger,
                ResultDetails.Create("name", request.Name, "reason", "UserId is not a Guid"));
        }

        var classification = DataClassificationValidator.Validate(request.ClassificationId, Logger);
        if (classification.IsFailure) return classification.ToNewResult<WorkspaceDetailResponse>();

        var organization = await ResolveOrganization(request, caller.ActiveTenantId, ct).ConfigureAwait(false);
        if (organization.IsFailure) return organization.ToNewResult<WorkspaceDetailResponse>();

        var config = new WorkspaceConfiguration { Id = Guid.CreateVersion7() };
        // The implementation the domain provider is registered under. A new record names it or the save refuses it: Save looks the name up before writing, and '' is registered for nothing.
        config.Implementation = WorkspaceConfigurationProvider.ImplementationName;
        // Why stamped here rather than left to the column DEFAULT: MsSqlInsertTranslator writes
        // every mapped column explicitly, including ones nobody set, so the unset CLR default
        // (0001-01-01) overwrites DEFAULT (sysdatetimeoffset()) rather than deferring to it. Same
        // reason CreateWorkspaceNoteEndpointBase already stamps its own CreateDate. (FDW-793)
        config.CreateDate = DateTimeOffset.UtcNow;
        config.OwnerUserId = ownerUserId;
        config.Name = request.Name;
        config.DisplayName = request.DisplayName;
        config.Description = request.Description;
        config.ClassificationId = request.ClassificationId;
        config.Purpose = request.Purpose;
        config.Status = request.Status;
        config.Visibility = request.Visibility;
        config.JoinPolicy = request.JoinPolicy;
        config.AutoApproveRole = request.AutoApproveRole;
        config.StandInSeed = request.StandInSeed;
        config.OrganizationId = organization.Value;
        config.TenantId = caller.ActiveTenantId;

        var filled = await FromTemplate(request, config, caller.ActiveTenantId, ct).ConfigureAwait(false);
        if (filled.IsFailure) return filled.ToNewResult<WorkspaceDetailResponse>();

        // Resolved before anything is written, so a host that has not registered it refuses cleanly
        // instead of saving a workspace it then cannot give permissions (FDW-937).
        if (TryResolve<IWorkspaceWriter>() is not { } workspaces)
        {
            return GenericResult<WorkspaceDetailResponse>.Failure(
                WorkspacesResultCodes.ByName("WorkspacePermissionsUnavailable"), Logger,
                ResultDetails.Create("name", request.Name, "step", "created"));
        }

        var saved = await workspaces.Create(new NewWorkspace(config), ct).ConfigureAwait(false);
        if (saved.IsFailure) return saved.ToNewResult<WorkspaceDetailResponse>();

        // The owning tenant is the one the row was written in, which the database stamps from the session, so it is
        // read back rather than assumed (FDW-1101).
        var stored = await _provider.Get(config.Id, ct).ConfigureAwait(false);
        if (stored.IsFailure) return stored.ToNewResult<WorkspaceDetailResponse>();
        if (stored.Value is null)
        {
            return GenericResult<WorkspaceDetailResponse>.Failure(
                WorkspacesResultCodes.ByName("WorkspaceLoadReturnedNoValue"), Logger,
                ResultDetails.Create("name", request.Name));
        }

        return await Detail(stored.Value, ct).ConfigureAwait(false);
    }

    private async Task<IGenericResult<WorkspaceDetailResponse>> Detail(IWorkspaceImplementationConfiguration stored, CancellationToken ct)
    {
        var ownership = await WorkspaceOwnershipReader.Read(Resolve<IOrganizationConfigurationProvider>(), stored, Logger, ct).ConfigureAwait(false);
        if (ownership.IsFailure) return ownership.ToNewResult<WorkspaceDetailResponse>();

        var access = await Resolve<IWorkspaceAccessPolicy>().ItemAccess(stored, ct).ConfigureAwait(false);
        if (access.IsFailure || access.Value is not { } items) return access.ToNewResult<WorkspaceDetailResponse>();

        var detail = WorkspaceResponseMapper.ToDetail(stored, ownership.Value!, items);
        var named = await WorkspacePeople.Fill(
            detail, Resolve<IUserConfigurationProvider>(), Resolve<IRoleConfigurationProvider>(), Resolve<IConfigurationGatewayProvider>(), ct).ConfigureAwait(false);
        return named.IsFailure ? named.ToNewResult<WorkspaceDetailResponse>() : GenericResult<WorkspaceDetailResponse>.Success(detail);
    }

    // What the workspace may hold, its roles and the two settings come from the template; a setting the request states is the request's. The role an AutoApprove
    // workspace grants is one of the template's, so it is checked once they are on the workspace.
    private async Task<IGenericResult> FromTemplate(
        CreateWorkspaceRequest request, WorkspaceConfiguration config, Guid? activeTenantId, CancellationToken ct)
    {
        if (activeTenantId is not { } tenantId)
        {
            return GenericResult.Failure(
                WorkspacesResultCodes.ByName("WorkspaceOwnerUnresolved"), Logger,
                ResultDetails.Create("name", request.Name, "reason", "the caller is acting in no tenant"));
        }

        var templates = Resolve<IWorkspaceTemplates>();
        var chosen = await templates.Choose(new WorkspaceTemplateRequest(request.Name, tenantId, request.Template, OfferedOnly: true), ct).ConfigureAwait(false);
        if (chosen.IsFailure || chosen.Value is not { } template) return chosen;

        templates.Apply(template, config);
        if (request.HoldsDevelopmentWork is { } develops) config.HoldsDevelopmentWork = develops;
        if (request.AcceptsPromotions is { } accepts) config.AcceptsPromotions = accepts;

        return WorkspaceLifecycleValidator.ValidateAutoApproveRole(config, request.JoinPolicy, request.AutoApproveRole, Logger);
    }

    // The organization the workspace goes in (FDW-3668). The workspace is written in the caller's active tenant, so that is the tenant a named
    // organization must be one of. A request that names none is placed in that tenant's default organization, which is a real row; a tenant
    // with none, or a caller acting in no tenant, is a failure and not a guess.
    private async Task<IGenericResult<Guid>> ResolveOrganization(CreateWorkspaceRequest request, Guid? activeTenantId, CancellationToken ct)
    {
        var organizations = Resolve<IOrganizationConfigurationProvider>();
        if (request.OrganizationId is { } named)
        {
            var inTenant = await WorkspaceOrganizationCheck.Check(organizations, request.Name, named, activeTenantId, Logger, ct).ConfigureAwait(false);
            return inTenant.IsFailure ? inTenant.ToNewResult<Guid>() : GenericResult<Guid>.Success(named);
        }

        if (activeTenantId is not { } tenantId)
        {
            return GenericResult<Guid>.Failure(
                WorkspacesResultCodes.ByName("DefaultOrganizationMissing"), Logger,
                ResultDetails.Create("name", request.Name, "reason", "the caller is acting in no tenant"));
        }

        var tenantDefault = await organizations.GetDefault(tenantId, ct).ConfigureAwait(false);
        if (tenantDefault.IsFailure) return tenantDefault.ToNewResult<Guid>();

        return tenantDefault.Value is { } found
            ? GenericResult<Guid>.Success(found.Id)
            : GenericResult<Guid>.Failure(
                WorkspacesResultCodes.ByName("DefaultOrganizationMissing"), Logger,
                ResultDetails.Create("name", request.Name, "reason", "the tenant has no default organization"));
    }
}
