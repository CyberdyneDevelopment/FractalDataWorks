using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Documents.Records.Abstractions.Links;
using Fdw.Services.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>A workspace a document can be linked to (FDW-8979): there when its row in <c>workspace.Workspace</c> is current.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DocumentLinkTargetKinds), "Workspace")]
public sealed class WorkspaceDocumentLinkTargetKind : DocumentLinkTargetKindBase
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceDocumentLinkTargetKind"/> class.</summary>
    public WorkspaceDocumentLinkTargetKind()
        : base("Workspace")
    {
    }

    /// <inheritdoc />
    public override Citation Cites => Citation.Of("workspace.Workspace");
}
