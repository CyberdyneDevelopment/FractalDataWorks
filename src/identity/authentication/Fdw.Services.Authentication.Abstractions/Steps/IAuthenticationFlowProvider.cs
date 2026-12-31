using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Authentication.Abstractions.Steps;

/// <summary>
/// Supplies the flows this host serves.
/// </summary>
/// <remarks>
/// Flows are <c>ServerConfiguration</c>: which providers a host accepts is that host's business, so
/// two hosts in one tenant legitimately differ. A binding between a provider subject and a user is
/// the opposite — a fact about the tenant — and lives elsewhere.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IAuthenticationFlowProvider
{
    /// <summary>Returns the flow named <paramref name="flowName"/>.</summary>
    /// <param name="flowName">What the caller selected.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <remarks>
    /// Fails when no such flow is configured, which is what makes an unknown selection a clear
    /// refusal rather than a login that silently does nothing.
    /// </remarks>
    Task<Result<AuthenticationFlow>> Get(
        string flowName, CancellationToken cancellationToken = default);

    /// <summary>Returns every flow that loaded and validated.</summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <remarks>
    /// The flows a caller could actually select, which is why a flow that failed validation is
    /// absent rather than present-and-flagged: offering one back would move the same failure to
    /// whatever the caller tried next. Asking for that flow by name still says why it is broken -
    /// this answers what is on offer, not what exists.
    /// </remarks>
    Task<Result<IReadOnlyList<AuthenticationFlow>>> Get(
        CancellationToken cancellationToken = default);

    /// <summary>Loads every configured flow and validates each one.</summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <remarks>
    /// Run at startup. A flow ordering a step before its requirement, or naming a step whose package
    /// was removed, is caught here — naming the flow and what is missing — rather than at a login.
    /// Each flow is judged on its own: one flow failing this check never stops another, valid flow
    /// from loading. This only fails outright when the configuration itself can't be read at all.
    /// </remarks>
    Task<Result> LoadAndValidate(CancellationToken cancellationToken = default);
}
