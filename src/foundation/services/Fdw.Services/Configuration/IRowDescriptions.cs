using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Results;

namespace Fdw.Services.Configuration;

/// <summary>
/// Where the description of the rows of a container is stored when it is not a column of the container's own table (FDW-6208): the search of such a
/// container asks it for the condition that a row's description holds a text, and for the text of the rows it returns.
/// </summary>
/// <remarks>
/// The condition is tested by the database in the query that reads or counts the container's rows (FDW-8149), so no query lists the rows a description
/// finds. The rows are named by their logical Id, the key the descriptions table keeps for the thing described.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IRowDescriptions
{
    /// <summary>Answers the condition on the container's rows that holds when a row's description contains a text (FDW-8149).</summary>
    /// <param name="text">The text to find.</param>
    /// <param name="cancellationToken">Cancels the read of the description language.</param>
    /// <returns>The condition, or the failure when a description cannot be compared, such as on a host that states no description language.</returns>
    Task<Result<IFilterNode>> DescribedBy(string text, CancellationToken cancellationToken = default);

    /// <summary>Reads the description of some rows.</summary>
    /// <param name="ids">The logical Ids of the rows.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The text of each row that has a description, by the Id of the row, or the failure of the read.</returns>
    Task<Result<IReadOnlyDictionary<Guid, string>>> TextsOf(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default);
}
