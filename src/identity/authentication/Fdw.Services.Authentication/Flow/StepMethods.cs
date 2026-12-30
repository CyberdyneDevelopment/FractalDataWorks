using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Steps;

namespace Fdw.Services.Authentication.Flow;

/// <summary>
/// The methods a step can prove when sign-in admission or flow administration asks, before any login has run (FDW-4697).
/// </summary>
public static class StepMethods
{
    /// <summary>Returns the methods the step declares plus, for a step that reads its authority, the ones that authority permits.</summary>
    /// <param name="step">The step.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The distinct methods the step can prove, or the step's failure when its authority cannot be read.</returns>
    /// <remarks>Reads with no step settings. A caller that holds the flow's step row passes the row's Configuration to <see cref="Of(IAuthenticationStep, string?, CancellationToken)"/>.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Task<Result<IReadOnlyList<string>>> Of(IAuthenticationStep step, CancellationToken cancellationToken = default)
        => Of(step, configuration: null, cancellationToken);

    /// <summary>
    /// Returns the methods the step declares plus, for a step that reads its authority, the ones the authority its settings for one flow name permits.
    /// </summary>
    /// <param name="step">The step.</param>
    /// <param name="configuration">The step row's Configuration column; null when the row carries none.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The distinct methods the step can prove, or the step's failure when its settings or its authority cannot be read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<IReadOnlyList<string>>> Of(IAuthenticationStep step, string? configuration, CancellationToken cancellationToken = default)
    {
        if (step is not IAuthorityAssertingAuthenticationStep asserting)
            return Result<IReadOnlyList<string>>.Succeeded(step.AuthenticationMethods);

        var provable = await asserting.ProvableMethods(configuration, cancellationToken).ConfigureAwait(false);
        if (!provable.HasSucceeded(out var provableValue) || provableValue is null)
            return provable;

        return Result<IReadOnlyList<string>>.Succeeded([.. step.AuthenticationMethods.Union(provableValue, StringComparer.Ordinal)]);
    }
}
