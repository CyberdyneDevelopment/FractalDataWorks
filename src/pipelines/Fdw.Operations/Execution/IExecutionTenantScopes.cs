using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;

namespace Fdw.Operations.Execution;

/// <summary>
/// Says which tenants' rows a caller reaches, in the stores that have no row-level security (FDW-8429, FDW-8194). It is the one place a
/// <see cref="ExecutionTenantScope"/> is made for a caller.
/// </summary>
/// <remarks>
/// <para>
/// The reach follows the database's tenant rule (<c>security.fn_TenantFilter</c> and <c>security.fn_TenantWriteFilter</c>): a system context
/// reaches everything; a caller acting in the global tenant reaches every tenant but the system tenant; a caller acting in a tenant reaches that
/// tenant; the system tenant's rows are for the system context. A tenant run of the global tenant reads every tenant but the system tenant and
/// changes only its own.
/// </para>
/// <para>
/// Three server settings widen it, each shipped off (<see cref="ExecutionReachSettings"/>). A setting is read when a caller it can matter to
/// asks, so a change takes effect without a restart. A read that fails is a failure and never the declared value.
/// </para>
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IExecutionTenantScopes
{
    /// <summary>The tenants whose execution items the caller may read.</summary>
    /// <param name="caller">The current authentication context, or <see langword="null"/> when there is none.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The scope; a failure when a setting or a membership it depends on cannot be read.</returns>
    Task<Result<ExecutionTenantScope>> ToReadItems(IAuthenticationContext? caller, CancellationToken cancellationToken = default);

    /// <summary>The tenants whose execution items the caller may change: transition, record an event on, complete, record an item in.</summary>
    /// <param name="caller">The current authentication context, or <see langword="null"/> when there is none.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The scope; a failure when a setting or a membership it depends on cannot be read.</returns>
    Task<Result<ExecutionTenantScope>> ToChangeItems(IAuthenticationContext? caller, CancellationToken cancellationToken = default);

    /// <summary>The tenants whose other operational rows the caller reaches: the administrative audit, escalation alerts, UI feedback.</summary>
    /// <param name="caller">The current authentication context, or <see langword="null"/> when there is none.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The scope; a failure when a setting it depends on cannot be read.</returns>
    Task<Result<ExecutionTenantScope>> ToReachRows(IAuthenticationContext? caller, CancellationToken cancellationToken = default);

    /// <summary>Writes to the log each widening setting that is on, as the host starts.</summary>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>Success; a failure when a setting cannot be read, or one is on that the host cannot honor.</returns>
    Task<Result> ReportWidenedReach(CancellationToken cancellationToken = default);
}
