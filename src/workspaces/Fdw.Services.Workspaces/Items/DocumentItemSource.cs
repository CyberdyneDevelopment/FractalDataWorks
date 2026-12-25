using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Workspaces.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>Lists the documents of a workspace, which are kept as document records that name it (FDW-8981).</summary>
/// <param name="documents">Reads the documents.</param>
public sealed class DocumentItemSource(IWorkspaceDocuments documents) : IWorkspaceItemSource
{
    /// <inheritdoc/>
    public string ItemType => DocumentItemType.KindName;

    /// <inheritdoc/>
    public async Task<IGenericResult<WorkspaceItemPage>> List(WorkspaceItemsAsked asked, CancellationToken cancellationToken = default)
    {
        var listed = await documents.List([asked.Workspace], null, cancellationToken).ConfigureAwait(false);
        return listed.IsFailure || listed.Value is not { } all
            ? listed.ToNewResult<WorkspaceItemPage>()
            : GenericResult<WorkspaceItemPage>.Success(
                WorkspaceItemPage.Of(all.Select(document => new WorkspaceItem(document.Id, document.Title, ItemType, null, document.UploadedAt, asked.Rights)), asked));
    }
}
