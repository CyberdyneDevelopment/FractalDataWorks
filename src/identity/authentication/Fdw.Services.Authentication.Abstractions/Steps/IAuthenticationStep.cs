using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Context;
using Fdw.Services.Multitenancy.Abstractions;

namespace Fdw.Services.Authentication.Abstractions.Steps;

/// <summary>
/// One thing that happens on the way to a token.
/// </summary>
/// <remarks>
/// The set of steps is open — a package declares one and a flow names it. What is closed is what a
/// step may contribute, because that vocabulary is what the chain is made of rather than a guess at
/// what anyone might want to do.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IAuthenticationStep
{
    /// <summary>Gets the name a flow selects this step by.</summary>
    /// <remarks>
    /// The step names itself, so a flow row and the step it selects agree without a registry
    /// between them holding the mapping. Two steps claiming one name is a conflict a host must
    /// resolve rather than something order decides.
    /// </remarks>
    string Name { get; }

    /// <summary>Gets what must already be established for this step to run.</summary>
    /// <remarks>
    /// Checked when a flow's configuration loads, so a misordered flow fails at startup with the
    /// missing element named — and again before each execution, because a step that returned
    /// NotApplicable contributed nothing however valid the order was.
    /// </remarks>
    IReadOnlyList<IContextElement> Requires { get; }

    /// <summary>Gets what this step may produce.</summary>
    /// <remarks>
    /// Enforced, not documented. The runner discards anything outside this declaration and reports
    /// it — a declaration nothing checks is a comment.
    /// </remarks>
    IReadOnlyList<IContextElement> Contributes { get; }

    /// <summary>
    /// Gets the RFC 8176 methods this step may assert, or empty if it proves nothing.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A ceiling, not a claim. The runner records the intersection of this set with whatever the
    /// step reports having observed, so a step can report fewer methods than it declares but never
    /// more. What it declares is configuration, which is reviewable; what it reports is discovered
    /// at execution time, which is not.
    /// </para>
    /// <para>
    /// This is why a federating step can pass through the provider's own <c>amr</c> without being
    /// able to inflate it. A provider is the only authority on how someone proved themselves to that
    /// provider — but it is not an authority on what this platform is willing to count.
    /// </para>
    /// </remarks>
    IReadOnlyList<string> AuthenticationMethods { get; }

    /// <summary>Runs the step.</summary>
    /// <param name="context">What the flow has established so far.</param>
    /// <param name="tenants">
    /// This request's tenant provider. <see cref="ITenantProvider"/> is Scoped and the runner that
    /// calls this is the one place in the chain genuinely Scoped itself -- a step is a singleton for
    /// the process's life, so it must use this parameter rather than resolve or cache one of its own.
    /// </param>
    /// <param name="access">This request's tenant access, scoped for the same reason as <paramref name="tenants"/>: whether a person may act in a tenant.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    Task<Result<StepOutcome>> Execute(
        AuthenticationContext context, ITenantProvider tenants, ITenantAccess access, CancellationToken cancellationToken = default);
}
