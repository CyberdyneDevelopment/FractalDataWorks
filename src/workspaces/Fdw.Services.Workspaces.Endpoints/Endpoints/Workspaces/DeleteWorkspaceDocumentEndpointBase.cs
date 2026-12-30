using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Deletes a document of a workspace (FDW-8981): its file is removed and its record retired; write standing is required.</summary>
public abstract class DeleteWorkspaceDocumentEndpointBase : CrudDeleteEndpointBase<WorkspaceDocumentRouteRequest>
{
    private readonly IWorkspaceConfigurationProvider _workspaces;
    private readonly IWorkspaceAccessPolicy _access;
    private IWorkspaceImplementationConfiguration? _writable;

    /// <summary>Initializes a new instance of the <see cref="DeleteWorkspaceDocumentEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="workspaces">The workspaces.</param>
    /// <param name="access">The access policy.</param>
    protected DeleteWorkspaceDocumentEndpointBase(
        ILogger<DeleteWorkspaceDocumentEndpointBase> logger,
        IWorkspaceConfigurationProvider workspaces,
        IWorkspaceAccessPolicy access) : base(logger)
    {
        _workspaces = workspaces;
        _access = access;
    }

    /// <inheritdoc />
    protected override string ResourceName => "workspaces";

    /// <inheritdoc />
    protected override bool ResourceDecidesAccess => true;

    /// <inheritdoc />
    protected override string Route => "/workspaces/{Name}/documents/{Id}";

    /// <inheritdoc />
    protected override string EndpointSummary => "Delete a workspace's document";

    /// <inheritdoc />
    protected override string EndpointDescription => "Removes the document's file and retires its record. A document the workspace does not hold answers 404.";

    /// <inheritdoc />
    protected override string GetResourceIdentifier(WorkspaceDocumentRouteRequest request) => request.Id.ToString("D");

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<bool>> CheckExistsForDelete(WorkspaceDocumentRouteRequest request, CancellationToken ct)
    {
        // The workspace is looked up and judged here, once: the document's own existence is the service's answer (the layer's not-found, a 404) when it is asked to delete.
        var workspace = await WorkspaceDocumentAccess.ToManage(_workspaces, _access, request.Name, Logger, ct).ConfigureAwait(false);
        if (!workspace.HasSucceeded(out var workspaceValue) || workspaceValue is not { } writable)
            return workspace.PassUp<bool>();

        _writable = writable;
        return Result<bool>.Succeeded(true);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result> Delete(WorkspaceDocumentRouteRequest request, CancellationToken ct)
    {
        if (_writable is not { } workspace)
            throw new InvalidOperationException("A document is deleted only after its workspace was found and judged writable.");

        return await Resolve<IWorkspaceDocuments>().Delete(workspace, request.Id, ct).ConfigureAwait(false);
    }
}
