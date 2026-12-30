using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Workspaces;

/// <summary>The one way a workspace of any type is made, by a person or by something that needs one, with its permissions.</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IWorkspaceWriter
{
    /// <summary>Makes a workspace and its permissions: all of it or none.</summary>
    /// <param name="workspace">The workspace.</param>
    /// <param name="cancellationToken">Cancels the creation until the first row is written.</param>
    /// <returns>The workspace's id, or the reason it was not made.</returns>
    Task<Result<Guid>> Create(NewWorkspace workspace, CancellationToken cancellationToken = default);

    /// <summary>Removes a workspace that was just made, with its permissions, because the thing it was made for could not be finished.</summary>
    /// <param name="workspace">The request it was made from.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, also when there is no such workspace; or a failure that names what was left.</returns>
    Task<Result> Remove(NewWorkspace workspace, CancellationToken cancellationToken = default);
}
