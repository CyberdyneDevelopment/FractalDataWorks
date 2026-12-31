using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Authorization;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Users;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Reads one workspace with its members, resources and relationships.</summary>
public abstract class GetWorkspaceEndpointBase : CrudGetEndpointBase<WorkspaceNameRequest, WorkspaceDetailResponse>
{
    private readonly IWorkspaceConfigurationProvider _provider;
    private readonly IWorkspaceAccessPolicy _access;

    /// <summary>Initializes a new instance of the <see cref="GetWorkspaceEndpointBase"/> class.</summary>
    protected GetWorkspaceEndpointBase(ILogger<GetWorkspaceEndpointBase> logger, IWorkspaceConfigurationProvider provider, IWorkspaceAccessPolicy access) : base(logger)
    {
        _provider = provider;
        _access = access;
    }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "workspaces";

    /// <inheritdoc />
    /// <remarks>Viewing a workspace is decided by <see cref="IWorkspaceAccessPolicy.MayView"/>, not by a platform permission alone (FDW-936).</remarks>
    protected override bool ResourceDecidesAccess => true;

    /// <inheritdoc />
    protected override string GetResourceIdentifier(WorkspaceNameRequest request) => request.Name;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<WorkspaceDetailResponse?>> FindByIdentifier(
        WorkspaceNameRequest request, CancellationToken ct)
    {
        var result = await _provider.Get(request.Name, ct).ConfigureAwait(false);
        if (!result.HasSucceeded(out var resultValue)) return result.PassUp<WorkspaceDetailResponse?>();
        if (resultValue is null) return Result<WorkspaceDetailResponse?>.NoValue();

        // A workspace the caller may not view answers exactly as an absent one (the base's 404). The only
        // other failure is an access decision that could not be made, which is passed on (FDW-937).
        var permitted = await _access.ItemAccess(resultValue, ct).ConfigureAwait(false);
        if (permitted.IsCancelled) return permitted.PassUp<WorkspaceDetailResponse?>();
        if (!permitted.HasSucceeded(out var permittedValue) || permittedValue is not { } access)
        {
            return WorkspaceAccessRefusals.Hides(permitted)
                ? Result<WorkspaceDetailResponse?>.NoValue()
                : permitted.PassUp<WorkspaceDetailResponse?>();
        }

        var ownership = await WorkspaceOwnershipReader.Read(Resolve<IOrganizationConfigurationProvider>(), resultValue, Logger, ct).ConfigureAwait(false);
        if (!ownership.HasSucceeded(out var ownershipValue)) return ownership.PassUp<WorkspaceDetailResponse?>();

        // The variations a workspace owns are data sets it owns (FDW-3638), so they are among its resources beside the ones attached.
        var owned = await DataSetVariationQueries.OwnedBy(Resolve<IDataSetVariationConfigurationProvider>(), resultValue.Id, ct).ConfigureAwait(false);
        if (!owned.HasSucceeded(out var ownedValue)) return owned.PassUp<WorkspaceDetailResponse?>();

        // Where each promoted resource came from, all read together (FDW-8984): a resource never promoted is not in the answer and shows none.
        var promoted = await Resolve<IPromotionSources>().PromotedFromIn(resultValue, ct).ConfigureAwait(false);
        if (!promoted.HasSucceeded(out var promotedValue)) return promoted.PassUp<WorkspaceDetailResponse?>();

        var detail = WorkspaceResponseMapper.ToDetail(resultValue, ownershipValue!, access);
        foreach (var resource in detail.Resources)
        {
            if (promotedValue!.TryGetValue((resource.ResourceType, resource.ResourceId), out var from))
                resource.PromotedFrom = from;
        }

        foreach (var variation in ownedValue!.Where(_ => access.On(MapKinds.DataSet).MayView))
        {
            detail.Resources.Add(new WorkspaceResourceDto
            {
                Id = variation.Id,
                ResourceType = MapKinds.DataSet,
                ResourceId = variation.Id,
                Relationship = WorkspaceResourceRelationships.ByName("Owns").Name,
            });
        }

        var named = await WorkspacePeople.Fill(
            detail, Resolve<IUserConfigurationProvider>(), Resolve<IRoleConfigurationProvider>(), Resolve<IConfigurationGatewayProvider>(), ct).ConfigureAwait(false);
        return !named.IsSuccess ? named.PassUp<WorkspaceDetailResponse?>() : Result<WorkspaceDetailResponse?>.Succeeded(detail);
    }
}
