using System;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization;
using Fdw.Services.Configuration;
using Fdw.Services.ExternalIdentityProviders.Abstractions;
using Fdw.Services.ExternalIdentityProviders.Binding;
using Fdw.Services.ExternalIdentityProviders.Logging;
using Fdw.Services.ExternalIdentityProviders.Results;
using Fdw.Services.Users;
using Fdw.Services.Users.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Conventions;

namespace Fdw.Services.ExternalIdentityProviders.ClaimMapped;

/// <summary>
/// Just-in-time provisioner driven entirely by configured rules: match a claim on the presented
/// subject, create a local account, and grant the mapped roles.
/// </summary>
/// <remarks>
/// <para>
/// No claim type, claim value, role name, or username/email source is a literal anywhere in this
/// class — every one of those is read from <see cref="ClaimMappedProvisioningRuleConfiguration"/>
/// rows. A deployment adding a second auto-provisioning rule (a different claim granting a lesser
/// role, say) never touches this package.
/// </para>
/// <para>
/// Rules are tried in <c>ExecutionOrder</c>; the first whose <c>ClaimType</c>/<c>ClaimValue</c> is
/// present on the subject wins. No matching rule returns <see cref="ProvisionerNotFoundCode"/> — the
/// canonical NOT-FOUND CONTRACT outcome, not a hard failure — so a chain trying several provisioners
/// falls through to the next one, and <c>ResolvePrincipalStepType</c> falls back to its ordinary
/// refusal when this is the only provisioner configured.
/// </para>
/// </remarks>
public sealed class ClaimMappedProvisioner : IExternalIdentityProvisioner
{
    private const string ExternalIdentityDomain = "ExternalIdentity";
    private const string UserRoleDomain = "UserRole";
    private const string UsersDomain = "Users";
    private const string UserTenantsDomain = "UserTenants";

    private readonly ClaimMappedExternalIdentityProvisionerConfiguration _configuration;
    private readonly IUserConfigurationProvider _users;
    private readonly IUserRoleConfigurationProvider _userRoles;
    private readonly IRoleConfigurationProvider _roles;
    private readonly IExternalIdentityConfigurationProvider _identities;
    private readonly IUserTenantConfigurationProvider _userTenants;
    private readonly IAuthenticationContextAccessor? _authContextAccessor;
    private readonly ILogger<ClaimMappedProvisioner> _logger;

    /// <summary>Initializes a new instance of the <see cref="ClaimMappedProvisioner"/> class.</summary>
    /// <param name="configuration">This provisioner's own header + rules.</param>
    /// <param name="users">Reads/writes the provisioned account.</param>
    /// <param name="userRoles">Grants a matched rule's mapped roles.</param>
    /// <param name="roles">Resolves a role name to its id.</param>
    /// <param name="identities">Links the provisioned account to the external subject.</param>
    /// <param name="userTenants">Grants tenant access when a matched rule's
    /// <see cref="ClaimMappedProvisioningRuleConfiguration.GrantTenantAccess"/> is set.</param>
    /// <param name="authContextAccessor">Elevates the write context below when available; see the
    /// remarks on <see cref="Provision"/>.</param>
    /// <param name="logger">This provisioner's logger.</param>
    public ClaimMappedProvisioner(
        ClaimMappedExternalIdentityProvisionerConfiguration configuration,
        IUserConfigurationProvider users,
        IUserRoleConfigurationProvider userRoles,
        IRoleConfigurationProvider roles,
        IExternalIdentityConfigurationProvider identities,
        IUserTenantConfigurationProvider userTenants,
        IAuthenticationContextAccessor? authContextAccessor,
        ILogger<ClaimMappedProvisioner>? logger = null)
    {
        _configuration = configuration;
        _users = users;
        _userRoles = userRoles;
        _roles = roles;
        _identities = identities;
        _userTenants = userTenants;
        _authContextAccessor = authContextAccessor;
        _logger = logger ?? NullLogger<ClaimMappedProvisioner>.Instance;
    }

    // ── IGenericService ────────────────────────────────────────────────────────────

    /// <inheritdoc cref="IPlatformService.Id" />
    public string Id => _configuration.Id.ToString();

    /// <inheritdoc />
    public string Name => _configuration.Name;

    /// <inheritdoc cref="IPlatformService.ServiceType" />
    public string ServiceType => "ClaimMapped";

    /// <inheritdoc cref="IPlatformService.IsAvailable" />
    public bool IsAvailable => true;

    [ReturnsResultCodes(91000)]
    [ReturnsResultCodes(91000)]
    Task<Result<T>> IGenericService.Execute<T>(IGenericCommand command, CancellationToken cancellationToken)
        => Task.FromResult<Result<T>>(Failure.From(
            ExternalIdentityProvisionerLog<ClaimMappedProvisioner>.CommandNotDispatchable(_logger, command?.CommandType ?? LogPlaceholders.Null)));

    [ReturnsResultCodes(91000)]
    Task<Result> IGenericService.Execute(IGenericCommand command, CancellationToken cancellationToken)
        => Task.FromResult<Result>(Failure.From(
            ExternalIdentityProvisionerLog<ClaimMappedProvisioner>.CommandNotDispatchable(_logger, command?.CommandType ?? LogPlaceholders.Null)));

    // ── IExternalIdentityProvisioner ────────────────────────────────────────────────

    /// <inheritdoc />
    /// <remarks>
    /// Runs under <see cref="SystemAuthenticationContextScope"/> when an
    /// <see cref="IAuthenticationContextAccessor"/> was supplied: <see cref="Provision"/> always runs
    /// pre-authentication (FDW consults a provisioner only on an <c>auth.ExternalIdentity</c> lookup
    /// miss — there is never an already-authenticated caller here), so every write below runs under
    /// the RLS deny principal without it. This is a pure widening: a write that already succeeded
    /// under the deny principal (a shared/anonymous-visible row) succeeds identically under elevation;
    /// only a write that was silently blocked by RLS starts succeeding. No previously-working call is
    /// made to fail by elevating. A host with no accessor registered (see the constructor's remarks)
    /// keeps today's un-elevated behavior, unchanged.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<Guid>> Provision(
        string issuer,
        string externalSubject,
        ClaimsPrincipal externalPrincipal,
        CancellationToken cancellationToken = default)
    {
        if (_authContextAccessor is null)
            return await ProvisionCore(issuer, externalSubject, externalPrincipal, cancellationToken).ConfigureAwait(false);

        using var scope = new SystemAuthenticationContextScope(_authContextAccessor);
        return await ProvisionCore(issuer, externalSubject, externalPrincipal, cancellationToken).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<Guid>> ProvisionCore(
        string issuer,
        string externalSubject,
        ClaimsPrincipal externalPrincipal,
        CancellationToken cancellationToken)
    {
        var rule = _configuration.Rules
            .OrderBy(r => r.ExecutionOrder)
            .FirstOrDefault(r => externalPrincipal.Claims.Any(c =>
                string.Equals(c.Type, r.ClaimType, StringComparison.Ordinal)
                && string.Equals(c.Value, r.ClaimValue, StringComparison.Ordinal)));

        if (rule is null)
        {
            return Failure.From(
                ExternalIdentityProvisionerResultCodes.ByName("ProvisionerNotFound"),
                _logger,
                ResultDetails.Create("issuer", issuer));
        }

        if (externalPrincipal.FindFirst(rule.UsernameClaimType)?.Value is not { Length: > 0 } username)
            return Failure.From(
                ExternalIdentityProvisionerLog<ClaimMappedProvisioner>.RuleMissingUsernameClaim(_logger, rule.Name, rule.UsernameClaimType));

        var email = rule.EmailClaimType is { Length: > 0 } emailClaimType
            ? externalPrincipal.FindFirst(emailClaimType)?.Value
            : null;

        var userId = await CreateOrResumeUser(username, email, rule, cancellationToken).ConfigureAwait(false);
        if (!userId.HasSucceeded(out var userIdValue))
            return userId;

        var account = userIdValue;

        if (rule.GrantTenantAccess)
        {
            // {userId}:{tenantId} mirrors the role grant's own Name convention just above.
            var tenantGrantName = $"{account}:{rule.TenantId}";
            var tenantGrant = await _userTenants.Save(
                new UserTenantImplementationConfiguration
                {
                    Name = tenantGrantName,
                    UserId = account,
                    TenantId = rule.TenantId,
                    IsDefault = true,
                },
                UserTenantsDomain, UserTenantsDomain, tenantGrantName, cancellationToken).ConfigureAwait(false);

            if (!tenantGrant.IsSuccess)
                return tenantGrant.PassUp<Guid>();
        }

        // After the membership, so that an attempt that stops there leaves no role behind. Before the binding, because a sign-in that finds a binding never comes
        // here again, and an account bound without its roles would stay without them.
        var rolesGranted = await GrantRoles(rule, account, cancellationToken).ConfigureAwait(false);
        if (!rolesGranted.IsSuccess)
            return rolesGranted.PassUp<Guid>();

        // Required by the interface contract: without this row, the NEXT login for the same subject
        // finds no binding either, and provisions a second account instead of resolving to this one.
        // The row's name carries the subject as well as the issuer. A binding is one per
        // (Issuer, ExternalSubject) -- that is the table's own unique index -- so naming rows
        // after the issuer alone means the second person to arrive from an issuer overwrites the
        // first person's binding, and that person's next sign-in resolves to somebody else.
        var bindingName = ExternalIdentityConfiguration.BindingName(issuer, externalSubject);

        var linked = await _identities.Save(new ExternalIdentityConfiguration
        {
            Name = bindingName,
            Issuer = issuer,
            ExternalSubject = externalSubject,
            UserId = account,
            IsActive = true,
        }, ExternalIdentityDomain, ExternalIdentityDomain, bindingName, cancellationToken).ConfigureAwait(false);

        if (!linked.IsSuccess)
            return linked.PassUp<Guid>();

        ExternalIdentityProvisionerLog<ClaimMappedProvisioner>.AccountProvisioned(_logger, issuer, rule.Name, account);

        return Result<Guid>.Succeeded(account);
    }

    /// <summary>
    /// Grants the rule's roles to the account, one row each, and returns the failure of the first step that is refused.
    /// </summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> GrantRoles(
        ClaimMappedProvisioningRuleConfiguration rule, Guid userId, CancellationToken cancellationToken)
    {
        var roleNames = rule.Roles.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var roleName in roleNames)
        {
            var role = (await _roles.Get(roleName, cancellationToken).ConfigureAwait(false)).NoValueWhenMissing();
            if (!role.HasSucceeded(out var roleValue))
                return role.PassUp();

            if (roleValue is null)
                return Failure.From(
                    ExternalIdentityProvisionerLog<ClaimMappedProvisioner>.RuleReferencesUnknownRole(_logger, rule.Name, roleName));

            // {userId}:{roleName} is what the seed writes into authz.UserRole.[Name]; keyed on the
            // role's Id instead, a row written here is invisible to the seed's own idempotence check.
            var grantName = $"{userId}:{roleValue.Name}";
            var grant = await _userRoles.Save(
                new Fdw.Services.Authorization.Configuration.UserRoleImplementationConfiguration
                {
                    Name = grantName,
                    UserId = userId.ToString(),
                    RoleId = roleValue.Id,
                    AssignedBy = Name,
                    AssignedAt = DateTimeOffset.UtcNow,

                    // A role is held per tenant (FDW-825) -- granted in the rule's tenant, the one the
                    // account is homed in. Left unset it would fall to the default tenant, where it
                    // contributes to no token.
                    TenantId = rule.TenantId,
                },
                UserRoleDomain, UserRoleDomain, grantName, cancellationToken).ConfigureAwait(false);

            if (!grant.IsSuccess)
                return grant;
        }

        return Result.Succeeded();
    }

    /// <summary>
    /// Creates the account this rule provisions, or resumes an interrupted prior attempt.
    /// </summary>
    /// <remarks>
    /// Provisioning writes three rows across two other domains (the user, its role grants, the
    /// identity link) with no cross-command transaction to make that atomic. If role assignment or
    /// the identity link failed on a previous attempt, the user row exists but nothing binds it to
    /// this external subject — every later login reaches this same unbound path again, and
    /// <c>CreateUser</c> would fail with UserAlreadyExists forever, locking the account out with no
    /// recovery. Reaching here at all already means the binding lookup upstream found nothing for
    /// this exact (issuer, subject) pair, so a user homed in the rule's tenant under this rule's own username is
    /// presumptively that orphan. Usernames are unique over all tenants, so the name may also be held by another
    /// tenant's account. This provisioner never made that one: it is refused before anything is written.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<Guid>> CreateOrResumeUser(
        string username, string? email, ClaimMappedProvisioningRuleConfiguration rule, CancellationToken cancellationToken)
    {
        // Read first: Save is an upsert by name, so an account that already exists is resumed here
        // rather than written over -- which is what the old "create, then handle UserAlreadyExists"
        // sequence was for.
        var existing = await _users.Get(username, cancellationToken).ConfigureAwait(false);
        if (existing.HasSucceeded(out var user) && user is { })
        {
            if (user.TenantId != rule.TenantId)
                return Failure.From(ExternalIdentityProvisionerLog<ClaimMappedProvisioner>.UsernameOfAnotherTenant(
                    _logger, rule.Name, user.Id, user.TenantId?.ToString() ?? LogPlaceholders.None, rule.TenantId));

            ExternalIdentityProvisionerLog<ClaimMappedProvisioner>.ResumingOrphanedUser(_logger, rule.Name, user.Id);
            return Result<Guid>.Succeeded(user.Id);
        }

        if (!existing.IsNone)
            return existing.PassUp<Guid>();

        var written = await _users.Save(
            new Fdw.Services.Users.Configuration.UserImplementationConfiguration
            {
                Name = username,
                Username = username,
                Email = email,
                TenantId = rule.TenantId,
                IsActive = true,
                CreatedAt = DateTimeOffset.UtcNow,
            },
            UsersDomain, UsersDomain, username, cancellationToken).ConfigureAwait(false);
        if (!written.IsSuccess)
            return written.PassUp<Guid>();

        // Save mints the domain row's id inside itself and hands back neither row, so the account
        // is read back by the name it was written under to learn what it was given.
        var provisioned = (await _users.Get(username, cancellationToken).ConfigureAwait(false)).WhenAbsent(
            () => Failure.From(ExternalIdentityProvisionerLog<ClaimMappedProvisioner>.ProvisionedUserUnreadable(_logger, rule.Name, username)));
        if (!provisioned.HasSucceeded(out var provisionedUser))
            return provisioned.PassUp<Guid>();

        return Result<Guid>.Succeeded(provisionedUser!.Id);
    }
}
