using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Data.Abstractions;

/// <summary>
/// Says how this server's joins match text when they run in memory (FDW-8053): the Federated data set's join, the Graph's merge join and lookup, and the joins a row reader
/// runs for a connection that has no engine of its own. A join a database runs follows that database's collation.
/// </summary>
/// <remarks>
/// A caller may ask only when the answer changes its result. The row query evaluator asks only when two key texts of a join differ in case
/// alone, so that reading the setting through a join of its own never comes back here.
/// A connection factory takes it as an optional dependency: a host builds the connection its server configuration is read through before any
/// service type registers the policy.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IInMemoryJoinPolicy
{
    /// <summary>Gets whether a join in memory ignores case when it matches text.</summary>
    /// <param name="cancellationToken">Cancels the read of the setting.</param>
    /// <returns>
    /// The server's choice. A failure when the setting cannot be read, states a value that is not a boolean, or is stated by no setting row and
    /// declared by neither the option nor the host: the declared value never stands in for a read that failed.
    /// </returns>
    Task<Result<bool>> IgnoresCase(CancellationToken cancellationToken = default);
}
