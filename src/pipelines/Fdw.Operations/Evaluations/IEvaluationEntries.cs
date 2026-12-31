using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Operations.Evaluations;

/// <summary>The entries of rules that fire on entry (FDW-9499), kept in the operational store so a rule fires once per entry across hosts, restarts and slot swaps.</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
internal interface IEvaluationEntries
{
    /// <summary>Opens the entry of a rule whose criteria hold, unless it is open already.</summary>
    /// <param name="key">The entry.</param>
    /// <param name="at">When the criteria were seen to hold.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>True when this call opened it, so the rule fires; false when it was open already; a failure when it could not be read or kept, so nothing fires.</returns>
    Task<Result<bool>> Enter(EvaluationEntryKey key, DateTimeOffset at, CancellationToken cancellationToken = default);

    /// <summary>Closes the entry of a rule whose criteria no longer hold, if it is open.</summary>
    /// <param name="key">The entry.</param>
    /// <param name="at">When the criteria were seen not to hold.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Success, whether or not an entry was open; a failure when it could not be read or kept.</returns>
    Task<Result> Leave(EvaluationEntryKey key, DateTimeOffset at, CancellationToken cancellationToken = default);
}
