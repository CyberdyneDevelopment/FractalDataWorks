using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Logging;
using Fdw.Services.Workspaces.Results;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Lists the documents of a workspace (FDW-8981), optionally those about one thing; read standing is required.</summary>
/// <remarks>
/// With a subject stated, the documents about that thing in the workspaces it was promoted out of are listed too (FDW-8984), each marked with its workspace. Documents
/// stay where they were added, so the sources are the ones <see cref="IPromotionSources"/> gives the caller (the same as the discussion's); a source the caller may
/// not read the documents of leaves its documents out and is not said to exist.
/// </remarks>
public abstract class ListWorkspaceDocumentsEndpointBase : CrudGetEndpointBase<ListWorkspaceDocumentsRequest, WorkspaceDocumentListResponse>
{
    private readonly IWorkspaceConfigurationProvider _workspaces;
    private readonly IWorkspaceAccessPolicy _access;

    /// <summary>Initializes a new instance of the <see cref="ListWorkspaceDocumentsEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="workspaces">The workspaces.</param>
    /// <param name="access">The access policy.</param>
    protected ListWorkspaceDocumentsEndpointBase(
        ILogger<ListWorkspaceDocumentsEndpointBase> logger,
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
    protected override string Route => "/workspaces/{Name}/documents";

    /// <inheritdoc />
    protected override string EndpointSummary => "List a workspace's documents";

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Returns the documents added to this workspace, newest upload first. Narrow it with subjectKind and subjectId, sent together; "
        + "with a subject stated it also answers the documents about that thing from the workspaces it was promoted out of, each marked with its workspace.";

    /// <inheritdoc />
    protected override string GetResourceIdentifier(ListWorkspaceDocumentsRequest request) => request.Name;

    /// <inheritdoc />
    protected override async Task<IGenericResult<WorkspaceDocumentListResponse?>> FindByIdentifier(ListWorkspaceDocumentsRequest request, CancellationToken ct)
    {
        // A filter that is half sent is refused, never ignored: a kind that matched every document would answer a different question. The notes route refuses it
        // the same way, through the same judgement (FDW-8984).
        var stated = WorkspaceSubjectFilter.Stated(request.Name, request.SubjectKind, request.SubjectId, Logger);
        if (stated.IsFailure) return stated.ToNewResult<WorkspaceDocumentListResponse?>();

        var workspace = await WorkspaceDocumentAccess.ToRead(_workspaces, _access, request.Name, Logger, ct).ConfigureAwait(false);
        if (workspace.IsFailure || workspace.Value is not { } readable)
            return workspace.ToNewResult<WorkspaceDocumentListResponse?>();

        var subject = stated.Value ? new WorkspaceDocumentSubject(request.SubjectKind!, request.SubjectId!.Value) : null;
        var workspaces = stated.Value
            ? await WithPromotionSources(readable, subject!, ct).ConfigureAwait(false)
            : GenericResult<IReadOnlyList<IWorkspaceImplementationConfiguration>>.Success([readable]);
        if (workspaces.IsFailure) return workspaces.ToNewResult<WorkspaceDocumentListResponse?>();

        var listed = await Resolve<IWorkspaceDocuments>().List(workspaces.Value!, subject, ct).ConfigureAwait(false);
        return listed.IsFailure || listed.Value is not { } items
            ? listed.ToNewResult<WorkspaceDocumentListResponse?>()
            : GenericResult<WorkspaceDocumentListResponse?>.Success(new WorkspaceDocumentListResponse { Items = [.. items.Select(WorkspaceDocumentResponse.From)] });
    }

    // The workspace and the ones the thing was promoted out of that the caller may view AND read the documents of. A source the caller may not read is left out; a
    // decision that could not be made is passed up as it was given, never read as a refusal.
    private async Task<IGenericResult<IReadOnlyList<IWorkspaceImplementationConfiguration>>> WithPromotionSources(
        IWorkspaceImplementationConfiguration workspace, WorkspaceDocumentSubject subject, CancellationToken ct)
    {
        var sources = await Resolve<IPromotionSources>().ViewableSources(workspace, subject.Kind, subject.Id, ct).ConfigureAwait(false);
        if (sources.IsFailure) return sources.ToNewResult<IReadOnlyList<IWorkspaceImplementationConfiguration>>();

        List<IWorkspaceImplementationConfiguration> readable = [workspace];
        foreach (var source in sources.Value!)
        {
            var permitted = await _access.MayReadItems(source, DocumentItemType.KindName, ct).ConfigureAwait(false);
            if (permitted.IsSuccess)
            {
                readable.Add(source);
                continue;
            }

            if (WorkspaceAccessRefusals.IsUndetermined(permitted))
                return permitted.ToNewResult<IReadOnlyList<IWorkspaceImplementationConfiguration>>();

            PromotionReadLog.SourceLeftOut(Logger, source.Name, $"{subject.Kind} '{subject.Id:D}' (documents)");
        }

        return GenericResult<IReadOnlyList<IWorkspaceImplementationConfiguration>>.Success(readable);
    }
}
