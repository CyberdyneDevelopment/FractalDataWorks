using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.Abstractions.Context;
using Fdw.Services.Authentication.Abstractions.Steps;
using Fdw.Services.Authentication.Logging;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Users;
using Fdw.Services.Users.Commands;
using Fdw.Services.Users.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Authentication.Steps;

/// <summary>
/// Decides whether a principal may hold a token, from the state of their account.
/// </summary>
/// <remarks>
/// Answers the login-time question only. Whether they may then perform some action on some object
/// is asked per request against a live decision point, thousands of times, and is never settled here.
/// </remarks>
public sealed class UserAccountEligibility : IIssuanceEligibility
{
    private readonly IUserConfigurationProvider _users;
    private readonly IAuthenticationContextAccessor _authContextAccessor;
    private readonly ILogger<UserAccountEligibility> _logger;

    /// <summary>Initializes a new instance of the <see cref="UserAccountEligibility"/> class.</summary>
    /// <param name="users">Reads user records.</param>
    /// <param name="authContextAccessor">Establishes the trusted context for pre-authentication reads.</param>
    /// <param name="logger">The logger.</param>
    public UserAccountEligibility(
        IUserConfigurationProvider users,
        IAuthenticationContextAccessor authContextAccessor,
        ILogger<UserAccountEligibility>? logger = null)
    {
        _users = users;
        _authContextAccessor = authContextAccessor;
        _logger = logger ?? NullLogger<UserAccountEligibility>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<Decision>> MayBeIssued(
        Principal principal, ITenantAccess access, CancellationToken cancellationToken = default)
    {
        if (principal is null)
            return Failure.From(EligibilityLog<UserAccountEligibility>.PrincipalMissing(_logger));

        // This platform authentication lookup precedes the request authentication context.
        using var systemScope = new SystemAuthenticationContextScope(_authContextAccessor);

        var user = await _users.Get(principal.Id, cancellationToken).ConfigureAwait(false);

        if (!user.HasSucceeded(out var userValue))
            return user.PassUp<Decision>();

        if (userValue is null)
            return Deny(principal.Id, "the principal names no user");

        if (userValue.IsDeleted)
            return Deny(principal.Id, "the account is deleted");

        if (!userValue.IsActive)
            return Deny(principal.Id, "the account is disabled");

        if (userValue.LockoutEnd is { } until && until > DateTimeOffset.UtcNow)
            return Deny(principal.Id, "the account is locked out");

        // Not "is this the account's home tenant": a user acts in any tenant they are a member of,
        // and a member of the global tenant may act in any tenant (FDW-825). One question, one
        // answer -- the tenant switch asks the same one before issuing.
        var mayAct = await access
            .ValidateTenantAccess(principal.TenantId, principal.Id.ToString(), cancellationToken)
            .ConfigureAwait(false);
        if (!mayAct.HasSucceeded(out var mayActValue))
            return mayAct.PassUp<Decision>();

        if (!mayActValue)
            return Deny(principal.Id, "the principal may not act in the tenant the token would be issued for");

        // A token for a department is issued only to a person who may act in it (FDW-1802). The tenant access answers, as it does for the
        // tenant: it is handed to every run, so this check holds nothing it cannot be built with at start-up. No department stated is the
        // ordinary token.
        if (principal.OrganizationId is { } organizationId)
        {
            var department = await access
                .ValidateOrganizationAccess(principal.TenantId, organizationId, principal.Id.ToString(), cancellationToken)
                .ConfigureAwait(false);
            if (!department.HasSucceeded(out var departmentValue))
                return department.PassUp<Decision>();

            if (!departmentValue)
                return Deny(principal.Id, "the principal may not act in the department");
        }

        EligibilityLog<UserAccountEligibility>.Permitted(_logger, principal.Id);

        return Result<Decision>.Succeeded(new Decision { Permitted = true, Reason = "the account is active" });
    }

    [ReturnsResultCodes]
    private Result<Decision> Deny(Guid principalId, string reason)
    {
        EligibilityLog<UserAccountEligibility>.Denied(_logger, principalId, reason);
        return Result<Decision>.Succeeded(new Decision { Permitted = false, Reason = reason });
    }
}
