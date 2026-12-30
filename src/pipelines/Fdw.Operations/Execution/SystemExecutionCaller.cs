using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;

namespace Fdw.Operations.Execution;

/// <summary>A system context: everything is reached, the system tenant included.</summary>
[TypeOption(typeof(ExecutionCallerKinds), "SystemContext")]
public sealed class SystemExecutionCaller : ExecutionCallerKindBase
{
    /// <summary>Initializes a new instance of the <see cref="SystemExecutionCaller"/> class.</summary>
    public SystemExecutionCaller()
        : base("SystemContext", precedence: 20)
    {
    }

    /// <inheritdoc />
    public override bool Is(IAuthenticationContext? caller) => caller is { IsSystemContext: true };

    /// <inheritdoc />
    [ReturnsResultCodes]
    public override Task<Result<ExecutionTenantScope>> Rows(IAuthenticationContext? caller, IExecutionReachFacts facts, CancellationToken cancellationToken = default)
        => Reach(ExecutionTenantScope.Everything, cancellationToken);
}
