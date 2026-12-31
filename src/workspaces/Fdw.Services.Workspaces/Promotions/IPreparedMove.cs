using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Configuration;

namespace Fdw.Services.Workspaces.Promotions;

/// <summary>One item's move, judged and ready: everything that reads has been read, so the unit only writes (FDW-8982).</summary>
/// <remarks>
/// Two steps because some writes into a unit someone else opened cannot do their reads there: a data set's source columns are checked against the
/// containers before a unit opens (FDW-8596), and a read inside the unit would wait on the rows the unit holds.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IPreparedMove
{
    /// <summary>Gets the item's name, which the record of the promotion keeps as its label.</summary>
    string Label { get; }

    /// <summary>Gets what the item reads that a workspace may own, read through the kind's own reach.</summary>
    IReadOnlyList<PromotionDependency> Reaches { get; }

    /// <summary>Gets the refusals the kind itself makes of this item, each a failure that carries its own code; none when the item may move.</summary>
    IReadOnlyList<Result> Refusals { get; }

    /// <summary>Moves the item into the target workspace, inside a unit of work the caller opened and will commit.</summary>
    /// <param name="unit">The unit of work.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success once the item's writes are in the unit; otherwise the failure that stopped them, passed up as it is.</returns>
    Task<Result> Move(ConfigurationWriteScope unit, CancellationToken cancellationToken = default);
}
