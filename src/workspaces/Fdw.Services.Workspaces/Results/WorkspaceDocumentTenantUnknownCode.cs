using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>
/// A document was to be added to a workspace whose row states no tenant (FDW-8981).
/// </summary>
/// <remarks>
/// Caller-input validation: HTTP 400. The document type and the other definitions a workspace document is saved under are found by tenant and organization, so a workspace with
/// no tenant has none in force; none is assumed in its place.
/// </remarks>
[TypeOption(typeof(WorkspacesResultCodes), "WorkspaceDocumentTenantUnknown", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WorkspaceDocumentTenantUnknownCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceDocumentTenantUnknownCode"/> class.</summary>
    public WorkspaceDocumentTenantUnknownCode()
        : base(20050, "WorkspaceDocumentTenantUnknown",
            ResultSeverities.ByName("Error"),
            "A document cannot be added to workspace '{name}': it states no tenant, so no document definition is in force for it",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
