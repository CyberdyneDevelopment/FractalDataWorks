using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Workspaces;

/// <summary>
/// The workspaces the calling user may read.
/// </summary>
/// <remarks>
/// The same rule the data route applies to one workspace, <see cref="IWorkspaceAccessPolicy.MayReadItems"/>,
/// applied to every workspace, so a list of what a caller may query never offers one the route would
/// then refuse. A refusal is not an error here: the policy has already logged why, and the workspace is
/// simply not the caller's to read.
/// </remarks>
public static class ReadableWorkspaces
{
    /// <summary>Reads every workspace whose data sets the calling user may read.</summary>
    /// <param name="workspaces">Supplies the workspaces, with their members and resources.</param>
    /// <param name="access">Decides whether the caller may read each one.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The readable workspaces, or the failure reading them.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<IReadOnlyList<IWorkspaceImplementationConfiguration>>> Get(
        IWorkspaceConfigurationProvider workspaces,
        IWorkspaceAccessPolicy access,
        CancellationToken cancellationToken = default)
    {
        var all = await workspaces.Get(cancellationToken).ConfigureAwait(false);
        if (!all.HasSucceeded(out var allValue) || allValue is not { } candidates)
            return all;

        var readable = new List<IWorkspaceImplementationConfiguration>();
        foreach (var workspace in candidates)
        {
            var permitted = await access.MayReadItems(workspace, "DataSet", cancellationToken).ConfigureAwait(false);
            if (permitted.IsSuccess)
                readable.Add(workspace);
            else if (!WorkspaceAccessRefusals.IsRefusal(permitted))
                return permitted.PassUp<IReadOnlyList<IWorkspaceImplementationConfiguration>>();
        }

        return Result<IReadOnlyList<IWorkspaceImplementationConfiguration>>.Succeeded(readable);
    }
}
