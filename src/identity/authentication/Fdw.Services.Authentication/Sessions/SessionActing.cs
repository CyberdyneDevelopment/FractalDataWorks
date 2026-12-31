using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Claims.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Recheck;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.Abstractions.Sessions;
using Fdw.Services.Authentication.Logging;
using Fdw.Services.Authorization;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.TokenManagers.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Conventions;

namespace Fdw.Services.Authentication.Sessions;

/// <summary>Starts the session a person acts with a role in (FDW-2282).</summary>
/// <remarks>
/// The narrowing is <see cref="ActingGrant"/>, which asks "does the caller hold what the role carries" through the one coverage rule every
/// request is judged by. It is not the grant rule, which asks whether the caller may give the role away and also demands the delegate right.
/// What the session holds is read from its own <c>perm</c> claims, before any role is expanded, so the expansion's own system context
/// cannot widen the answer.
/// </remarks>
public sealed class SessionActing : ISessionActing
{
    private readonly ISessionStore _sessions;
    private readonly ISessionCookieDelivery _cookies;
    private readonly IRoleConfigurationProvider _roles;
    private readonly IRoleGrants _grants;
    private readonly ISystemRoleConfiguration _systemRoles;
    private readonly IAccessRecheck _recheck;
    private readonly ILogger<SessionActing> _logger;

    /// <summary>Initializes a new instance of the <see cref="SessionActing"/> class.</summary>
    /// <param name="sessions">The session store.</param>
    /// <param name="cookies">Points the response's cookie at the new session.</param>
    /// <param name="roles">Reads the role catalogue.</param>
    /// <param name="grants">Expands a role to the permissions it carries.</param>
    /// <param name="systemRoles">Tells whether the caller administers the platform.</param>
    /// <param name="recheck">
    /// Compares a started session with the endings of the user's sign-ins since the session it came from began (FDW-8503).
    /// </param>
    /// <param name="logger">The logger.</param>
    public SessionActing(
        ISessionStore sessions,
        ISessionCookieDelivery cookies,
        IRoleConfigurationProvider roles,
        IRoleGrants grants,
        ISystemRoleConfiguration systemRoles,
        IAccessRecheck recheck,
        ILogger<SessionActing>? logger = null)
    {
        _sessions = sessions;
        _cookies = cookies;
        _roles = roles;
        _grants = grants;
        _systemRoles = systemRoles;
        _recheck = recheck;
        _logger = logger ?? NullLogger<SessionActing>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Act(HttpContext context, string roleName, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(roleName))
            return Failure.From(SessionLog<SessionActing>.ActingRoleNameRequired(_logger));

        if (SessionPrincipal.Identity(context.User) is not { } identity)
            return Failure.From(SessionLog<SessionActing>.NotASessionRequest(_logger, context.Request.Path, "act with a role in"));

        var current = SessionPrincipal.Assertion(identity, DateTimeOffset.MaxValue, _logger);
        if (!current.HasSucceeded(out var currentValue) || currentValue is null)
            return current.PassUp();

        // A failed read is passed up with its own code; only a role that is not there answers ActingRoleUnknown (FDW-8952).
        var read = (await _roles.Get(roleName, cancellationToken).ConfigureAwait(false)).WhenAbsent(
            () => Failure.From(SessionLog<SessionActing>.ActingRoleUnknown(_logger, roleName)));
        if (!read.HasSucceeded(out var roleValue))
            return read.PassUp();

        var role = roleValue!;

        // Why the caller is told the role does not exist: a role of another company would otherwise be told apart from an unknown one,
        // and a name could be probed for. The log line keeps both companies for the operator.
        if (role.IsTenantScoped && role.TenantId != currentValue.TenantId)
        {
            SessionLog<SessionActing>.ActingRoleOtherTenant(
                _logger, roleName, role.TenantId?.ToString() ?? LogPlaceholders.None, currentValue.TenantId.ToString());
            return Failure.From(SessionLog<SessionActing>.ActingRoleUnknown(_logger, roleName));
        }

        var carried = await _grants.Get([role.Name], cancellationToken).ConfigureAwait(false);
        if (!carried.HasSucceeded(out var carriedValue))
            return carried.PassUp();

        IReadOnlyList<string> refused = _systemRoles.IsPlatformAdmin(context.User)
            ? []
            : ActingGrant.NotCovered(identity.FindAll(ClaimDefinitions.perm.Name).Select(claim => claim.Value), carriedValue!);
        if (refused.Count > 0)
            return Failure.From(SessionLog<SessionActing>.ActingRightsNotHeld(_logger, role.Name, string.Join(", ", refused)));

        var narrowed = currentValue with
        {
            Claims = new Dictionary<string, IReadOnlyList<string>>(currentValue.Claims, StringComparer.Ordinal)
            {
                [ClaimDefinitions.roles.Name] = [role.Name],
                [ClaimDefinitions.perm.Name] = [.. carriedValue!],
                [ClaimDefinitions.actor.Name] = [currentValue.PrincipalId.ToString()],
                [ClaimDefinitions.actingRole.Name] = [role.Name],
            },
        };

        var parentId = Guid.Parse(identity.FindFirst(ClaimDefinitions.sid.Name)!.Value);
        var started = await StartFrom(identity, parentId, narrowed, cancellationToken).ConfigureAwait(false);
        if (!started.HasSucceeded(out var startedValue))
            return started.PassUp();

        // The cookie moves only once the session above exists and the one below sleeps: a failure to set it leaves the person
        // holding a cookie for a sleeping session, which the next request answers by sending them to sign in again, never by widening.
        var delivered = await _cookies.Set(context, startedValue!, cancellationToken).ConfigureAwait(false);
        if (!delivered.IsSuccess)
            return delivered;

        SessionLog<SessionActing>.ActingStarted(_logger, currentValue.PrincipalId, role.Name, parentId);
        return Result.Succeeded();
    }

    // The acting session carries what the session it comes from carries, so it is not handed to the caller when the user's sign-ins were
    // ended since that session began: the new one would be later than the ending, which would not reach it (FDW-8503). Its id is dropped
    // here, so nothing holds it, and the session it came from is refused by the ending itself.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IssuedToken>> StartFrom(
        ClaimsIdentity parent, Guid parentId, IssuanceRequest narrowed, CancellationToken cancellationToken)
    {
        var began = SessionPrincipal.Started(parent, _logger);
        if (!began.HasSucceeded(out var beganValue))
            return began.PassUp<IssuedToken>();

        var started = await _sessions.Act(parentId, narrowed, cancellationToken).ConfigureAwait(false);
        if (!started.HasSucceeded(out _))
            return started;

        var current = await _recheck.Confirm(narrowed.PrincipalId, beganValue, cancellationToken).ConfigureAwait(false);
        return !current.IsSuccess
            ? current.PassUp<IssuedToken>()
            : started;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Return(HttpContext context, int step, CancellationToken cancellationToken = default)
    {
        if (SessionPrincipal.Identity(context.User) is not { } identity)
            return Failure.From(SessionLog<SessionActing>.NotASessionRequest(_logger, context.Request.Path, "return from acting in"));

        var woken = await _sessions.Return(Guid.Parse(identity.FindFirst(ClaimDefinitions.sid.Name)!.Value), step, cancellationToken).ConfigureAwait(false);
        if (!woken.HasSucceeded(out var wokenValue))
            return woken.PassUp();

        // The cookie moves once the sessions above are ended and the step is awake. The new id replaces the old, whose hash no longer matches.
        return await _cookies.Set(context, wokenValue!, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<ActingStep>>> Steps(HttpContext context, CancellationToken cancellationToken = default)
    {
        return SessionPrincipal.Identity(context.User) is { } identity
            ? await _sessions.Chain(Guid.Parse(identity.FindFirst(ClaimDefinitions.sid.Name)!.Value), cancellationToken).ConfigureAwait(false)
            : Failure.From(SessionLog<SessionActing>.NotASessionRequest(_logger, context.Request.Path, "list the steps of"));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<string>>> Roles(HttpContext context, CancellationToken cancellationToken = default)
    {
        if (SessionPrincipal.Identity(context.User) is not { } identity)
            return Failure.From(SessionLog<SessionActing>.NotASessionRequest(_logger, context.Request.Path, "list the roles to act with in"));

        var current = SessionPrincipal.Assertion(identity, DateTimeOffset.MaxValue, _logger);
        if (!current.HasSucceeded(out var currentValue) || currentValue is null)
            return current.PassUp<IReadOnlyList<string>>();

        var all = await _roles.Get(ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (!all.HasSucceeded(out var allValue) || allValue is null)
            return all.PassUp<IReadOnlyList<string>>();

        var held = identity.FindAll(ClaimDefinitions.perm.Name).Select(claim => claim.Value).ToList();
        var administers = _systemRoles.IsPlatformAdmin(context.User);
        var offered = new List<string>();
        foreach (var role in allValue.Where(role => !role.IsTenantScoped || role.TenantId == currentValue.TenantId))
        {
            var carried = await _grants.Get([role.Name], cancellationToken).ConfigureAwait(false);
            if (!carried.HasSucceeded(out var carriedValue))
                return carried.PassUp<IReadOnlyList<string>>();

            if (administers || ActingGrant.NotCovered(held, carriedValue!).Count == 0)
                offered.Add(role.Name);
        }

        return Result<IReadOnlyList<string>>.Succeeded(offered);
    }
}
