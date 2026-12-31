using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;

namespace Fdw.Services.Data.Abstractions;

/// <summary>
/// Decides, when a pipeline run is admitted, whether it may write the owned paths and containers it writes, and records what is to be recorded
/// (FDW-8482).
/// </summary>
/// <remarks>
/// <para>
/// The decision is the one a change of an item asks (<c>IDataStoreItemOwnership.MayWriteAsRun</c>), at the owner's scope, as the identity the run
/// acts as: a member of the owner writes; anyone else needs the platform administrator's override or is answered by the setting
/// <c>DataStoreOwnerNonMemberWrite</c> alone, because the owning workspace's own rule is not asked of a run. An item nobody owns is not judged here: the store's rule, judged with the run's roles, is all that
/// applies to it.
/// </para>
/// <para>
/// A record states that a run was admitted to write an item, not that rows were written. Ownership is judged once, at admission: a change of owner
/// or setting takes effect for the next run.
/// </para>
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IDataStoreRunWrites
{
    /// <summary>Judges every owned item among what a run writes and, when each passes, records the entries the decisions ask for.</summary>
    /// <param name="runner">The identity the run acts as.</param>
    /// <param name="pipelineName">The pipeline the run is of.</param>
    /// <param name="targets">The containers the run writes.</param>
    /// <param name="cancellationToken">Cancels the reads and the record.</param>
    /// <returns>
    /// Success when the run may write them all; otherwise the first refusal or failure, with nothing recorded. A record that cannot be kept is a
    /// failure: the run must not be admitted.
    /// </returns>
    Task<Result> Admit(
        IAuthenticationContext runner, string pipelineName, IReadOnlyList<DataStoreRunTarget> targets, CancellationToken cancellationToken = default);
}
