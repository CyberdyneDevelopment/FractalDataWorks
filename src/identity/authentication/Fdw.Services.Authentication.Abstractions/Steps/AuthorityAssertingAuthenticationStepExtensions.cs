using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Authentication.Abstractions.Steps;

/// <summary>
/// The read of an authority-asserting step that takes the step row's settings, answered for any such step.
/// </summary>
/// <remarks>
/// A step that implements <see cref="IConfiguredAuthorityAssertingAuthenticationStep"/> answers from the
/// authority its settings name. Any other authority-asserting step relays one authority, so the
/// settings change nothing and the unnamed read answers.
/// </remarks>
public static class AuthorityAssertingAuthenticationStepExtensions
{
    /// <summary>Reads the authority the given settings name and returns the methods it permits the step to assert.</summary>
    /// <param name="step">The authority-asserting step.</param>
    /// <param name="configuration">The step row's Configuration column; null when the row carries none.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The step's answer.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Task<Result<IReadOnlyList<string>>> ProvableMethods(
        this IAuthorityAssertingAuthenticationStep step, string? configuration, CancellationToken cancellationToken = default)
        => step is IConfiguredAuthorityAssertingAuthenticationStep configured
            ? configured.ProvableMethods(configuration, cancellationToken)
            : step.ProvableMethods(cancellationToken);
}
