using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;

namespace Fdw.Operations.Execution;

/// <summary>
/// A tenant run of the global tenant (the context the host builds for work acting as no person): it reads every tenant's execution items, the
/// system tenant's only where <see cref="ExecutionReachSettings.GlobalRunReachesSystemTenant"/> is on, and changes only the global tenant's.
/// The context's type is what is read, as the connection layer reads it (<c>TenantRun = 1</c>), never a claim (FDW-7989).
/// </summary>
[TypeOption(typeof(ExecutionCallerKinds), "GlobalRun")]
public sealed class GlobalRunExecutionCaller : ExecutionCallerKindBase
{
    /// <summary>Initializes a new instance of the <see cref="GlobalRunExecutionCaller"/> class.</summary>
    public GlobalRunExecutionCaller()
        : base("GlobalRun", precedence: 30)
    {
    }

    /// <inheritdoc />
    public override bool Is(IAuthenticationContext? caller)
        => caller is TenantRunAuthenticationContext { IsSystemContext: false, ActiveTenantId: { } tenant } && tenant == AuthConstants.GlobalTenantId;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override Task<Result<ExecutionTenantScope>> ItemsToRead(IAuthenticationContext? caller, IExecutionReachFacts facts, CancellationToken cancellationToken = default)
        => EveryTenant(facts, ExecutionReachSettings.GlobalRunReachesSystemTenant, cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodes]
    public override Task<Result<ExecutionTenantScope>> Rows(IAuthenticationContext? caller, IExecutionReachFacts facts, CancellationToken cancellationToken = default)
        => Reach(ExecutionTenantScope.Only(AuthConstants.GlobalTenantId), cancellationToken);
}
