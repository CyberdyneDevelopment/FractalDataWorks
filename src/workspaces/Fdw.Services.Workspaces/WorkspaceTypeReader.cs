using Fdw.Results;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces;

/// <summary>
/// Reads the type a workspace is, and refuses a row whose implementation is not a registered workspace type (FDW-9443).
/// </summary>
/// <remarks>
/// No type is assumed: the implementation is the one the workspace's domain row names, and a name that is not an option of <see cref="WorkspaceTypes"/> is the coded failure
/// <c>WorkspaceImplementationUnregistered</c>. Every decision that depends on what a workspace is reads the type here, so one rule decides it and nothing compares a name.
/// </remarks>
public static class WorkspaceTypeReader
{
    /// <summary>Reads the type of <paramref name="config"/>.</summary>
    /// <param name="config">The workspace's configuration, read through its domain row.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>The type, or <c>WorkspaceImplementationUnregistered</c> when the row names none that is registered.</returns>
    public static IGenericResult<IWorkspaceType> Read(IWorkspaceImplementationConfiguration config, ILogger logger)
    {
        // A row that names no implementation at all is the same refusal as one that names an unregistered type: no lookup is made with no name (the lookup of a type refuses a null key).
        var type = string.IsNullOrEmpty(config.Implementation) ? WorkspaceTypes.NotFound : WorkspaceTypes.ByName(config.Implementation);
        return ReferenceEquals(type, WorkspaceTypes.NotFound)
            ? GenericResult<IWorkspaceType>.Failure(
                WorkspacesResultCodes.ByName("WorkspaceImplementationUnregistered"), logger,
                ResultDetails.Create("name", config.Name, "value", config.Implementation))
            : GenericResult<IWorkspaceType>.Success(type);
    }
}
