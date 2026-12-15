using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Services.Workspaces.Results;

/// <summary>
/// A provider asked for its members to be placed as a kind that states it cannot be owned by a workspace (FDW-8980).
/// </summary>
/// <remarks>
/// A server-side fault, not the caller's: HTTP 500. Placement and re-owning are driven by the kind a provider declares as its <c>PlacementKind</c>, not by the
/// caller's request, so a kind that cannot be owned is a wrong declaration in code. Placement writes an Owns link, so it asks the kind first, as owning a resource
/// through the owner service does. Nothing is placed in its place. A request that itself names such a kind as owned is the caller's input and is refused as
/// <c>WorkspaceResourceKindNotOwnable</c> (400).
/// </remarks>
[TypeOption(typeof(WorkspacesResultCodes), "PlacementKindNotOwnable", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class PlacementKindNotOwnableCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="PlacementKindNotOwnableCode"/> class.</summary>
    public PlacementKindNotOwnableCode()
        : base(90014, "PlacementKindNotOwnable",
            ResultSeverities.ByName("Error"),
            "'{name}' cannot be placed: '{kind}' is a workspace resource kind that cannot be owned by a workspace. The kinds that can be owned are: {kinds}",
            isRetryable: false)
    {
    }
}
