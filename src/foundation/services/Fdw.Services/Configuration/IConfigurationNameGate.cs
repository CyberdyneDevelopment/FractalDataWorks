using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;

namespace Fdw.Services.Configuration;

/// <summary>Declares that a provider decides whether a member may have a name in its tenant (FDW-10905).</summary>
/// <typeparam name="TImplementationConfiguration">The domain's implementation contract.</typeparam>
/// <remarks>
/// The base asks it in every write that gives a member a name its tenant has no current row of: a new member, a rename, and a move to another tenant. A write that keeps
/// the name and the tenant does not ask. It is asked before a row of the member is written. A refusal is the result of the write and the unit rolls back.
/// </remarks>
public interface IConfigurationNameGate<in TImplementationConfiguration>
    where TImplementationConfiguration : IImplementationConfiguration
{
    /// <summary>Admits or refuses the name.</summary>
    /// <param name="record">The member as the write states it.</param>
    /// <param name="name">The name the write gives it.</param>
    /// <param name="unit">The write's unit of work. A read of the member's own table runs on it.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success to go on; otherwise the refusal that is the write's result.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result> AdmitsName(TImplementationConfiguration record, string name, ConfigurationWriteScope unit, CancellationToken cancellationToken = default);
}
