using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Workspaces;

/// <summary>Refuses a change that would leave a thing without an owning workspace, for one kind that must keep one (FDW-11040).</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IWorkspaceOwnershipKeeper
{
    /// <summary>Judges the detach of one resource.</summary>
    /// <param name="workspace">The workspace detached from.</param>
    /// <param name="resource">The resource row.</param>
    /// <param name="cancellationToken">Cancels the judgment.</param>
    /// <returns>Success, or why the resource keeps its owner.</returns>
    Task<Result> AdmitsDetach(IWorkspaceImplementationConfiguration workspace, WorkspaceResourceConfiguration resource, CancellationToken cancellationToken = default);

    /// <summary>Judges giving an owner to a thing that has none.</summary>
    /// <param name="kind">The thing's kind.</param>
    /// <param name="resourceId">The thing's durable id.</param>
    /// <param name="cancellationToken">Cancels the judgment.</param>
    /// <returns>Success, or why the caller may not give it one.</returns>
    Task<Result> AdmitsAdoption(string kind, Guid resourceId, CancellationToken cancellationToken = default);

    /// <summary>Judges the delete of a workspace.</summary>
    /// <param name="workspace">The workspace to be deleted.</param>
    /// <param name="cancellationToken">Cancels the judgment.</param>
    /// <returns>Success, or what the workspace owns that keeps it.</returns>
    Task<Result> AdmitsDelete(IWorkspaceImplementationConfiguration workspace, CancellationToken cancellationToken = default);
}
