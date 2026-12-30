using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;

namespace Fdw.Operations.Execution;

/// <summary>
/// The base of the kinds of caller: a kind states what it reaches among other rows; it changes execution items as it reaches rows, and reads them
/// as it changes them, unless it states otherwise.
/// </summary>
public abstract class ExecutionCallerKindBase : TypeOptionBase<ExecutionCallerKindBase>, IExecutionCallerKind
{
    /// <summary>Initializes a new instance of the <see cref="ExecutionCallerKindBase"/> class.</summary>
    /// <param name="name">The kind's name.</param>
    /// <param name="precedence">Its place in the order the kinds are tried in.</param>
    protected ExecutionCallerKindBase(string name, int precedence = int.MaxValue)
        : base(name)
    {
        Precedence = precedence;
    }

    /// <inheritdoc />
    public int Precedence { get; }

    /// <inheritdoc />
    public abstract bool Is(IAuthenticationContext? caller);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Task<Result<ExecutionTenantScope>> ItemsToRead(IAuthenticationContext? caller, IExecutionReachFacts facts, CancellationToken cancellationToken = default)
        => ItemsToChange(caller, facts, cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Task<Result<ExecutionTenantScope>> ItemsToChange(IAuthenticationContext? caller, IExecutionReachFacts facts, CancellationToken cancellationToken = default)
        => Rows(caller, facts, cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public abstract Task<Result<ExecutionTenantScope>> Rows(IAuthenticationContext? caller, IExecutionReachFacts facts, CancellationToken cancellationToken = default);

    /// <summary>A scope a kind states without reading anything.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="cancellationToken">A token that cancels the work.</param>
    /// <returns>The answer.</returns>
    [ReturnsResultCodes]
    protected static Task<Result<ExecutionTenantScope>> Reach(ExecutionTenantScope scope, CancellationToken cancellationToken = default)
        => Task.FromResult<Result<ExecutionTenantScope>>(Result<ExecutionTenantScope>.Succeeded(scope));

    /// <summary>
    /// The reach of a caller acting in the global tenant: every tenant, with the system tenant only where
    /// <see cref="ExecutionReachSettings.GlobalCallerReachesSystemTenant"/> is on.
    /// </summary>
    /// <param name="facts">Reads the setting.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The scope, or the setting's failed read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected static Task<Result<ExecutionTenantScope>> EveryTenant(IExecutionReachFacts facts, CancellationToken cancellationToken)
        => EveryTenant(facts, ExecutionReachSettings.GlobalCallerReachesSystemTenant, cancellationToken);

    /// <summary>Every tenant, with the system tenant only where <paramref name="systemTenant"/> is on.</summary>
    /// <param name="facts">Reads the setting.</param>
    /// <param name="systemTenant">The setting that admits the system tenant.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The scope, or the setting's failed read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected static async Task<Result<ExecutionTenantScope>> EveryTenant(
        IExecutionReachFacts facts, IExecutionReachSetting systemTenant, CancellationToken cancellationToken)
    {
        var on = await facts.IsOn(systemTenant, cancellationToken).ConfigureAwait(false);
        return !on.HasSucceeded(out var onValue)
            ? on.PassUp<ExecutionTenantScope>()
            : Result<ExecutionTenantScope>.Succeeded(onValue ? ExecutionTenantScope.Everything : ExecutionTenantScope.EveryBut(AuthConstants.SystemTenantId));
    }
}
