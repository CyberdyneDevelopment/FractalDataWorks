using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions.Creation;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Users.Configuration;
using Fdw.Services.Users.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Users.Services;

/// <summary>Sets the first administrator of a new tenant: makes the person a member and gives them the role (FDW-1578).</summary>
public sealed class AdministratorOfTenant : ICreatedWith<NewTenant>
{
    private const string UserTenantsDomain = "UserTenants";

    private readonly IUserConfigurationProvider _users;
    private readonly IUserTenantConfigurationProvider _memberships;
    private readonly IGrantRule _grantRule;
    private readonly IUserRoleAssignment _roles;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="AdministratorOfTenant"/> class.</summary>
    /// <param name="users">Answers whether the person has an account.</param>
    /// <param name="memberships">Reads and writes who is a member of a tenant.</param>
    /// <param name="grantRule">Says whether the caller may give the role.</param>
    /// <param name="roles">Gives the role.</param>
    /// <param name="logger">The logger.</param>
    public AdministratorOfTenant(
        IUserConfigurationProvider users, IUserTenantConfigurationProvider memberships, IGrantRule grantRule, IUserRoleAssignment roles,
        ILogger<AdministratorOfTenant>? logger = null)
    {
        _users = users;
        _memberships = memberships;
        _grantRule = grantRule;
        _roles = roles;
        _logger = logger ?? NullLogger<AdministratorOfTenant>.Instance;
    }

    /// <inheritdoc/>
    public string Part => TenantParts.Administrator;

    /// <inheritdoc/>
    public int Order => 20;

    /// <inheritdoc/>
    public async Task<IGenericResult> Check(NewTenant request, CancellationToken cancellationToken = default)
    {
        if (request.Administrator is not { } administrator || string.IsNullOrWhiteSpace(administrator.RoleName))
            return GenericResult.Failure(TenantAdministratorLog.FounderRoleNameRequired(_logger));

        // A read that failed is passed up with its own failure, never read as "no account" (FDW-5271).
        var person = await _users.Get(administrator.UserId, cancellationToken).ConfigureAwait(false);
        if (person.IsFailure)
            return person;
        if (person.Value is null)
            return GenericResult.Failure(TenantAdministratorLog.AdministratorNotFound(_logger, administrator.UserId));

        return await _grantRule.CanGiveInNewTenant([administrator.RoleName], cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<IGenericResult> Make(NewTenant request, Guid createdId, CancellationToken cancellationToken = default)
    {
        if (request.Administrator is not { } administrator)
            return GenericResult.Failure(TenantAdministratorLog.FounderRoleNameRequired(_logger));

        var name = MembershipOf(administrator.UserId, createdId);
        var member = await _memberships.Save(
            new UserTenantImplementationConfiguration { Name = name, UserId = administrator.UserId, TenantId = createdId, IsDefault = false },
            UserTenantsDomain, UserTenantsDomain, name, cancellationToken).ConfigureAwait(false);
        if (member.IsFailure)
        {
            TenantAdministratorLog.MembershipNotSaved(_logger, administrator.UserId, createdId, member.FailureReason().Message);
            return member;
        }

        var given = await _roles.Assign(administrator.UserId, administrator.RoleName, createdId, cancellationToken).ConfigureAwait(false);
        if (given.IsFailure)
        {
            TenantAdministratorLog.RoleNotGiven(_logger, administrator.UserId, administrator.RoleName, createdId, given.FailureReason().Message);
            return given;
        }

        TenantAdministratorLog.Set(_logger, createdId, administrator.UserId, administrator.RoleName);
        return GenericResult.Success();
    }

    /// <inheritdoc/>
    public async Task<IGenericResult> Remove(NewTenant request, Guid createdId, CancellationToken cancellationToken = default)
    {
        if (request.Administrator is not { } administrator)
            return GenericResult.Success();

        var name = MembershipOf(administrator.UserId, createdId);
        var found = await _memberships.Get(name, cancellationToken).ConfigureAwait(false);
        return found.IsFailure || found.Value is null
            ? found
            : await _memberships.Delete(name, cancellationToken).ConfigureAwait(false);
    }

    private static string MembershipOf(Guid userId, Guid tenantId) => $"{userId}:{tenantId}";
}
