using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Workspaces.Results;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Soft-deletes a workspace, and the data set variations it owns with it.</summary>
public abstract class DeleteWorkspaceEndpointBase : CrudDeleteEndpointBase<WorkspaceNameRequest>
{
    private readonly IWorkspaceConfigurationProvider _provider;
    private readonly IWorkspaceAccessPolicy _access;
    private readonly IDataSetVariationConfigurationProvider _variations;

    /// <summary>Initializes a new instance of the <see cref="DeleteWorkspaceEndpointBase"/> class.</summary>
    protected DeleteWorkspaceEndpointBase(
        ILogger<DeleteWorkspaceEndpointBase> logger,
        IWorkspaceConfigurationProvider provider,
        IWorkspaceAccessPolicy access,
        IDataSetVariationConfigurationProvider variations) : base(logger)
    {
        _provider = provider;
        _access = access;
        _variations = variations;
    }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "workspaces";

    /// <inheritdoc />
    protected override string GetResourceIdentifier(WorkspaceNameRequest request) => request.Name;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<bool>> CheckExistsForDelete(
        WorkspaceNameRequest request, CancellationToken ct)
    {
        var result = await _provider.Get(request.Name, ct).ConfigureAwait(false);
        return !result.HasSucceeded(out var resultValue)
            ? result.PassUp<bool>()
            : Result<bool>.Succeeded(resultValue is not null);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result> Delete(WorkspaceNameRequest request, CancellationToken ct)
    {
        var found = await _provider.Get(request.Name, ct).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue)) return found.PassUp();

        // The base already established existence, so a null here is an inconsistency, not a 404.
        if (foundValue is null)
        {
            return Failure.From(WorkspacesResultCodes.ByName("WorkspaceLoadReturnedNoValue"), Logger, ResultDetails.Create("name", request.Name));
        }

        // Deleting somebody else's project is the sharpest form of the thing workspaces:write used
        // to permit across the whole tenant, so it asks the same question the update does.
        var permitted = await _access.MayWrite(foundValue, ct).ConfigureAwait(false);
        if (!permitted.IsSuccess) return permitted;

        var unprotected = await RefuseDefault(foundValue, ct).ConfigureAwait(false);
        if (!unprotected.IsSuccess) return unprotected;

        foreach (var keeper in Resolve<IEnumerable<IWorkspaceOwnershipKeeper>>())
        {
            var kept = await keeper.AdmitsDelete(foundValue, ct).ConfigureAwait(false);
            if (!kept.IsSuccess) return kept;
        }

        return await DeleteWithPermissions(foundValue, ct).ConfigureAwait(false);
    }

    // The default workspace of an organization is where its things are placed when they name no workspace (FDW-3668), so it stays.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> RefuseDefault(IWorkspaceImplementationConfiguration workspace, CancellationToken ct)
    {
        var ownership = await WorkspaceOwnershipReader.Read(Resolve<IOrganizationConfigurationProvider>(), workspace, Logger, ct).ConfigureAwait(false);
        if (!ownership.HasSucceeded(out var ownershipValue)) return ownership.PassUp();

        return ownershipValue is { DefaultFor: { } organization }
            ? Failure.From(WorkspacesResultCodes.ByName("DefaultWorkspaceProtected"), Logger, ResultDetails.Create("name", workspace.Name, "organization", organization.Name))
            : Result.Succeeded();
    }

    /// <summary>Deletes the workspace, then the variations it owns, then its own permissions and their grants.</summary>
    /// <remarks>
    /// The workspace first: if it refuses to go, nothing else has been touched and its role grants
    /// survive. The variations are retired next, because a variation is only its workspace's view of a data set and
    /// nothing else can delete one. The permissions are named by the workspace's Id, so any left behind by a failure after
    /// that can never grant another workspace; the result still reports them, since the delete was not
    /// clean (FDW-937). The service is resolved before anything is deleted.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> DeleteWithPermissions(IWorkspaceImplementationConfiguration workspace, CancellationToken ct)
    {
        if (TryResolve<IWorkspacePermissions>() is not { } permissions)
        {
            return Failure.From(WorkspacesResultCodes.ByName("WorkspacePermissionsUnavailable"), Logger, ResultDetails.Create("name", workspace.Name, "step", "deleted"));
        }

        // Deleting the workspace releases what it owns, which passes the owned item gate (FDW-8121). The resource rows are retired by the delete
        // itself, in its one unit of write: a caller who may not release one of them deletes nothing, and a delete that fails releases nothing.
        var deleted = await Resolve<IWorkspaceOwnedItemGate>().Release(
            workspace, [.. workspace.Resources], token => _provider.Delete(workspace.Id, token), ct).ConfigureAwait(false);
        if (!deleted.IsSuccess) return deleted;

        var retired = await RetireVariations(workspace, ct).ConfigureAwait(false);
        if (!retired.IsSuccess) return retired;

        var removed = await permissions.Remove(workspace.Id, ct).ConfigureAwait(false);
        if (removed.IsCancelled) return removed;

        if (removed.IsSuccess) return removed;

        return Failure.From(WorkspacesResultCodes.ByName("WorkspacePermissionsNotRemoved"), Logger, ResultDetails.Create("name", workspace.Name, "id", workspace.Id.ToString("D", CultureInfo.InvariantCulture),
                "reason", removed.FailureReason().Message));
    }

    /// <summary>Retires every variation the workspace owns; the first that will not go fails the delete, naming it.</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> RetireVariations(IWorkspaceImplementationConfiguration workspace, CancellationToken ct)
    {
        var owned = await DataSetVariationQueries.OwnedBy(_variations, workspace.Id, ct).ConfigureAwait(false);
        if (!owned.HasSucceeded(out var ownedValue)) return owned.PassUp();

        foreach (var variation in ownedValue!)
        {
            var retired = await _variations.Delete(variation.Id, ct).ConfigureAwait(false);
            if (retired.IsCancelled) return retired;

            if (retired.IsSuccess) continue;

            return Failure.From(WorkspacesResultCodes.ByName("WorkspaceVariationsNotRemoved"), Logger, ResultDetails.Create("name", workspace.Name, "variation", variation.Name,
                    "reason", retired.FailureReason().Message));
        }

        return Result.Succeeded();
    }
}
