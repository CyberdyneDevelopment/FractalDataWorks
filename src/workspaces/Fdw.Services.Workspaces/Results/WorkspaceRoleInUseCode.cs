using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>A role that someone holds, that is asked for, or that whoever joins is given was to be removed.</summary>
/// <remarks>HTTP 409. Nothing is changed; the people are given another role first.</remarks>
[TypeOption(typeof(WorkspacesResultCodes), "WorkspaceRoleInUse", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WorkspaceRoleInUseCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceRoleInUseCode"/> class.</summary>
    public WorkspaceRoleInUseCode()
        : base(41005, "WorkspaceRoleInUse",
            ResultSeverities.ByName("Error"),
            "The role '{role}' of workspace '{name}' cannot be removed: {reason}",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
