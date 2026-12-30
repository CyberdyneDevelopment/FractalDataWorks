using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;

namespace Fdw.Operations.Execution;

/// <summary>
/// Any other caller: the tenant it acts in, and nothing when it states none. One that acts in the system tenant without the system context
/// reaches nothing: that tenant's rows are for the system context, whoever states it (FDW-8194).
/// </summary>
[TypeOption(typeof(ExecutionCallerKinds), "Tenant")]
public sealed class TenantExecutionCaller : ExecutionCallerKindBase
{
    /// <summary>Initializes a new instance of the <see cref="TenantExecutionCaller"/> class.</summary>
    public TenantExecutionCaller()
        : base("Tenant", precedence: 60)
    {
    }

    /// <inheritdoc />
    public override bool Is(IAuthenticationContext? caller) => caller is not null;

    /// <inheritdoc />
    [ReturnsResultCodes]
    public override Task<Result<ExecutionTenantScope>> Rows(IAuthenticationContext? caller, IExecutionReachFacts facts, CancellationToken cancellationToken = default)
        => Reach(caller?.ActiveTenantId == AuthConstants.SystemTenantId ? ExecutionTenantScope.Nothing : ExecutionTenantScope.Only(caller?.ActiveTenantId), cancellationToken);
}
