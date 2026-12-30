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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<WorkspaceItemPage>> List(WorkspaceItemsAsked asked, CancellationToken cancellationToken = default)
    {
        var listed = await documents.List([asked.Workspace], null, cancellationToken).ConfigureAwait(false);
        return !listed.HasSucceeded(out var listedValue) || listedValue is not { } all
            ? listed.PassUp<WorkspaceItemPage>()
            : Result<WorkspaceItemPage>.Succeeded(
                WorkspaceItemPage.Of(all.Select(document => new WorkspaceItem(document.Id, document.Title, ItemType, null, document.UploadedAt, asked.Rights)), asked));
    }
}
