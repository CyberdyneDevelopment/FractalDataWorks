using Fdw.Operations.Abstractions.Results;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Endpoints.Policies;

/// <summary>A policy request that cannot be taken as it is stated (FDW-9493): <c>PolicyConfigurationInvalid</c>, naming the policy and why.</summary>
public static class PolicyRefusal
{
    /// <summary>The refusal of a policy request.</summary>
    /// <typeparam name="TValue">The value the refused call would have answered.</typeparam>
    /// <param name="policy">The policy's name as the request states it.</param>
    /// <param name="reason">Why it is refused.</param>
    /// <param name="logger">The logger the refusal is logged on.</param>
    /// <returns>The failure.</returns>
    public static IGenericResult<TValue> Of<TValue>(string policy, string reason, ILogger logger) =>
        GenericResult.Failure(
            OperationsResultCodes.ByName("PolicyConfigurationInvalid"),
            logger,
            ResultDetails.Create().With("Policy", policy).With("Reason", reason)).ToNewResult<TValue>();
}
