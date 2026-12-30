using System.Collections.Generic;
using Fdw.Services.Abstractions.Creation;

namespace Fdw.Services.Workspaces;

/// <summary>A workspace to be made.</summary>
/// <param name="Configuration">The workspace, of any type: a record of the type's own, with its id and its <c>Implementation</c> stated.</param>
public sealed record NewWorkspace(IWorkspaceImplementationConfiguration Configuration) : ICreationRequest
{
    /// <inheritdoc/>
    public IReadOnlyList<string> Parts => [WorkspaceParts.Permissions];
}
