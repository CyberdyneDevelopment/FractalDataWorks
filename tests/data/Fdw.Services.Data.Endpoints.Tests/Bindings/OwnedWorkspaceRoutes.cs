using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Logging;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Endpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Fdw.Services.Data.Endpoints.Tests.Bindings;

/// <summary>The routes a scenario drives, each made over the same services (FDW-8121).</summary>
public sealed class OwnedWorkspaceRoutes(
    Action<DefaultHttpContext> context, IWorkspaceConfigurationProvider workspaces, IWorkspaceAccessPolicy access, IAuthenticationContextAccessor accessor,
    IDataStoreItemOwnership ownership)
{
    /// <summary>Gets the ownership decision the routes ask.</summary>
    public IDataStoreItemOwnership Ownership => ownership;

    public AssignRoute Assigning() => Factory.Create<AssignRoute>(context, ownership);

    public DetachRoute Detaching() =>
        Factory.Create<DetachRoute>(context, workspaces, access, NullLogger<DetachWorkspaceResourceEndpointBase>.Instance);

    public UpdateRoute Updating() =>
        Factory.Create<UpdateRoute>(context, NullLogger<UpdateWorkspaceEndpointBase>.Instance, workspaces, access);

    public DeleteRoute Deleting()
    {
        // The retiring of a deleted workspace's variations comes after the delete this scenario judges; its read answers a failure and ends there.
        var variations = new Mock<IDataSetVariationConfigurationProvider>();
        variations.Setup(v => v.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<ConfigurationPage<DataSetVariationDomainConfiguration>>.Failure(
                DataStoreItemOwnershipLog.StoreNotFound(NullLogger.Instance, "variations")));
        return Factory.Create<DeleteRoute>(context, NullLogger<DeleteWorkspaceEndpointBase>.Instance, workspaces, access, variations.Object);
    }

    public AddMemberRoute Adding() =>
        Factory.Create<AddMemberRoute>(context, NullLogger<AddWorkspaceMemberEndpointBase>.Instance, workspaces, access, accessor);

    public ChangeRoleRoute Raising() =>
        Factory.Create<ChangeRoleRoute>(context, NullLogger<UpdateWorkspaceMemberRoleEndpointBase>.Instance, workspaces, access);

    public ApproveRoute Approving() =>
        Factory.Create<ApproveRoute>(context, workspaces, access, accessor, NullLogger<ApproveWorkspaceMembershipRequestEndpointBase>.Instance);

    public sealed class AssignRoute(IDataStoreItemOwnership ownership)
        : AssignDataStoreItemOwnerEndpointBase<AssignDataStoreItemOwnerRequest>(ownership)
    {
        protected override string Route => "/datastores/{Name}/paths/{PathName}/owner";

        protected override DataStoreItemAddress Address(AssignDataStoreItemOwnerRequest req) => new(req.Name, req.PathName, null);
    }

    public sealed class DetachRoute(
        IWorkspaceConfigurationProvider workspaces, IWorkspaceAccessPolicy access, Microsoft.Extensions.Logging.ILogger<DetachWorkspaceResourceEndpointBase> logger)
        : DetachWorkspaceResourceEndpointBase(workspaces, access, logger);

    public sealed class UpdateRoute(
        Microsoft.Extensions.Logging.ILogger<UpdateWorkspaceEndpointBase> logger, IWorkspaceConfigurationProvider workspaces, IWorkspaceAccessPolicy access)
        : UpdateWorkspaceEndpointBase(logger, workspaces, access)
    {
        public Task Change(UpdateWorkspaceRequest request, CancellationToken ct) => Update(request, null!, ct);
    }

    public sealed class DeleteRoute(
        Microsoft.Extensions.Logging.ILogger<DeleteWorkspaceEndpointBase> logger, IWorkspaceConfigurationProvider workspaces, IWorkspaceAccessPolicy access,
        IDataSetVariationConfigurationProvider variations)
        : DeleteWorkspaceEndpointBase(logger, workspaces, access, variations)
    {
        public Task Remove(WorkspaceNameRequest request, CancellationToken ct) => Delete(request, ct);
    }

    public sealed class AddMemberRoute(
        Microsoft.Extensions.Logging.ILogger<AddWorkspaceMemberEndpointBase> logger, IWorkspaceConfigurationProvider workspaces, IWorkspaceAccessPolicy access,
        IAuthenticationContextAccessor accessor)
        : AddWorkspaceMemberEndpointBase(logger, workspaces, access, accessor)
    {
        public Task Add(AddWorkspaceMemberRequest request, CancellationToken ct) => Create(request, ct);
    }

    public sealed class ChangeRoleRoute(
        Microsoft.Extensions.Logging.ILogger<UpdateWorkspaceMemberRoleEndpointBase> logger, IWorkspaceConfigurationProvider workspaces, IWorkspaceAccessPolicy access)
        : UpdateWorkspaceMemberRoleEndpointBase(logger, workspaces, access)
    {
        // The route finds the member first and changes it second, as its base does.
        public async Task Raise(UpdateWorkspaceMemberRoleRequest request, CancellationToken ct)
        {
            var found = await FindForUpdate(request, ct);
            if (found.IsSuccess && found.Value is { } member) await Update(request, member, ct);
        }
    }

    public sealed class ApproveRoute(
        IWorkspaceConfigurationProvider workspaces, IWorkspaceAccessPolicy access, IAuthenticationContextAccessor accessor,
        Microsoft.Extensions.Logging.ILogger<ApproveWorkspaceMembershipRequestEndpointBase> logger)
        : ApproveWorkspaceMembershipRequestEndpointBase(workspaces, access, accessor, logger);
}
