using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Results;

namespace Fdw.Operations.Execution;

/// <summary>
/// Says which tenant a person's manual trigger of a pipeline records its run in (FDW-8428), as the server setting <c>ManualTriggerRecordsTenantOf</c> states.
/// </summary>
/// <remarks>
/// It changes only the tenant the trigger states. The tracker records an item only in a tenant the caller may change (<see cref="IExecutionTenantScopes"/>), so no
/// choice gives a caller more reach than it has.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IManualTriggerTenants
{
    /// <summary>The choice in force, read now so a change of the setting takes effect without a restart.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The choice; a failure when the setting cannot be read or states neither choice.</returns>
    Task<Result<IRunTenantChoice>> Current(CancellationToken cancellationToken = default);
}
