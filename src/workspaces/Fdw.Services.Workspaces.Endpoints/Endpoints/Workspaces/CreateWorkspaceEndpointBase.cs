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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<bool>> CheckExists(CreateWorkspaceRequest request, CancellationToken ct)
        => Task.FromResult(Result<bool>.Succeeded(false));

    /// <summary>
    /// Rejects a Status, Visibility or JoinPolicy that is not a registered option.
    /// </summary>
    /// <remarks>
    /// All three are required on create, and an empty string is not a registered option, so the
    /// same check that rejects a typo also rejects an omission. Nothing is substituted: a project
    /// silently created Private and Closed, or silently Open, is a decision the caller did not make.
    /// </remarks>
    /// <param name="request">The create request.</param>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    protected virtual Result ValidateLifecycle(CreateWorkspaceRequest request)
    {
        var status = WorkspaceLifecycleValidator.ValidateStatus(request.Name, request.Status, Logger);
        if (!status.IsSuccess) return status;

        var visibility = WorkspaceLifecycleValidator.ValidateVisibility(request.Name, request.Visibility, Logger);
        if (!visibility.IsSuccess) return visibility;

        return WorkspaceLifecycleValidator.ValidateJoinPolicy(request.Name, request.JoinPolicy, Logger);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<WorkspaceDetailResponse>> Create(
        CreateWorkspaceRequest request, CancellationToken ct)
    {
        var lifecycle = ValidateLifecycle(request);
        if (!lifecycle.IsSuccess) return lifecycle.PassUp<WorkspaceDetailResponse>();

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
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceOwnerUnresolved"), Logger,
                ResultDetails.Create("name", request.Name, "reason", "no authentication context"));
        }

        if (!Guid.TryParse(caller.UserId, out var ownerUserId))
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceOwnerUnresolved"), Logger,
                ResultDetails.Create("name", request.Name, "reason", "UserId is not a Guid"));
        }

        var classification = DataClassificationValidator.Validate(request.ClassificationId, Logger);
        if (!classification.IsSuccess) return classification.PassUp<WorkspaceDetailResponse>();

        var organization = await ResolveOrganization(request, caller.ActiveTenantId, ct).ConfigureAwait(false);
        if (!organization.HasSucceeded(out var organizationValue)) return organization.PassUp<WorkspaceDetailResponse>();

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
        config.OrganizationId = organizationValue;
        config.TenantId = caller.ActiveTenantId;

        var filled = await FromTemplate(request, config, caller.ActiveTenantId, ct).ConfigureAwait(false);
        if (!filled.IsSuccess) return filled.PassUp<WorkspaceDetailResponse>();

        // Resolved before anything is written, so a host that has not registered it refuses cleanly
        // instead of saving a workspace it then cannot give permissions (FDW-937).
        if (TryResolve<IWorkspaceWriter>() is not { } workspaces)
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspacePermissionsUnavailable"), Logger,
                ResultDetails.Create("name", request.Name, "step", "created"));
        }

        var saved = await workspaces.Create(new NewWorkspace(config), ct).ConfigureAwait(false);
        if (!saved.IsSuccess) return saved.PassUp<WorkspaceDetailResponse>();

        // The owning tenant is the one the row was written in, which the database stamps from the session, so it is
        // read back rather than assumed (FDW-1101).
        var stored = await _provider.Get(config.Id, ct).ConfigureAwait(false);
        if (stored.IsNone)
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceLoadReturnedNoValue"), Logger,
                ResultDetails.Create("name", request.Name));
        }

        return !stored.HasSucceeded(out var storedValue) || storedValue is null
            ? stored.PassUp<WorkspaceDetailResponse>()
            : await Detail(storedValue, ct).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<WorkspaceDetailResponse>> Detail(IWorkspaceImplementationConfiguration stored, CancellationToken ct)
    {
        var ownership = await WorkspaceOwnershipReader.Read(Resolve<IOrganizationConfigurationProvider>(), stored, Logger, ct).ConfigureAwait(false);
        if (!ownership.HasSucceeded(out var ownershipValue)) return ownership.PassUp<WorkspaceDetailResponse>();

        var access = await Resolve<IWorkspaceAccessPolicy>().ItemAccess(stored, ct).ConfigureAwait(false);
        if (!access.HasSucceeded(out var accessValue) || accessValue is not { } items) return access.PassUp<WorkspaceDetailResponse>();

        var detail = WorkspaceResponseMapper.ToDetail(stored, ownershipValue!, items);
        var named = await WorkspacePeople.Fill(
            detail, Resolve<IUserConfigurationProvider>(), Resolve<IRoleConfigurationProvider>(), Resolve<IConfigurationGatewayProvider>(), ct).ConfigureAwait(false);
        return !named.IsSuccess ? named.PassUp<WorkspaceDetailResponse>() : Result<WorkspaceDetailResponse>.Succeeded(detail);
    }

    // What the workspace may hold, its roles and the two settings come from the template; a setting the request states is the request's. The role an AutoApprove
    // workspace grants is one of the template's, so it is checked once they are on the workspace.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> FromTemplate(
        CreateWorkspaceRequest request, WorkspaceConfiguration config, Guid? activeTenantId, CancellationToken ct)
    {
        if (activeTenantId is not { } tenantId)
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceOwnerUnresolved"), Logger,
                ResultDetails.Create("name", request.Name, "reason", "the caller is acting in no tenant"));
        }

        var templates = Resolve<IWorkspaceTemplates>();
        var chosen = await templates.Choose(new WorkspaceTemplateRequest(request.Name, tenantId, request.Template, OfferedOnly: true), ct).ConfigureAwait(false);
        if (!chosen.HasSucceeded(out var chosenValue) || chosenValue is not { } template) return chosen.PassUp();

        templates.Apply(template, config);
        if (request.HoldsDevelopmentWork is { } develops) config.HoldsDevelopmentWork = develops;
        if (request.AcceptsPromotions is { } accepts) config.AcceptsPromotions = accepts;

        return WorkspaceLifecycleValidator.ValidateAutoApproveRole(config, request.JoinPolicy, request.AutoApproveRole, Logger);
    }

    // The organization the workspace goes in (FDW-3668). The workspace is written in the caller's active tenant, so that is the tenant a named
    // organization must be one of. A request that names none is placed in that tenant's default organization, which is a real row; a tenant
    // with none, or a caller acting in no tenant, is a failure and not a guess.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<Guid>> ResolveOrganization(CreateWorkspaceRequest request, Guid? activeTenantId, CancellationToken ct)
    {
        var organizations = Resolve<IOrganizationConfigurationProvider>();
        if (request.OrganizationId is { } named)
        {
            var inTenant = await WorkspaceOrganizationCheck.Check(organizations, request.Name, named, activeTenantId, Logger, ct).ConfigureAwait(false);
            return inTenant.IsSuccess ? Result<Guid>.Succeeded(named) : inTenant.PassUp<Guid>();
        }

        if (activeTenantId is not { } tenantId)
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("DefaultOrganizationMissing"), Logger,
                ResultDetails.Create("name", request.Name, "reason", "the caller is acting in no tenant"));
        }

        var tenantDefault = await organizations.GetDefault(tenantId, ct).ConfigureAwait(false);
        if (!tenantDefault.HasSucceeded(out var tenantDefaultValue)) return tenantDefault.PassUp<Guid>();

        return tenantDefaultValue is { } found
            ? Result<Guid>.Succeeded(found.Id)
            : Failure.From(
                WorkspacesResultCodes.ByName("DefaultOrganizationMissing"), Logger,
                ResultDetails.Create("name", request.Name, "reason", "the tenant has no default organization"));
    }
}
