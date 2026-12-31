using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Authentication.Abstractions.Steps;

/// <summary>
/// A federating step whose authority is named by the settings each flow gives it.
/// </summary>
/// <remarks>
/// <para>
/// One step serves every flow that names it, and each flow's step row can send the caller to a
/// different authority. Such a step cannot answer <see cref="IFederatingAuthenticationStep.GetAuthorityName(CancellationToken)"/>
/// or <see cref="IFederatingAuthenticationStep.GetIssuer(CancellationToken)"/> honestly once two of its
/// authorities disagree: there is no single answer. A caller that holds the step row asks with the
/// row's Configuration instead, and a caller that wants every issuer the step can prove asks for
/// <see cref="GetIssuers"/>.
/// </para>
/// <para>
/// A separate interface rather than new members on <see cref="IFederatingAuthenticationStep"/>, so a
/// step that hands every caller to one authority implements nothing new.
/// <see cref="FederatingAuthenticationStepExtensions"/> answers the same three reads for any federating
/// step, through these members when the step implements them and through the unnamed reads otherwise.
/// </para>
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IConfiguredFederatingAuthenticationStep : IFederatingAuthenticationStep
{
    /// <summary>Names the authority the step's settings for one flow hand the caller to.</summary>
    /// <param name="configuration">The step row's Configuration column; null when the row carries none.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The authority's name, or a failure with its own coded message when the settings or the authority cannot be read.</returns>
    Task<Result<string>> GetAuthorityName(string? configuration, CancellationToken cancellationToken = default);

    /// <summary>States the issuer a subject proved by the authority the step's settings for one flow name carries.</summary>
    /// <param name="configuration">The step row's Configuration column; null when the row carries none.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The authority's issuer, or a failure with its own coded message when the settings or the authority cannot be read.</returns>
    Task<Result<string>> GetIssuer(string? configuration, CancellationToken cancellationToken = default);

    /// <summary>States every issuer a subject proved by this step can carry, whichever flow runs it.</summary>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The distinct issuers of every authority the step can use, or a failure with its own coded message when none can be read.</returns>
    Task<Result<IReadOnlyList<string>>> GetIssuers(CancellationToken cancellationToken = default);
}
