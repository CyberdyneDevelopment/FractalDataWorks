using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;

namespace Fdw.Operations.Execution;

/// <summary>
/// A caller whose token states the global tenant without the <c>globalTenant</c> claim, as a workload's does: it reaches the global tenant's
/// rows. Where <see cref="ExecutionReachSettings.GlobalWorkloadReachesEveryTenant"/> is on and its principal holds a membership in the global
/// tenant, it reads and changes execution items as a caller acting in the global tenant does. The tenant claim alone never widens.
/// </summary>
[TypeOption(typeof(ExecutionCallerKinds), "GlobalToken")]
public sealed class GlobalTokenExecutionCaller : ExecutionCallerKindBase
{
    /// <summary>Initializes a new instance of the <see cref="GlobalTokenExecutionCaller"/> class.</summary>
    public GlobalTokenExecutionCaller()
        : base("GlobalToken", precedence: 50)
    {
    }

    /// <inheritdoc />
    public override bool Is(IAuthenticationContext? caller)
        => caller is { IsSystemContext: false, ActiveTenantId: { } tenant } && tenant == AuthConstants.GlobalTenantId;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<ExecutionTenantScope>> ItemsToChange(IAuthenticationContext? caller, IExecutionReachFacts facts, CancellationToken cancellationToken = default)
    {
        var on = await facts.IsOn(ExecutionReachSettings.GlobalWorkloadReachesEveryTenant, cancellationToken).ConfigureAwait(false);
        if (!on.HasSucceeded(out var onValue))
            return on.PassUp<ExecutionTenantScope>();

        if (!onValue || caller is null)
            return await Rows(caller, facts, cancellationToken).ConfigureAwait(false);

        var member = await facts.HoldsGlobalMembership(caller, cancellationToken).ConfigureAwait(false);
        if (!member.HasSucceeded(out var memberValue))
            return member.PassUp<ExecutionTenantScope>();

        return memberValue
            ? await EveryTenant(facts, cancellationToken).ConfigureAwait(false)
            : await Rows(caller, facts, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodes]
    public override Task<Result<ExecutionTenantScope>> Rows(IAuthenticationContext? caller, IExecutionReachFacts facts, CancellationToken cancellationToken = default)
        => Reach(ExecutionTenantScope.Only(AuthConstants.GlobalTenantId), cancellationToken);
}
