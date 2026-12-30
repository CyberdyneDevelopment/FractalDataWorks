using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;

namespace Fdw.Operations.Execution;

/// <summary>No caller at all: nothing is reached.</summary>
[TypeOption(typeof(ExecutionCallerKinds), "NoCaller")]
public sealed class NoExecutionCaller : ExecutionCallerKindBase
{
    /// <summary>Initializes a new instance of the <see cref="NoExecutionCaller"/> class.</summary>
    public NoExecutionCaller()
        : base("NoCaller", precedence: 10)
    {
    }

    /// <inheritdoc />
    public override bool Is(IAuthenticationContext? caller) => caller is null;

    /// <inheritdoc />
    [ReturnsResultCodes]
    public override Task<Result<ExecutionTenantScope>> Rows(IAuthenticationContext? caller, IExecutionReachFacts facts, CancellationToken cancellationToken = default)
        => Reach(ExecutionTenantScope.Nothing, cancellationToken);
}
