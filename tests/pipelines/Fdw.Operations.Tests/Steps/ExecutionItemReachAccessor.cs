using Fdw.Services.Authentication.Abstractions.Security;

namespace Fdw.Operations.Tests.Steps;

/// <summary>Holds the caller one call of the scenarios acts for (FDW-7989).</summary>
internal sealed class ExecutionItemReachAccessor(IAuthenticationContext? caller) : IAuthenticationContextAccessor
{
    /// <inheritdoc />
    public IAuthenticationContext? Current { get; set; } = caller;
}
