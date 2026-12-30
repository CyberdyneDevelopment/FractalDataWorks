using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>
/// A request about a workspace's documents is not one that can be answered: an upload with no file, no title or a half-stated subject, or a read with a range that cannot be
/// served (FDW-8981).
/// </summary>
/// <remarks>Caller-input validation: HTTP 400. The reason says which part of the request.</remarks>
[TypeOption(typeof(WorkspacesResultCodes), "WorkspaceDocumentInvalid", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WorkspaceDocumentInvalidCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceDocumentInvalidCode"/> class.</summary>
    public WorkspaceDocumentInvalidCode()
        : base(20051, "WorkspaceDocumentInvalid",
            ResultSeverities.ByName("Error"),
            "The request about the documents of workspace '{name}' cannot be answered: {reason}",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
