using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Services.Workspaces.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Counts the documents linked to the workspace, when the caller may read them (FDW-8984).</summary>
/// <remarks>
/// <see cref="IWorkspaceDocuments"/> does not judge the caller, so read standing is asked first. A caller who may view the workspace and not read its documents
/// gets no count (null), never a zero that would say the workspace holds none; a decision that could not be made ends the report as it was given.
/// </remarks>
[TypeOption(typeof(WorkspaceReadinessCounts), "Documents")]
[ExcludeFromCodeCoverage]
public sealed class DocumentsWorkspaceReadinessCount : WorkspaceReadinessCountBase
{
    /// <summary>Initializes a new instance of the <see cref="DocumentsWorkspaceReadinessCount"/> class.</summary>
    public DocumentsWorkspaceReadinessCount()
        : base("Documents")
    {
    }

    /// <inheritdoc />
    public override async Task<IGenericResult> Count(
        IWorkspaceImplementationConfiguration workspace, WorkspaceReadinessResponse response, IServiceProvider services, ILogger logger,
        CancellationToken cancellationToken = default)
    {
        var permitted = await services.GetRequiredService<IWorkspaceAccessPolicy>().MayReadItems(workspace, DocumentItemType.KindName, cancellationToken).ConfigureAwait(false);
        if (permitted.IsFailure)
            return WorkspaceAccessRefusals.IsUndetermined(permitted) ? permitted : GenericResult.Success();

        var documents = await services.GetRequiredService<IWorkspaceDocuments>().Count(workspace, cancellationToken).ConfigureAwait(false);
        if (documents.IsFailure) return documents;

        response.Documents = documents.Value;
        return GenericResult.Success();
    }
}
