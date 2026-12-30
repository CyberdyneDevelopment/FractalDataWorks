using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.Abstractions.Steps;
using Fdw.Services.Authentication.Logging;
using Fdw.Services.Users.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Authentication.Binding;

/// <summary>
/// Reads the tenant a login lands in: the user's DEFAULT membership.
/// </summary>
/// <remarks>
/// <para>
/// Not the account's home tenant (<c>usr.Users.TenantId</c>). The home tenant owns the account — its
/// admin manages it — while the landing tenant is the user's own preference among the tenants they
/// belong to, set by marking one membership default. The two start out the same and are allowed to
/// differ (FDW-825).
/// </para>
/// <para>
/// A user with no default membership has nowhere to land, and is refused rather than placed in one
/// of their tenants by guesswork. The department they marked as their default in it, if any, lands with the tenant (FDW-2938).
/// </para>
/// </remarks>
public sealed class UserTenantResolver : ITenantResolver
{
    private readonly IUserTenantsHeld _memberships;
    private readonly IAuthenticationContextAccessor _authContextAccessor;
    private readonly ILogger<UserTenantResolver> _logger;

    /// <summary>Initializes a new instance of the <see cref="UserTenantResolver"/> class.</summary>
    /// <param name="memberships">Reads the tenants one person is a member of, by the person's id.</param>
    /// <param name="authContextAccessor">Establishes the trusted context for pre-authentication reads.</param>
    /// <param name="logger">The logger.</param>
    public UserTenantResolver(
        IUserTenantsHeld memberships,
        IAuthenticationContextAccessor authContextAccessor,
        ILogger<UserTenantResolver>? logger = null)
    {
        _memberships = memberships;
        _authContextAccessor = authContextAccessor;
        _logger = logger ?? NullLogger<UserTenantResolver>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<Guid>> TenantFor(Guid userId, CancellationToken cancellationToken = default)
    {
        var landing = await LandingFor(userId, cancellationToken).ConfigureAwait(false);
        return !landing.HasSucceeded(out var landingValue)
            ? landing.PassUp<Guid>()
            : Result<Guid>.Succeeded(landingValue!.TenantId);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<Landing>> LandingFor(Guid userId, CancellationToken cancellationToken = default)
    {
        // This platform authentication lookup precedes the request authentication context.
        using var systemScope = new SystemAuthenticationContextScope(_authContextAccessor);

        // The person's own memberships are read by the person's id, so the cost of a sign-in does not grow with the number of users (FDW-2714).
        var memberships = await _memberships.Get(userId, cancellationToken).ConfigureAwait(false);
        if (!memberships.HasSucceeded(out var membershipsValue))
            return memberships.PassUp<Landing>();

        // A filtered unique index allows one current default per user, so this is zero or one.
        return membershipsValue!.Where(m => m.IsDefault).ToList() is [var membership] && membership.TenantId != Guid.Empty
            ? Result<Landing>.Succeeded(new Landing(membership.TenantId, membership.DefaultOrganizationId))
            : Failure.From(BindingLog<UserTenantResolver>.TenantUnknown(_logger, userId));
    }
}
