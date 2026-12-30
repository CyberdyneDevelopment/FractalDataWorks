using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.Abstractions.Steps;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Multitenancy.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Principal = Fdw.Services.Authentication.Abstractions.Context.Principal;
using Fdw.Services.Hosts.Abstractions;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// The context a run's work acts in when a person started it (FDW-6137): that person, in the run's tenant, holding what both the person and the run's
/// roles hold, and never more.
/// </summary>
/// <remarks>
/// <para>
/// The person is judged now, not when the run was accepted. Their account must still be one a token may be issued to in the run's tenant
/// (<see cref="IIssuanceEligibility"/>, the check sign-in uses: not deleted, not disabled, not locked out, a member of the tenant), because
/// <see cref="IUserPermissions.Get"/> answers a disabled person with their full grants. Their permissions are then read live, by the rule a token of theirs for that
/// tenant is issued by (<see cref="SessionAuthorization.Held"/>, which adds what a current member of the global tenant holds there), and every permission the
/// run's roles carry (<see cref="IRoleGrants.Get"/>) must be covered by the person's own (<see cref="PermissionCoverage"/>, the rule <c>ActingGrant</c>
/// applies to a session acting with a role). A person who fails any of these is refused, never run as nobody.
/// </para>
/// <para>
/// The context is a <see cref="ClaimsPrincipalAuthenticationContext"/> over the claims an acting credential carries (<c>sub</c>, the tenant,
/// <c>globalTenant</c> for the global tenant, the run's roles and their permissions), so the connection reads the person's own rows
/// (<c>ForUserSessionContext</c>, with <c>security.fn_TenantFilter</c> checking the person's live membership) and every permission check sees the
/// person. No token is minted.
/// </para>
/// </remarks>
internal static class PipelineRunPerson
{
    /// <summary>
    /// Names each service the judge needs that a host which runs pipelines has not registered, one message each (FDW-6528): the account eligibility check, the tenant
    /// provider, the person's permissions and the role grants. Asked of the registrations, not of the services, so it depends on neither what resolves first nor on the order the
    /// domains registered in, and it is read when the host initializes, after every domain has registered.
    /// </summary>
    /// <remarks>
    /// Only a host that runs pipelines is asked, the test the run services use (its PipelineRuns row names its operational store, <see cref="IHostPipelineRuns.HostsAtOnceRuns"/>): the scheduler and the API start runs on the
    /// ETL host and never judge a person here. The per-run <see cref="RunPersonLog{T}.RunPersonCannotBeJudged"/> remains the backstop for a host that skips the check.
    /// </remarks>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="services">The host's services.</param>
    /// <param name="logger">The logger the messages are recorded with.</param>
    /// <returns>One message per service not registered; none for a host that does not run pipelines.</returns>
    public static IEnumerable<Fdw.Messages.IGenericMessage> JudgeServiceGaps<TOwner>(IServiceProvider services, ILogger<TOwner> logger)
    {
        if (services.GetService<IHostPipelineRuns>() is not { HostsAtOnceRuns: true })
            return [];

        var registered = services.GetRequiredService<IServiceProviderIsService>();
        return [.. new[] { typeof(IIssuanceEligibility), typeof(ITenantProvider), typeof(ITenantAccess), typeof(IUserPermissions), typeof(IRoleGrants) }
            .Where(service => !registered.IsService(service))
            .Select(service => RunPersonLog<TOwner>.JudgeServiceNotRegistered(logger, service.Name))];
    }

    /// <summary>Builds the person's context for a run.</summary>
    /// <param name="services">The run's services: the eligibility check, the tenant provider, the person's permissions and the role grants.</param>
    /// <param name="request">The run; it names its person, tenant and roles.</param>
    /// <param name="personId">The person the run acts as.</param>
    /// <param name="tenantId">The run's tenant.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The person's context, or the refusal naming why the person may not act.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<IAuthenticationContext>> Resolve(
        IServiceProvider services, PipelineExecutionRequest request, Guid personId, Guid tenantId, ILogger<PipelineRequestProcessor> logger, CancellationToken cancellationToken)
    {
        var carried = await Judge(services, new RunPersonSubject(request.ExecutionId, request.PipelineName, request.RunRoles), personId, tenantId, logger, cancellationToken).ConfigureAwait(false);
        if (!carried.HasSucceeded(out var carriedValue) || carriedValue is not { } permissions)
            return carried.PassUp<IAuthenticationContext>();

        var tenant = await services.GetRequiredService<ITenantProvider>().Get(tenantId, cancellationToken).ConfigureAwait(false);
        if (tenant.IsCancelled)
        {
            return tenant.PassUp<IAuthenticationContext>();
        }

        if (!tenant.HasSucceeded(out var tenantValue) || tenantValue is not { } read)
        {
            return Failure.Combine([
                Failure.From(RunPersonLog<PipelineRequestProcessor>.RunPersonTenantUnreadable(
                    logger, request.ExecutionId, request.PipelineName, personId, tenantId, tenant.CurrentMessage)),
                tenant.PassUp(),
            ]);
        }

        RunPersonLog<PipelineRequestProcessor>.RunActsAsPerson(logger, request.ExecutionId, request.PipelineName, personId, tenantId, string.Join(", ", request.RunRoles));
        return Result<IAuthenticationContext>.Succeeded(PipelineRunContexts.OfPerson(personId, tenantId, read.IsGlobal, request.RunRoles, permissions));
    }

    /// <summary>
    /// Judges whether a person may still act, now: their account is one a token may be issued to in the tenant, and they hold every permission the run's roles carry (FDW-6137).
    /// The one judgment a run that starts and a schedule's fire (FDW-6144) share, so a person is never judged by two rules.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="services">The services: the eligibility check, the tenant provider, the person's permissions and the role grants.</param>
    /// <param name="subject">What the judgment is for: the run, the pipeline and the roles it acts with, as the refusals name them.</param>
    /// <param name="personId">The person.</param>
    /// <param name="tenantId">The tenant they act in.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The permissions the roles carry, every one of which the person holds; or the refusal naming why the person may not act.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<IReadOnlyCollection<string>>> Judge<TOwner>(
        IServiceProvider services, RunPersonSubject subject, Guid personId, Guid tenantId, ILogger<TOwner> logger, CancellationToken cancellationToken)
    {
        if (services.GetService<IIssuanceEligibility>() is not { } eligibility || services.GetService<ITenantAccess>() is not { } access)
        {
            return Failure.From(RunPersonLog<TOwner>.RunPersonCannotBeJudged(logger, subject.ExecutionId, subject.PipelineName, personId));
        }

        var eligible = await Eligible(eligibility, access, subject, personId, tenantId, logger, cancellationToken).ConfigureAwait(false);
        return !eligible.IsSuccess
            ? eligible.PassUp<IReadOnlyCollection<string>>()
            : await Carried(services, access, subject, personId, tenantId, logger, cancellationToken).ConfigureAwait(false);
    }

    // The sign-in check: the account still exists, is active, is not locked out and is a member of the run's tenant. A deny is a refusal naming its reason
    // (RunPersonIneligible); a check that cannot be read is a refusal of its own (RunPersonEligibilityUnreadable).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result> Eligible<TOwner>(
        IIssuanceEligibility eligibility, ITenantAccess access, RunPersonSubject subject, Guid personId, Guid tenantId, ILogger<TOwner> logger,
        CancellationToken cancellationToken)
    {
        var decision = await eligibility.MayBeIssued(new Principal { Id = personId, TenantId = tenantId }, access, cancellationToken).ConfigureAwait(false);
        if (decision.IsCancelled)
        {
            return decision.WithoutValue();
        }

        if (!decision.HasSucceeded(out var decisionValue) || decisionValue is not { } judged)
        {
            return Failure.Combine([
                Failure.From(RunPersonLog<TOwner>.RunPersonEligibilityUnreadable(
                    logger, subject.ExecutionId, subject.PipelineName, personId, tenantId, decision.CurrentMessage)),
                decision.PassUp(),
            ]);
        }

        return judged.Permitted
            ? Result.Succeeded()
            : Failure.From(RunPersonLog<TOwner>.RunPersonIneligible(logger, subject.ExecutionId, subject.PipelineName, personId, tenantId, judged.Reason));
    }

    // What the person's own session in the tenant would hold now. Read as the system, as the sign-in reads it: the start of a run is judged in the session of whoever starts it, and the row
    // policy of the tenants hides the global tenant from a session in another tenant.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<EffectiveAuthorization>> Held(
        IServiceProvider services, ITenantAccess access, Guid personId, Guid tenantId, CancellationToken cancellationToken)
    {
        using var system = services.GetService<IAuthenticationContextAccessor>() is { } accessor ? new SystemAuthenticationContextScope(accessor) : null;
        return await SessionAuthorization.Held(
            services.GetRequiredService<IUserPermissions>(), services.GetRequiredService<ITenantProvider>(), access, personId, tenantId, organizationId: null, cancellationToken)
            .ConfigureAwait(false);
    }

    // The permissions the run's roles carry, each of which the person must hold now.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<IReadOnlyCollection<string>>> Carried<TOwner>(
        IServiceProvider services, ITenantAccess access, RunPersonSubject subject, Guid personId, Guid tenantId, ILogger<TOwner> logger, CancellationToken cancellationToken)
    {
        var held = await Held(services, access, personId, tenantId, cancellationToken).ConfigureAwait(false);
        if (held.IsCancelled)
        {
            return held.PassUp<IReadOnlyCollection<string>>();
        }

        if (!held.HasSucceeded(out var heldValue) || heldValue is not { } authorization)
        {
            // Why the read's own failure is kept under the refusal (as UpstreamFailure does, FDW-8484): its category says whether the read failed for an outage, which a new try
            // can pass, or refused the person. The run is refused either way.
            var refused = RunPersonLog<TOwner>.RunPersonNotPermitted(logger, subject.ExecutionId, subject.PipelineName, personId, tenantId, held.CurrentMessage);
            return held.IsFailure
                ? held.Caused(refused).PassUp<IReadOnlyCollection<string>>()
                : Failure.From(refused);
        }

        var granted = await services.GetRequiredService<IRoleGrants>().Get(subject.RunRoles, cancellationToken).ConfigureAwait(false);
        if (granted.IsCancelled)
        {
            return granted.PassUp<IReadOnlyCollection<string>>();
        }

        if (!granted.HasSucceeded(out var grantedValue) || grantedValue is not { } carried)
        {
            var notResolved = EtlLog<TOwner>.ExecutionRefusedRunRoles(logger, subject.ExecutionId, subject.PipelineName, granted.CurrentMessage);
            return granted.IsFailure
                ? granted.Caused(notResolved).PassUp<IReadOnlyCollection<string>>()
                : Failure.From(notResolved);
        }

        var personPermissions = authorization.Permissions.ToList();
        var notHeld = carried.Where(permission => !PermissionCoverage.Covers(personPermissions, permission)).Distinct(StringComparer.Ordinal).ToList();
        return notHeld.Count == 0
            ? Result<IReadOnlyCollection<string>>.Succeeded(carried)
            : Failure.From(RunPersonLog<TOwner>.RunPersonRolesNotHeld(
                logger, subject.ExecutionId, subject.PipelineName, personId, string.Join(", ", notHeld)));
    }
}
