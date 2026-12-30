using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Claims.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Context;
using Fdw.Services.Authentication.Abstractions.Execution;
using Fdw.Services.Authentication.Abstractions.Recheck;
using Fdw.Services.Authentication.Abstractions.Results;
using Fdw.Services.Authentication.Abstractions.Sessions;
using Fdw.Services.Authentication.Abstractions.SignIns;
using Fdw.Services.Authentication.Abstractions.Steps;
using Fdw.Services.Authentication.Authorization;
using Fdw.Services.Authentication.Logging;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.TokenManagers.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Conventions;

namespace Fdw.Services.Authentication.Flow;

/// <summary>
/// Runs a flow's steps in order and issues a token if they establish enough to warrant one.
/// </summary>
/// <remarks>
/// Every guarantee the pipeline makes lives here, because a guarantee spread across the steps is a
/// guarantee only the well-behaved steps keep. A step package is added by configuration, and
/// configuration is not a code review — so a hostile or merely careless step must be unable to
/// elevate, however it behaves.
/// </remarks>
public sealed class AuthenticationRunner : IAuthenticationRunner
{
    private readonly IAcrPolicy _acrPolicy;
    private readonly ITokenIssuer _issuer;
    private readonly ISessionStore _sessions;
    private readonly IAuthenticationExecutionStore _executions;
    private readonly IAuthenticationFlowProvider _flows;
    private readonly ITenantProvider _tenants;
    private readonly ITenantAccess _access;
    private readonly ISignInLog _signIns;
    private readonly IAccessRecheck _recheck;
    private readonly ILogger<AuthenticationRunner> _logger;

    // How a name becomes a step. Defaults to the collection, which is the registry — a delegate
    // rather than an injected service because there is nothing to register: the only reason it is
    // a parameter at all is that the runner's invariants are about what it does with a step's
    // declarations, and proving those needs steps that vary per test.
    private readonly Func<string, IAuthenticationStep?> _step;

    /// <summary>Initializes a new instance of the <see cref="AuthenticationRunner"/> class.</summary>
    /// <param name="acrPolicy">Turns proved methods into an assurance level.</param>
    /// <param name="issuer">Mints the token once the terminal check passes.</param>
    /// <param name="sessions">
    /// Creates the server-side session instead, for a flow that names a Session service (FDW-903).
    /// </param>
    /// <param name="executions">Holds a suspended flow between the redirect and the return.</param>
    /// <param name="flows">
    /// Resolves the flow a suspended execution belongs to by the name it recorded at suspend time, so
    /// a caller resuming one need only hold the resume token — never a flow name it would otherwise
    /// have to carry across the round-trip itself (a query parameter, a route segment, a second
    /// cookie) purely to hand back to this runner.
    /// </param>
    /// <param name="step">
    /// How a name becomes a step. Supplied rather than defaulted: the registration hands over the
    /// collection, which is the registry, and a test hands over steps that vary per case — which is
    /// what proving this runner's invariants requires.
    /// </param>
    /// <param name="tenants">
    /// This request's tenant provider -- Scoped, same as this runner, so holding it here is safe.
    /// Handed down to every step's <see cref="IAuthenticationStep.Execute"/> call.
    /// </param>
    /// <param name="access">This request's tenant access, scoped and handed down to every step the same way.</param>
    /// <param name="signIns">Records that a person signed in, once, where every flow ends (FDW-2729).</param>
    /// <param name="recheck">
    /// Compares what was issued with the endings of the user's sign-ins from the moment the access was read, before it is given out
    /// (FDW-8503).
    /// </param>
    /// <param name="logger">The logger.</param>
    public AuthenticationRunner(
        IAcrPolicy acrPolicy,
        ITokenIssuer issuer,
        ISessionStore sessions,
        IAuthenticationExecutionStore executions,
        IAuthenticationFlowProvider flows,
        Func<string, IAuthenticationStep?> step,
        ITenantProvider tenants,
        ITenantAccess access,
        ISignInLog signIns,
        IAccessRecheck recheck,
        ILogger<AuthenticationRunner>? logger = null)
    {
        _acrPolicy = acrPolicy;
        _issuer = issuer;
        _sessions = sessions;
        _executions = executions;
        _flows = flows;
        _step = step;
        _tenants = tenants;
        _access = access;
        _signIns = signIns;
        _recheck = recheck;
        _logger = logger ?? NullLogger<AuthenticationRunner>.Instance;
    }

    /// <summary>Runs <paramref name="flow"/> from its first step.</summary>
    /// <param name="flow">The flow to run.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<FlowResult>> Run(
        AuthenticationFlow flow, CancellationToken cancellationToken = default)
        => Run(flow, AccessRequest.None, cancellationToken);

    /// <summary>Runs <paramref name="flow"/> from its first step for a sign-in that states what the token is to be for (FDW-9648).</summary>
    /// <param name="flow">The flow to run.</param>
    /// <param name="request">The RFC 8707 resources and RFC 9396 authorization details asked for.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <remarks>
    /// The request is checked at the terminal check, against what the steps established, and not before: what the caller is granted is
    /// only known once the steps ran. It rides on the context, so a flow suspended on a redirect still answers it when it resumes.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<FlowResult>> Run(
        AuthenticationFlow flow, AccessRequest request, CancellationToken cancellationToken = default)
        => flow is null
            ? Task.FromResult<Result<FlowResult>>(Failure.From(RunnerLog<AuthenticationRunner>.FlowMissing(_logger)))
            : Execute(flow, new AuthenticationContext { Requested = request }, 0, cancellationToken);

    /// <summary>Resumes a suspended flow.</summary>
    /// <param name="resumeToken">The token handed out when it suspended.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <remarks>
    /// The flow itself is resolved from what the execution recorded at suspend time, not supplied by
    /// the caller — a caller resuming an execution needs only the resume token. Requiring the flow
    /// too would mean every caller resuming any flow has to carry its name across whatever round-trip
    /// separates the challenge from the return, which for a provider-driven redirect is a value with
    /// nowhere neutral to ride: not the query string (reserved for the provider's own code/state) and
    /// not the URL (the route is fixed once and shared by every flow of that shape).
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<FlowResult>> Resume(
        string resumeToken, CancellationToken cancellationToken = default)
    {
        var consumed = await _executions.TryConsume(resumeToken, cancellationToken).ConfigureAwait(false);
        if (!consumed.HasSucceeded(out var record))
            return consumed.PassUp<FlowResult>();

        var flow = await _flows.Get(record!.FlowName, cancellationToken).ConfigureAwait(false);
        if (flow.IsCancelled)
            return flow.PassUp<FlowResult>();

        if (!flow.HasSucceeded(out var resumed))
            return flow.Caused(RunnerLog<AuthenticationRunner>.ResumedFlowNotFound(_logger, record.Id, record.FlowName)).PassUp<FlowResult>();

        RunnerLog<AuthenticationRunner>.FlowResuming(_logger, resumed!.Name, record.Id, record.CurrentStepIndex);

        return await Execute(resumed, record.Context, record.CurrentStepIndex, cancellationToken)
            .ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<FlowResult>> Execute(
        AuthenticationFlow flow, AuthenticationContext context, int startAt, CancellationToken cancellationToken)
    {
        if (startAt == 0)
            RunnerLog<AuthenticationRunner>.FlowStarting(_logger, flow.Name, flow.Steps.Count);

        for (var i = startAt; i < flow.Steps.Count; i++)
        {
            // The collection is the registry: an option joined it by declaring itself, and ByName
            // is how every other domain selects one. A name nothing answers to is a flow naming a
            // step whose package is not referenced.
            // The collection answers by name and what it returns IS the step. A flow that reached
            // here was validated when configuration loaded, so a miss now means the collection
            // changed under a cached flow rather than a mis-typed row.
            var entry = flow.Steps[i];
            if (_step(entry.Name) is not { } step)
                return Failure.From(RunnerLog<AuthenticationRunner>.StepNotAvailable(_logger, entry.Name));
            RunnerLog<AuthenticationRunner>.StepExecuting(_logger, flow.Name, entry.Name, i);

            // I3 — enforced here and not only when the configuration loaded, because a step that
            // returned NotApplicable contributed nothing however valid the declared order was.
            if (!context.Satisfies(step.Requires))
                return Failure.From(RunnerLog<AuthenticationRunner>.RequirementMissing(
                    _logger, flow.Name, entry.Name,
                    string.Join(", ", step.Requires.Where(r => !context.Has(r)))));

            // Taken before the step runs: whatever it reads is no older than this (FDW-8503).
            var startedAt = DateTimeOffset.UtcNow;

            // A configured step reads this flow's settings for it, handed over per run: the step is one
            // instance serving every flow that names it, so the settings cannot live on the step.
            // A step that reports no outcome at all is an unknown outcome, the same as one the switch does not name; a failure or cancel passes up.
            var outcome = (step is IConfiguredAuthenticationStep configured
                ? await configured.Execute(context, entry.Configuration, _tenants, _access, cancellationToken).ConfigureAwait(false)
                : await step.Execute(context, _tenants, _access, cancellationToken).ConfigureAwait(false))
                .WhenAbsent(() => Failure.From(RunnerLog<AuthenticationRunner>.UnknownOutcome(_logger, entry.Name)));

            if (!outcome.HasSucceeded(out var outcomeValue))
                return outcome.PassUp<FlowResult>();

            ContextContribution? contributed = null;

            switch (outcomeValue)
            {
                case StepOutcome.Contributed c:
                    contributed = c.Contribution;
                    context = Merge(context, contributed, step, entry.Name);
                    if (context.AccessReadAt is null && CarriesAccess(contributed, step))
                        context = context with { AccessReadAt = startedAt };
                    RunnerLog<AuthenticationRunner>.StepContributed(_logger, entry.Name,
                        string.Join(", ", contributed.Present()));
                    break;

                case StepOutcome.Challenge challenge:
                    return await Suspend(flow, context, i, cancellationToken)
                        .ContinueWith(t => t.Result.HasSucceeded(out var token)
                            ? Result<FlowResult>.Succeeded(new FlowResult.Suspended(challenge.RedirectTo, token!))
                            : t.Result.PassUp<FlowResult>(),
                            cancellationToken, TaskContinuationOptions.ExecuteSynchronously,
                            TaskScheduler.Current).ConfigureAwait(false);

                case StepOutcome.Pending pending:
                    return await Suspend(flow, context, i, cancellationToken)
                        .ContinueWith(t => t.Result.HasSucceeded(out var token)
                            ? Result<FlowResult>.Succeeded(new FlowResult.Waiting(pending.PollAfter, token!))
                            : t.Result.PassUp<FlowResult>(),
                            cancellationToken, TaskContinuationOptions.ExecuteSynchronously,
                            TaskScheduler.Current).ConfigureAwait(false);

                case StepOutcome.NotApplicable notApplicable:
                    RunnerLog<AuthenticationRunner>.StepNotApplicable(_logger, entry.Name, notApplicable.Reason);
                    continue;

                default:
                    return Failure.From(RunnerLog<AuthenticationRunner>.UnknownOutcome(_logger, entry.Name));
            }

            // I2 — the intersection, and only once the step has actually succeeded. A step that
            // reports a method it never declared records nothing: the declaration is the ceiling.
            foreach (var method in Recordable(step, contributed))
            {
                context = context with { AchievedMethods = [.. context.AchievedMethods, method] };
                RunnerLog<AuthenticationRunner>.MethodRecorded(_logger, entry.Name, method);
            }
        }

        context = context with { AchievedAcr = _acrPolicy.Evaluate(context.AchievedMethods) };
        RunnerLog<AuthenticationRunner>.AssuranceEvaluated(_logger,
            string.Join(", ", context.AchievedMethods), context.AchievedAcr ?? LogPlaceholders.NoLevel);

        return await Terminal(flow, context, cancellationToken).ConfigureAwait(false);
    }

    // I2 — what the step observed, kept only where it also declared it may assert it. A step
    // declaring nothing proves nothing; a step declaring methods and observing none is taken to
    // have proved what it declared, which is the ordinary case for a step doing its own checking.
    //
    // The ceiling is what the step declares plus what this execution's contribution says its authority permits (FDW-4697): the second is carried with the result because the step is
    // shared by every login and keeps nothing per login.
    private static IEnumerable<string> Recordable(IAuthenticationStep step, ContextContribution? contribution)
    {
        var ceiling = contribution is null
            ? step.AuthenticationMethods
            : [.. step.AuthenticationMethods.Union(contribution.AssertableMethods, StringComparer.Ordinal)];

        return ceiling.Count == 0
            ? []
            : contribution is null or { ObservedMethods.Count: 0 }
                ? ceiling
                : contribution.ObservedMethods.Where(ceiling.Contains);
    }

    // I1 — a step's output is filtered to what it declared. Anything else is discarded and
    // reported: a declaration nothing checks is a comment, and silence would make this a latent
    // bug rather than an alarm.
    private AuthenticationContext Merge(
        AuthenticationContext context, ContextContribution contribution, IAuthenticationStep step, string stepName)
    {
        foreach (var element in contribution.Present().Where(e => !step.Contributes.Contains(e)))
            RunnerLog<AuthenticationRunner>.UndeclaredContribution(_logger, stepName, element.Name);

        var declared = step.Contributes;

        return context with
        {
            Subject = declared.Contains(ContextElements.Subject) && contribution.Subject is not null
                ? contribution.Subject : context.Subject,
            Principal = declared.Contains(ContextElements.Principal) && contribution.Principal is not null
                ? contribution.Principal : context.Principal,
            Claims = declared.Contains(ContextElements.Claims) && contribution.Claims.Count > 0
                ? context.Claims.Add(contribution.Claims) : context.Claims,
            ClaimsValidUntil = declared.Contains(ContextElements.Claims)
                ? Earliest(context.ClaimsValidUntil, contribution.ClaimsValidUntil) : context.ClaimsValidUntil,
            Decision = Decide(context.Decision, declared.Contains(ContextElements.Decision) ? contribution.Decision : null, stepName),
        };
    }

    // Whether the part of a contribution the step may make puts the user's access into the context: who the user is here, what was
    // decided about the user, or a claim of this platform. What an external provider asserts is not this platform's access, so its round
    // trip, which may take minutes, comes before the moment the access is read from.
    private static bool CarriesAccess(ContextContribution contribution, IAuthenticationStep step)
        => (step.Contributes.Contains(ContextElements.Principal) && contribution.Principal is not null)
            || (step.Contributes.Contains(ContextElements.Decision) && contribution.Decision is not null)
            || (step.Contributes.Contains(ContextElements.Claims) && contribution.Claims.Any(StatedByThePlatform));

    private static bool StatedByThePlatform(Claim claim)
        => claim.Source == ClaimSources.Local || claim.Source == ClaimSources.Derived;

    // I7 — a refusal stands. A step that says no has decided the flow; a later step saying yes would
    // be a later step overruling it, which is elevation by position in the list. So an earlier
    // refusal is kept and the later decision is discarded and reported, whatever it says.
    private Decision? Decide(Decision? current, Decision? contributed, string stepName)
    {
        if (contributed is null)
            return current;

        if (current is { Permitted: false })
        {
            RunnerLog<AuthenticationRunner>.RefusalStands(_logger, stepName, current.Reason);
            return current;
        }

        return contributed;
    }

    // The earlier of two ends; an absent end (null) is no end, so it never wins over a present one.
    private static DateTimeOffset? Earliest(DateTimeOffset? current, DateTimeOffset? contributed)
        => current is null || (contributed is not null && contributed < current) ? contributed : current;

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<string>> Suspend(
        AuthenticationFlow flow, AuthenticationContext context, int stepIndex, CancellationToken cancellationToken)
    {
        RunnerLog<AuthenticationRunner>.FlowSuspended(_logger, flow.Name, flow.Steps[stepIndex].Name);

        return await _executions.Suspend(
            new ExecutionRecord
            {
                Id = Guid.NewGuid(),
                FlowName = flow.Name,
                Context = context,
                CurrentStepIndex = stepIndex,
                ExpiresAt = DateTimeOffset.UtcNow.Add(flow.ExecutionLifetime),
            },
            cancellationToken).ConfigureAwait(false);
    }

    // What the flow's product is, is the flow's own configuration (FDW-903): the same assertion is either minted into a bearer token or stored as
    // a server-side session the browser reaches by a random id. Both pass the same terminal check, so neither is a weaker way in.
    //
    // I8 — and what was issued is not given out when the user's sign-ins were ended since the access it carries was read: that ending does not
    // reach a credential issued after it (FDW-8503). The credential is dropped here, never returned, so nothing holds it. After the issue and not
    // before: an ending recorded before this question is asked is answered by it, whenever it landed.
    //
    // Past the terminal check the caller has been accepted, so a failure to issue, or to ask, is this host's fault, never a refusal. It is chained
    // under its own code so a route can tell the two apart and not answer a correct sign-in as a rejected one (FDW-918). A sign-in overtaken by
    // an ending keeps its own code, which says to sign in again.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IssuedToken>> IssueAndConfirm(
        AuthenticationFlow flow, IssuanceRequest assertion, DateTimeOffset? accessReadAt, CancellationToken cancellationToken)
    {
        var issued = flow.SessionServiceName is { } sessionService
            ? await _sessions.Create(sessionService, flow.Name, assertion, cancellationToken).ConfigureAwait(false)
            : await _issuer.Issue(assertion, cancellationToken).ConfigureAwait(false);
        if (!issued.IsSuccess)
        {
            RunnerLog<AuthenticationRunner>.IssuanceFailed(_logger, flow.Name, flow.SessionServiceName is null ? "token" : "session");
            return issued.Chain(AuthenticationResultCodes.ByName("IssuanceFailed"), _logger).PassUp<IssuedToken>();
        }

        var current = await _recheck.Confirm(assertion.PrincipalId, accessReadAt, cancellationToken).ConfigureAwait(false);
        if (current.IsSuccess)
            return issued;

        return current.CodeChain.Contains(AuthenticationResultCodes.ByName("SignInOvertaken"))
            ? current.PassUp<IssuedToken>()
            : current.Chain(AuthenticationResultCodes.ByName("IssuanceFailed"), _logger).PassUp<IssuedToken>();
    }

    // I4 — the terminal check. Not a step, so a flow cannot be configured to omit it.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<FlowResult>> Terminal(
        AuthenticationFlow flow, AuthenticationContext context, CancellationToken cancellationToken)
    {
        if (context.Subject is null)
            return Failure.From(RunnerLog<AuthenticationRunner>.NoSubject(_logger, flow.Name));

        if (context.Principal is null)
            return Failure.From(RunnerLog<AuthenticationRunner>.NoPrincipal(_logger, flow.Name));

        if (context.Decision is not { Permitted: true })
            return Failure.From(RunnerLog<AuthenticationRunner>.NotPermitted(
                _logger, flow.Name, context.Decision?.Reason ?? LogPlaceholders.NoDecision));

        // A level nobody declared is a misconfigured flow, and says so; only a real shortfall reads as one.
        var meets = _acrPolicy.Meets(context.AchievedAcr, flow.MinimumAcr);
        if (!meets.HasSucceeded(out var meetsValue))
            return meets.PassUp<FlowResult>();

        if (!meetsValue)
            return Failure.From(RunnerLog<AuthenticationRunner>.InsufficientAssurance(
                _logger, flow.Name, context.AchievedAcr ?? LogPlaceholders.NoLevel, flow.MinimumAcr ?? LogPlaceholders.NoLevel));

        var assertion = Assertion(flow, context);
        if (!assertion.HasSucceeded(out var assertionValue))
            return assertion.PassUp<FlowResult>();

        RunnerLog<AuthenticationRunner>.TerminalPassed(_logger, flow.Name, assertionValue!.Audience);

        var issued = await IssueAndConfirm(flow, assertionValue, context.AccessReadAt, cancellationToken).ConfigureAwait(false);
        if (!issued.HasSucceeded(out var issuedValue))
            return issued.PassUp<FlowResult>();

        // The one place every sign-in passes: past the terminal check and issued, so a refused or suspended flow, or one that
        // failed to issue, is not recorded. The sign-in is queued with who was calling, read now from the request in hand, and written after the flow returns
        // (FDW-9639); a row that cannot be written is logged by the log and does not undo a sign-in that was correct (FDW-2729).
        await _signIns.Record(
            new SignInEntry(context.Principal.Id, flow.SessionServiceName, flow.Name, DateTimeOffset.UtcNow, _signIns.Caller()), cancellationToken).ConfigureAwait(false);

        RunnerLog<AuthenticationRunner>.FlowCompleted(_logger, flow.Name,
            string.Join(", ", context.AchievedMethods), context.AchievedAcr ?? LogPlaceholders.NoLevel);

        return Result<FlowResult>.Succeeded(new FlowResult.Completed(issuedValue!));
    }

    // What the token asserts, built from a context that passed the terminal check, with what the sign-in asked for answered (FDW-9648).
    [ReturnsResultCodes(90002, 91010)]
    [ReturnsResultCodeRange(21300, 21306)]
    private Result<IssuanceRequest> Assertion(AuthenticationFlow flow, AuthenticationContext context)
    {
        var audience = Audience(flow, context.Requested);
        if (!audience.HasSucceeded(out var audienceValue))
            return audience.PassUp<IssuanceRequest>();

        var details = Details(flow, context);
        if (!details.HasSucceeded(out var detailValues))
            return details.PassUp<IssuanceRequest>();

        return Result<IssuanceRequest>.Succeeded(new IssuanceRequest
        {
            PrincipalId = context.Principal!.Id,
            TenantId = context.Principal.TenantId,
            Audience = audienceValue!,
            Scopes = [],
            AuthenticationMethods = context.AchievedMethods,
            Acr = context.AchievedAcr,
            ValidUntil = context.ClaimsValidUntil,
            AuthorizationDetails = AuthorizationDetailClaims.Values(detailValues!),

            // I6 — an external claim is advisory. A provider naming a role does not grant one,
            // so only what this platform states or derived itself reaches the token.
            //
            // Every value of a repeated type is carried, not the first: permissions and roles
            // arrive as many claims of one type, and keeping one would mint a token that
            // verifies and then refuses everything its holder is actually entitled to.
            //
            // The authorization details are not among them: they were answered above and travel
            // as the one JSON array the RFC states.
            Claims = context.Claims.Claims
                .Where(c => StatedByThePlatform(c) && !IsAuthorizationDetail(c))
                .GroupBy(c => c.Type, StringComparer.Ordinal)
                .ToDictionary(
                    g => g.Key,
                    g => (IReadOnlyList<string>)[.. g.Select(c => c.Value)],
                    StringComparer.Ordinal),
        });
    }

    // RFC 8707: a resource narrows the token's aud to itself, and must be an audience the flow mints for. A flow mints for one audience, so
    // a resource that is not it, or two different resources, are refused with invalid_target; never answered with the flow's own audience.
    [ReturnsResultCodes(21306)]
    private Result<string> Audience(AuthenticationFlow flow, AccessRequest request)
    {
        foreach (var resource in request.Resources)
        {
            if (!string.Equals(resource, flow.Audience, StringComparison.Ordinal))
                return Failure.From(AuthorizationDetailsLog<AuthenticationRunner>.TargetNotMinted(_logger, resource, flow.Name, flow.Audience));
        }

        return Result<string>.Succeeded(flow.Audience);
    }

    // RFC 9396: what the caller is granted is what this platform's steps contributed as authorization_details, and the token carries it
    // all when nothing was asked, or the asked-for details each covered by it. A granted detail that cannot be read is a step breaking its
    // contract, this host's fault, and never a refusal of the caller.
    [ReturnsResultCodes(90002, 91010)]
    [ReturnsResultCodeRange(21300, 21305)]
    private Result<IReadOnlyList<AuthorizationDetail>> Details(AuthenticationFlow flow, AuthenticationContext context)
    {
        var granted = AuthorizationDetailClaims.Read(
            context.Claims.Values(ClaimDefinitions.authorization_details.Name, ClaimSources.Local, ClaimSources.Derived), _logger);
        if (granted.IsCancelled)
            return granted.PassUp<IReadOnlyList<AuthorizationDetail>>();

        if (!granted.HasSucceeded(out var grantedValue))
        {
            RunnerLog<AuthenticationRunner>.GrantedDetailsUnreadable(_logger, flow.Name, granted.CurrentMessage ?? string.Empty);
            return granted.Chain(AuthenticationResultCodes.ByName("AuthorizationDetailsUnreadable"), _logger).PassUp<IReadOnlyList<AuthorizationDetail>>();
        }

        return AuthorizationDetailsGrant.Narrow(grantedValue!, context.Requested.AuthorizationDetails, _logger);
    }

    private static bool IsAuthorizationDetail(Claim claim)
        => string.Equals(claim.Type, ClaimDefinitions.authorization_details.Name, StringComparison.Ordinal);
}
