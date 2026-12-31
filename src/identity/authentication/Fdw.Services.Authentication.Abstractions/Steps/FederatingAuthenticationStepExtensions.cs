using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Authentication.Abstractions.Steps;

/// <summary>
/// The reads of a federating step that take the step row's settings, answered for any federating step.
/// </summary>
/// <remarks>
/// A step that implements <see cref="IConfiguredFederatingAuthenticationStep"/> answers from the
/// authority its settings name. Any other federating step hands every caller to one authority, so the
/// settings change nothing and the unnamed read answers.
/// </remarks>
public static class FederatingAuthenticationStepExtensions
{
    /// <summary>Names the authority the step hands the caller to under the given settings.</summary>
    /// <param name="step">The federating step.</param>
    /// <param name="configuration">The step row's Configuration column; null when the row carries none.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The step's answer.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Task<Result<string>> GetAuthorityName(
        this IFederatingAuthenticationStep step, string? configuration, CancellationToken cancellationToken = default)
        => step is IConfiguredFederatingAuthenticationStep configured
            ? configured.GetAuthorityName(configuration, cancellationToken)
            : step.GetAuthorityName(cancellationToken);

    /// <summary>States the issuer a subject proved under the given settings carries.</summary>
    /// <param name="step">The federating step.</param>
    /// <param name="configuration">The step row's Configuration column; null when the row carries none.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The step's answer.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Task<Result<string>> GetIssuer(
        this IFederatingAuthenticationStep step, string? configuration, CancellationToken cancellationToken = default)
        => step is IConfiguredFederatingAuthenticationStep configured
            ? configured.GetIssuer(configuration, cancellationToken)
            : step.GetIssuer(cancellationToken);

    /// <summary>States every issuer a subject proved by the step can carry.</summary>
    /// <param name="step">The federating step.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>
    /// The step's own list when it implements <see cref="IConfiguredFederatingAuthenticationStep"/>;
    /// otherwise a list of the one issuer <see cref="IFederatingAuthenticationStep.GetIssuer(CancellationToken)"/>
    /// states, or that read's failure.
    /// </returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<IReadOnlyList<string>>> GetIssuers(
        this IFederatingAuthenticationStep step, CancellationToken cancellationToken = default)
    {
        if (step is IConfiguredFederatingAuthenticationStep configured)
            return await configured.GetIssuers(cancellationToken).ConfigureAwait(false);

        var issuer = await step.GetIssuer(cancellationToken).ConfigureAwait(false);
        return !issuer.HasSucceeded(out var issuerValue)
            ? issuer.PassUp<IReadOnlyList<string>>()
            : Result<IReadOnlyList<string>>.Succeeded([issuerValue ?? string.Empty]);
    }
}
