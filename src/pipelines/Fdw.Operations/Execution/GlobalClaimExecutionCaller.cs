using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;

namespace Fdw.Operations.Execution;

/// <summary>
/// A caller that carries the <c>globalTenant</c> claim, issued only on a token for the global tenant: every tenant is reached, the system tenant
/// only where <see cref="ExecutionReachSettings.GlobalCallerReachesSystemTenant"/> is on.
/// </summary>
[TypeOption(typeof(ExecutionCallerKinds), "GlobalClaim")]
public sealed class GlobalClaimExecutionCaller : ExecutionCallerKindBase
{
    /// <summary>Initializes a new instance of the <see cref="GlobalClaimExecutionCaller"/> class.</summary>
    public GlobalClaimExecutionCaller()
        : base("GlobalClaim", precedence: 40)
    {
    }

    /// <inheritdoc />
    public override bool Is(IAuthenticationContext? caller) => ServerWriters.ActsInGlobalTenant(caller);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override Task<Result<ExecutionTenantScope>> Rows(IAuthenticationContext? caller, IExecutionReachFacts facts, CancellationToken cancellationToken = default)
        => EveryTenant(facts, cancellationToken);
}
