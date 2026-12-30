using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Claims.Abstractions;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.Authorization.Endpoints;
using Fdw.Services.TokenManagers.Abstractions;
using Fdw.Services.Users;
using Fdw.Services.Users.Configuration;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Fdw.Services.Authorization.Tests.Steps;

/// <summary>
/// What one scenario of RoleSignIns.feature holds (FDW-8504): a role and who holds it, and what the real role endpoints ended, recorded and
/// answered. The stores behind the endpoints are stand-ins; a failure they answer carries the code the framework's own store answers.
/// </summary>
internal sealed class RoleSignInsScenario
{
    private const string PermissionName = "datasets:read";

    private readonly Guid _roleId = Guid.CreateVersion7();
    private readonly Guid _tenantId = Guid.CreateVersion7();
    private readonly Dictionary<string, Guid> _users = new(StringComparer.Ordinal);
    private readonly List<UserRoleImplementationConfiguration> _assignments = [];
    private string _roleName = string.Empty;

    /// <summary>Gets a value indicating whether the role is still stored.</summary>
    public bool RoleExists { get; private set; }

    /// <summary>Gets or sets a value indicating whether the role is shared by every tenant.</summary>
    public bool Shared { get; set; }

    /// <summary>Gets or sets a value indicating whether the caller administers the platform.</summary>
    public bool PlatformAdministrator { get; set; }

    /// <summary>Gets or sets a value indicating whether the caller acts in a tenant other than the role's.</summary>
    public bool ActsInAnotherTenant { get; set; }

    /// <summary>Gets or sets a value indicating whether the store refuses the delete of the role, as the row policy does.</summary>
    public bool DeleteRefused { get; set; }

    /// <summary>Gets or sets a value indicating whether sign-ins cannot be ended.</summary>
    public bool SignInsUnendable { get; set; }

    /// <summary>Gets or sets a value indicating whether sign-ins cannot be ended once the role is deleted.</summary>
    public bool UnendableOnceDeleted { get; set; }

    /// <summary>Gets or sets a value indicating whether changes cannot be recorded.</summary>
    public bool Unrecordable { get; set; }

    /// <summary>Gets the users whose sign-ins were ended.</summary>
    public List<Guid> Ended { get; } = [];

    /// <summary>Gets the kinds of the changes recorded.</summary>
    public List<string> Recorded { get; } = [];

    /// <summary>Gets the status of the last answer.</summary>
    public int Status { get; private set; }

    /// <summary>Gets the code of the last failure answered; null when the answer states none.</summary>
    public string? AnswerCode { get; private set; }

    /// <summary>Gets the detail of the last failure answered; null when the answer states none.</summary>
    public string? AnswerDetail { get; private set; }

    /// <summary>Adds the role and the users who hold it.</summary>
    /// <param name="roleName">The role.</param>
    /// <param name="holders">The users who hold it.</param>
    public void Hold(string roleName, params string[] holders)
    {
        _roleName = roleName;
        RoleExists = true;
        foreach (var holder in holders)
        {
            Add(holder);
            _assignments.Add(new UserRoleImplementationConfiguration
            {
                Id = Guid.CreateVersion7(), UserId = _users[holder].ToString("D"), RoleId = _roleId, TenantId = _tenantId, IsCurrent = true,
            });
        }
    }

    /// <summary>Adds a user who holds no role.</summary>
    /// <param name="username">The user.</param>
    public void Add(string username) => _users[username] = Guid.CreateVersion7();

    /// <summary>The identity of a user of the scenario.</summary>
    /// <param name="username">The user.</param>
    /// <returns>Its identity.</returns>
    public Guid User(string username) => _users[username];

    /// <summary>Whether a user holds the role.</summary>
    /// <param name="username">The user.</param>
    /// <returns>Whether an assignment of the role to the user is stored.</returns>
    public bool Holds(string username)
        => _assignments.Exists(held => string.Equals(held.UserId, _users[username].ToString("D"), StringComparison.OrdinalIgnoreCase));

    /// <summary>Revokes the role from a user through the endpoint.</summary>
    /// <param name="roleName">The role.</param>
    /// <param name="username">The user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that ends when the request is answered.</returns>
    public async Task Revoke(string roleName, string username, CancellationToken cancellationToken)
    {
        var endpoint = Factory.Create<RevokeUserRole>(Context(), Roles(), Assignments(), Users(), Revocations());
        await endpoint.HandleAsync(new RevokeRoleRequest { IdOrName = _users[username].ToString("D"), RoleName = roleName }, cancellationToken);
        Answered(endpoint.HttpContext.Response);
    }

    /// <summary>Replaces the role's permissions through the endpoint.</summary>
    /// <param name="roleName">The role.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that ends when the request is answered.</returns>
    public async Task ReplacePermissions(string roleName, CancellationToken cancellationToken)
    {
        var endpoint = Factory.Create<SetRolePermissions>(
            Context(), Mappings(), Roles(), Permissions(), Mock.Of<ISystemRoleConfiguration>(), Assignments(), Revocations());
        await endpoint.HandleAsync(new SetRolePermissionsRequest { Name = roleName, PermissionNames = [PermissionName] }, cancellationToken);
        Answered(endpoint.HttpContext.Response);
    }

    /// <summary>Deletes the role through the endpoint.</summary>
    /// <param name="roleName">The role.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that ends when the request is answered.</returns>
    public async Task Delete(string roleName, CancellationToken cancellationToken)
    {
        var endpoint = Factory.Create<DeleteRole>(Context(), Roles(), Assignments(), Revocations());
        await endpoint.HandleAsync(new GetRoleRequest { Name = roleName }, cancellationToken);
        Answered(endpoint.HttpContext.Response);
    }

    // The status, and for a failure the code and detail of the problem the caller is sent.
    private void Answered(HttpResponse response)
    {
        Status = response.StatusCode;
        AnswerCode = null;
        AnswerDetail = null;
        var body = ((MemoryStream)response.Body).ToArray();
        if (Status < StatusCodes.Status400BadRequest || body.Length == 0)
            return;

        using var problem = JsonDocument.Parse(body);
        AnswerCode = problem.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
        AnswerDetail = problem.RootElement.TryGetProperty("detail", out var detail) ? detail.GetString() : null;
    }

    private IRoleConfigurationProvider Roles()
    {
        var role = new Mock<IRoleImplementationConfiguration>();
        role.SetupGet(r => r.Id).Returns(_roleId);
        role.SetupGet(r => r.Name).Returns(_roleName);
        role.SetupGet(r => r.TenantId).Returns(_tenantId);
        role.SetupGet(r => r.IsTenantScoped).Returns(!Shared);
        var roles = new Mock<IRoleConfigurationProvider>();
        roles.Setup(r => r.Get(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((string name, CancellationToken _) =>
            (RoleExists && string.Equals(name, _roleName, StringComparison.Ordinal) ? Result<IRoleImplementationConfiguration>.Succeeded(role.Object) : Result<IRoleImplementationConfiguration>.NoValue()));
        roles.Setup(r => r.Delete(_roleId, It.IsAny<CancellationToken>())).ReturnsAsync(() =>
        {
            if (DeleteRefused)
                return Failure.From(new GenericMessage(MessageSeverity.Error, "the store refused the write", "STORE-100010"));

            // The role provider removes the role's assignments with it.
            RoleExists = false;
            _assignments.Clear();
            return Result.Succeeded();
        });
        return roles.Object;
    }

    private IUserRoleConfigurationProvider Assignments()
    {
        var assignments = new Mock<IUserRoleConfigurationProvider>();
        assignments.Setup(p => p.Find(It.IsAny<Func<UserRoleImplementationConfiguration, bool>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Func<UserRoleImplementationConfiguration, bool> match, CancellationToken _) =>
                Result<IReadOnlyList<UserRoleImplementationConfiguration>>.Succeeded([.. _assignments.Where(match)]));
        assignments.Setup(p => p.Find(It.IsAny<Func<IUserRoleImplementationConfiguration, bool>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Func<IUserRoleImplementationConfiguration, bool> match, CancellationToken _) =>
                Result<IReadOnlyList<IUserRoleImplementationConfiguration>>.Succeeded([.. _assignments.Where(match)]));
        assignments.Setup(p => p.Delete(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync((Guid id, CancellationToken _) =>
        {
            _assignments.RemoveAll(held => held.Id == id);
            return Result.Succeeded();
        });
        return assignments.Object;
    }

    private static IUserConfigurationProvider Users()
    {
        var users = new Mock<IUserConfigurationProvider>();
        users.Setup(u => u.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync((Guid id, CancellationToken _) =>
            Result<IUserImplementationConfiguration>.Succeeded(Mock.Of<IUserImplementationConfiguration>(user => user.Id == id)));
        return users.Object;
    }

    private static IRolePermissionConfigurationProvider Mappings()
    {
        var mappings = new Mock<IRolePermissionConfigurationProvider>();
        mappings.Setup(p => p.Find(It.IsAny<Func<IRolePermissionImplementationConfiguration, bool>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<IRolePermissionImplementationConfiguration>>.Succeeded([]));
        mappings.Setup(p => p.ReplacePermissions(
                It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<IReadOnlyList<IRolePermissionImplementationConfiguration>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded());
        return mappings.Object;
    }

    private static IPermissionConfigurationProvider Permissions()
    {
        var permission = Mock.Of<IPermissionImplementationConfiguration>(p => p.Id == Guid.CreateVersion7() && p.Name == PermissionName);
        var permissions = new Mock<IPermissionConfigurationProvider>();
        permissions.Setup(p => p.Get(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<IPermissionImplementationConfiguration>>.Succeeded([permission]));
        return permissions.Object;
    }

    private ITokenRevocationStore Revocations()
    {
        var revocations = new Mock<ITokenRevocationStore>();
        revocations.Setup(r => r.RevokeAll(It.IsAny<Guid>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid userId, DateTimeOffset _, CancellationToken _) =>
            {
                if (SignInsUnendable || (UnendableOnceDeleted && !RoleExists))
                    return Failure.From(new GenericMessage(MessageSeverity.Error, "the revocation store did not take the cut-off", "TOKENMANAGER-71009"));

                Ended.Add(userId);
                return Result.Succeeded();
            });
        return revocations.Object;
    }

    private Action<DefaultHttpContext> Context()
        => context =>
        {
            context.User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim("sub", Guid.CreateVersion7().ToString()), new Claim(ClaimDefinitions.tenantId.Name, _tenantId.ToString())], "test"));
            context.Response.Body = new MemoryStream();
            var grants = new Mock<IGrantRule>();
            grants.Setup(g => g.CanGive(It.IsAny<IReadOnlyList<string>>(), _tenantId, It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
            grants.Setup(g => g.CanDefine(It.IsAny<IReadOnlyList<string>>(), _tenantId)).Returns(Result.Succeeded());
            var guard = new Mock<IPlatformAdministratorGuard>();
            guard.Setup(g => g.CanRemove(It.IsAny<Guid>(), It.IsAny<string>(), _tenantId, It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
            guard.Setup(g => g.CanDeleteRole(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
            var audit = new Mock<IAdministrativeAudit>();
            audit.Setup(a => a.Record(It.IsAny<AdministrativeChangeEntry>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((AdministrativeChangeEntry entry, CancellationToken _) =>
                {
                    if (Unrecordable)
                        return Failure.From(new GenericMessage(MessageSeverity.Error, "the audit did not take the record", "OPERATIONS-72700"));

                    Recorded.Add(entry.ChangeKind);
                    return Result.Succeeded();
                });
            var caller = new Mock<IAuthenticationContextAccessor>();
            var acting = ActsInAnotherTenant ? Guid.CreateVersion7() : _tenantId;
            caller.SetupProperty(a => a.Current, Mock.Of<IAuthenticationContext>(c => c.ActiveTenantId == acting));
            var systemRoles = new Mock<ISystemRoleConfiguration>();
            systemRoles.Setup(s => s.IsPlatformAdmin(It.IsAny<ClaimsPrincipal>())).Returns(PlatformAdministrator);
            context.AddTestServices(services =>
            {
                services.AddSingleton(systemRoles.Object);
                services.AddSingleton(grants.Object);
                services.AddSingleton(guard.Object);
                services.AddSingleton(audit.Object);
                services.AddSingleton(caller.Object);
            });
        };

    private sealed class RevokeUserRole(
        IRoleConfigurationProvider roles, IUserRoleConfigurationProvider assignments, IUserConfigurationProvider users, ITokenRevocationStore revocations)
        : RevokeUserRoleEndpointBase(NullLogger<RevokeUserRoleEndpointBase>.Instance, roles, assignments, users, revocations)
    {
        protected override void ConfigureEndpoint()
        {
        }
    }

    private sealed class SetRolePermissions(
        IRolePermissionConfigurationProvider mappings, IRoleConfigurationProvider roles, IPermissionConfigurationProvider permissions,
        ISystemRoleConfiguration systemRoles, IUserRoleConfigurationProvider assignments, ITokenRevocationStore revocations)
        : SetRolePermissionsEndpointBase(NullLogger<SetRolePermissionsEndpointBase>.Instance, mappings, roles, permissions, systemRoles, assignments, revocations)
    {
        protected override void ConfigureEndpoint()
        {
        }
    }

    private sealed class DeleteRole(IRoleConfigurationProvider roles, IUserRoleConfigurationProvider assignments, ITokenRevocationStore revocations)
        : DeleteRoleEndpointBase(NullLogger<DeleteRoleEndpointBase>.Instance, roles, assignments, revocations)
    {
        protected override void ConfigureEndpoint()
        {
        }
    }
}
