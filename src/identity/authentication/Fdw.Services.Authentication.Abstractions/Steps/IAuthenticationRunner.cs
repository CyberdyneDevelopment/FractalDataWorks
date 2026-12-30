using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Context;

namespace Fdw.Services.Authentication.Abstractions.Steps;

/// <summary>
/// Runs an authentication flow's steps in order and issues a token if they establish enough to warrant one.
/// </summary>
/// <remarks>
/// What a transport (an HTTP login, an OIDC return, a SQL Server login) holds instead of the runner itself,
/// so none of them depends on the concrete class (FDW-4618 rule 4).
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IAuthenticationRunner
{
    /// <summary>Runs <paramref name="flow"/> from its first step.</summary>
    /// <param name="flow">The flow to run.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The flow's result, or a structured failure.</returns>
    Task<Result<FlowResult>> Run(AuthenticationFlow flow, CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs <paramref name="flow"/> from its first step for a sign-in that states what the token is to be for: its RFC 8707 resources and RFC
    /// 9396 authorization details (FDW-9648). A resource the flow does not mint for is refused with <c>invalid_target</c>, and a detail the
    /// caller is not granted with <c>invalid_authorization_details</c>.
    /// </summary>
    /// <param name="flow">The flow to run.</param>
    /// <param name="request">What the sign-in asks the token to be for; <see cref="AccessRequest.None"/> asks for everything granted.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The flow's result, or a structured failure.</returns>
    Task<Result<FlowResult>> Run(AuthenticationFlow flow, AccessRequest request, CancellationToken cancellationToken = default);

    /// <summary>Resumes a suspended flow by the token handed out when it suspended.</summary>
    /// <param name="resumeToken">The token handed out when the flow suspended.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The flow's result, or a structured failure.</returns>
    Task<Result<FlowResult>> Resume(string resumeToken, CancellationToken cancellationToken = default);
}
