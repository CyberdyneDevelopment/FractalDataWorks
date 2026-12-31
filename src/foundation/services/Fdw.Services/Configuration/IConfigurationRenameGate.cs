using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Configuration;

/// <summary>Declares that a provider decides whether a member may take another name (FDW-10801).</summary>
/// <remarks>
/// The base asks it in every write that finds the member by its Id under another name, before a row of the member is written and inside the write's unit. The answer
/// reads other tables than the member's own, on a connection of its own. A refusal is the result of the write and the unit rolls back.
/// </remarks>
public interface IConfigurationRenameGate
{
    /// <summary>Admits or refuses the new name.</summary>
    /// <param name="id">The member's durable id.</param>
    /// <param name="storedName">The name the member has.</param>
    /// <param name="newName">The name the write gives it.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success to go on; otherwise the refusal that is the write's result.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result> AdmitsRename(Guid id, string storedName, string newName, CancellationToken cancellationToken = default);
}
