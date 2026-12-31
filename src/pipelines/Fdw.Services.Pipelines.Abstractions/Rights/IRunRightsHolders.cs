using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Pipelines.Abstractions.Rights;

/// <summary>The holders of one kind, of every tenant.</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IRunRightsHolders
{
    /// <summary>Gets the kind of holder this reads.</summary>
    string Kind { get; }

    /// <summary>Reads every holder that carries a grant or run roles.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The holders, or why they could not be read.</returns>
    Task<Result<IReadOnlyList<RunRightsHolder>>> Holders(CancellationToken cancellationToken = default);

    /// <summary>Removes a holder's run roles and switches it off.</summary>
    /// <param name="holder">The holder, as read by <see cref="Holders"/>.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success, or why it was not written.</returns>
    Task<Result> RemoveRights(RunRightsHolder holder, CancellationToken cancellationToken = default);
}
