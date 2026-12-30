using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>A workspace or a template stated a role, or a right of one, that cannot stand.</summary>
/// <remarks>Caller-input validation: HTTP 400.</remarks>
[TypeOption(typeof(WorkspacesResultCodes), "WorkspaceRoleInvalid", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WorkspaceRoleInvalidCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceRoleInvalidCode"/> class.</summary>
    public WorkspaceRoleInvalidCode()
        : base(20062, "WorkspaceRoleInvalid",
            ResultSeverities.ByName("Error"),
            "'{name}' cannot have the role '{role}': {reason}",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
