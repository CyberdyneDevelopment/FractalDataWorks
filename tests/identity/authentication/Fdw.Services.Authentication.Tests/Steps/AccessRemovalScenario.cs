using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Claims.Abstractions;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Results;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Authorization.Endpoints;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.ExternalIdentityProviders.Binding;
using Fdw.Services.Users.Abstractions;
using Fdw.Services.Users.Endpoints;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Multitenancy.Clients.Models;
using Fdw.Services.Multitenancy.Endpoints;
using Fdw.Services.Organizations;
using Fdw.Services.Organizations.Configuration;
using Fdw.Services.Tenants;
using Fdw.Services.Tenants.Configuration;
using Fdw.Services.Users;
using Fdw.Services.Users.Configuration;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Fdw.Services.Authentication.Tests.Steps;

/// <summary>
/// What one scenario of AccessRemovalSignIns.feature holds (FDW-8406). The routes that take access away and the sign-ins
/// (<see cref="RealSignIns"/>) are the real ones. The stores behind the routes are stand-ins.
/// </summary>
internal sealed class AccessRemovalScenario
{
    private readonly Guid _organizationId = Guid.CreateVersion7();
    private readonly Dictionary<string, Guid> _people = new(StringComparer.Ordinal);
    private readonly Dictionary<Guid, string> _roles = [];
    private readonly HashSet<Guid> _deleted = [];
    private readonly Guid _tenantId = Guid.CreateVersion7();
    private Guid _tenantMember;
    private readonly RealSignIns _signIns;

    public AccessRemovalScenario(RealSignIns signIns) => _signIns = signIns;

    /// <summary>Gets the status of the answer to the last request.</summary>
    public int Status { get; private set; }

    /// <summary>Adds a person and signs them in.</summary>
    /// <param name="name">The person.</param>
    /// <param name="role">The role they hold in the organization, or null when they are not in it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that ends when the person is signed in.</returns>
    public Task Add(string name, string? role, CancellationToken cancellationToken)
    {
        _people[name] = Guid.CreateVersion7();
        if (role is not null)
            _roles[_people[name]] = role;

        return _signIns.SignIn(name, _people[name], cancellationToken);
    }

    /// <summary>Whether the sign-ins the person has are accepted.</summary>
    /// <param name="name">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether the token and the session are accepted.</returns>
    public Task<(bool Token, bool Session)> Accepted(string name, CancellationToken cancellationToken)
        => _signIns.Accepted(name, cancellationToken);

    /// <summary>Whether sign-ins the person gets now are accepted.</summary>
    /// <param name="name">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether the token and the session are accepted.</returns>
    public Task<(bool Token, bool Session)> AcceptedAfterSigningInAgain(string name, CancellationToken cancellationToken)
        => _signIns.AcceptedAfterSigningInAgain(name, _people[name], cancellationToken);

    /// <summary>Gets or sets a value indicating whether the host registers no administrative audit.</summary>
    public bool NoAudit { get; set; }

    /// <summary>Sets whether sign-ins can be ended.</summary>
    /// <param name="endable">Whether they can.</param>
    public void SignInsCanBeEnded(bool endable) => _signIns.Unendable = !endable;

    /// <summary>Removes a person from the organization through the endpoint.</summary>
    /// <param name="name">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that ends when the request is answered.</returns>
    public async Task RemoveMember(string name, CancellationToken cancellationToken)
    {
        var endpoint = Factory.Create<Remove>(Context(), Members(), Audit());
        await endpoint.HandleAsync(new OrganizationMemberKeyRequest { OrganizationId = _organizationId, UserId = _people[name] }, cancellationToken);
        Status = endpoint.HttpContext.Response.StatusCode;
    }

    /// <summary>Gives a person a role in the organization through the endpoint.</summary>
    /// <param name="name">The person.</param>
    /// <param name="role">The role.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that ends when the request is answered.</returns>
    public async Task GiveRole(string name, string role, CancellationToken cancellationToken)
    {
        var users = new Mock<IUserConfigurationProvider>();
        users.Setup(u => u.Get(_people[name], It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IUserImplementationConfiguration>.Succeeded(Mock.Of<IUserImplementationConfiguration>()));
        var endpoint = Factory.Create<Give>(Context(), Members(), users.Object, Audit());
        await endpoint.HandleAsync(
            new OrganizationMemberRequest { OrganizationId = _organizationId, UserId = _people[name], RoleName = role }, cancellationToken);
        Status = endpoint.HttpContext.Response.StatusCode;
    }

    /// <summary>Changes the permissions of a role of the organization through the endpoint.</summary>
    /// <param name="role">The role.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that ends when the request is answered.</returns>
    public async Task ChangeRole(string role, CancellationToken cancellationToken)
    {
        var view = new OrganizationRoleView(role, null, false, ["datasets:read"]);
        var roles = new Mock<IOrganizationRoles>();
        roles.Setup(r => r.Get(_organizationId, role, It.IsAny<CancellationToken>())).ReturnsAsync(Result<OrganizationRoleView>.Succeeded(view));
        roles.Setup(r => r.Redefine(_organizationId, role, It.IsAny<string?>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<OrganizationRoleView>.Succeeded(view));
        var endpoint = Factory.Create<ChangeOrganizationRole>(Context(), roles.Object, Audit());
        await endpoint.HandleAsync(
            new OrganizationRoleRequest { OrganizationId = _organizationId, RoleName = role, Permissions = ["datasets:read"] }, cancellationToken);
        Status = endpoint.HttpContext.Response.StatusCode;
    }

    /// <summary>Whether the person has not been deleted.</summary>
    /// <param name="name">The person.</param>
    /// <returns>Whether they are there.</returns>
    public bool IsThere(string name) => !_deleted.Contains(_people[name]);

    /// <summary>Deletes a user through the endpoint.</summary>
    /// <param name="name">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that ends when the request is answered.</returns>
    public async Task DeleteUser(string name, CancellationToken cancellationToken)
    {
        var endpoint = Factory.Create<Delete>(Context(), Users(name).Object);
        await endpoint.HandleAsync(new UserScopedRequest { IdOrName = _people[name].ToString() }, cancellationToken);
        Status = endpoint.HttpContext.Response.StatusCode;
    }

    /// <summary>Disables a user through the endpoint.</summary>
    /// <param name="name">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that ends when the request is answered.</returns>
    public async Task DisableUser(string name, CancellationToken cancellationToken)
    {
        var endpoint = Factory.Create<UpdateUser>(Context(), Users(name).Object);
        await endpoint.HandleAsync(new UpdateUserRequest { IdOrName = _people[name].ToString(), IsActive = false }, cancellationToken);
        Status = endpoint.HttpContext.Response.StatusCode;
    }

    /// <summary>Removes a user's password login through the endpoint.</summary>
    /// <param name="name">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that ends when the request is answered.</returns>
    public async Task RemovePassword(string name, CancellationToken cancellationToken)
    {
        var credentials = new Mock<IUserCredentialService>();
        credentials.Setup(c => c.HasCredential(_people[name], "Password", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Succeeded(true));
        credentials.Setup(c => c.Remove(_people[name], "Password", It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        var endpoint = Factory.Create<RemovePasswordLogin>(Context(), Users(name).Object, credentials.Object);
        await endpoint.HandleAsync(new UserScopedRequest { IdOrName = _people[name].ToString() }, cancellationToken);
        Status = endpoint.HttpContext.Response.StatusCode;
    }

    /// <summary>Removes an external identity of a user through the endpoint.</summary>
    /// <param name="name">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that ends when the request is answered.</returns>
    public async Task UnbindIdentity(string name, CancellationToken cancellationToken)
    {
        var binding = new ExternalIdentityConfiguration { Id = Guid.CreateVersion7(), UserId = _people[name] };
        var identities = new Mock<IExternalIdentityConfigurationProvider>();
        identities.Setup(i => i.Find(It.IsAny<Func<ExternalIdentityConfiguration, bool>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<ExternalIdentityConfiguration>>.Succeeded([binding]));
        identities.Setup(i => i.Delete(binding.Id, It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        var endpoint = Factory.Create<Unbind>(Context(), Users(name).Object, identities.Object);
        await endpoint.HandleAsync(
            new UnbindExternalIdentityRequest { IdOrName = _people[name].ToString(), BindingId = binding.Id }, cancellationToken);
        Status = endpoint.HttpContext.Response.StatusCode;
    }

    /// <summary>Deactivates a tenant whose one member is the person, through the endpoint.</summary>
    /// <param name="name">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that ends when the request is answered.</returns>
    public async Task DeactivateTenant(string name, CancellationToken cancellationToken)
    {
        _tenantMember = _people[name];
        var tenant = new Mock<ITenant>();
        tenant.SetupGet(t => t.Id).Returns(_tenantId);
        tenant.SetupGet(t => t.DisplayName).Returns("Beta");
        tenant.SetupGet(t => t.Slug).Returns("beta");
        tenant.SetupGet(t => t.AvailableRoles).Returns([]);
        var tenants = new Mock<ITenantProvider>();
        tenants.Setup(t => t.Get(_tenantId, It.IsAny<CancellationToken>())).ReturnsAsync(Result<ITenant>.Succeeded(tenant.Object));
        var writer = new Mock<ITenantWriter>();
        writer.Setup(w => w.Update(_tenantId, It.IsAny<TenantChange>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        var endpoint = Factory.Create<UpdateTenant>(Context(), writer.Object, tenants.Object, Audit(), PlatformRoles());
        await endpoint.HandleAsync(new UpdateTenantRequest { Id = _tenantId, IsActive = false }, cancellationToken);
        Status = endpoint.HttpContext.Response.StatusCode;
    }

    /// <summary>Deletes a tenant whose one member is the person, through the endpoint.</summary>
    /// <param name="name">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that ends when the request is answered.</returns>
    public async Task DeleteTenant(string name, CancellationToken cancellationToken)
    {
        _tenantMember = _people[name];
        var writer = new Mock<ITenantWriter>();
        writer.Setup(w => w.SetDeleted(_tenantId, true, It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        var endpoint = Factory.Create<RemoveTenant>(Context(), writer.Object, Audit(), PlatformRoles());
        await endpoint.HandleAsync(new TenantKeyRequest { Id = _tenantId }, cancellationToken);
        Status = endpoint.HttpContext.Response.StatusCode;
    }

    /// <summary>Deactivates the organization through the endpoint.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that ends when the request is answered.</returns>
    public async Task DeactivateOrganization(CancellationToken cancellationToken)
    {
        var organizations = new Mock<IOrganizationConfigurationProvider>();
        organizations.Setup(o => o.Get(_organizationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IOrganizationImplementationConfiguration>.Succeeded(
                new OrganizationImplementationConfiguration { Id = _organizationId, TenantId = _tenantId, Name = "Legal", Slug = "legal", IsActive = true }));
        var writer = new Mock<IOrganizationWriter>();
        writer.Setup(w => w.Update(_organizationId, It.IsAny<OrganizationChange>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        var endpoint = Factory.Create<ChangeOrganization>(Context(), writer.Object, organizations.Object, Audit(), PlatformRoles());
        await endpoint.HandleAsync(new UpdateOrganizationRequest { OrganizationId = _organizationId, IsActive = false }, cancellationToken);
        Status = endpoint.HttpContext.Response.StatusCode;
    }

    private static ISystemRoleConfiguration PlatformRoles()
    {
        var roles = new Mock<ISystemRoleConfiguration>();
        roles.Setup(r => r.IsPlatformAdmin(It.IsAny<ClaimsPrincipal>())).Returns(true);
        return roles.Object;
    }

    private Mock<IUserConfigurationProvider> Users(string name)
    {
        var id = _people[name];
        var users = new Mock<IUserConfigurationProvider>();
        users.Setup(u => u.Get(id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IUserImplementationConfiguration>.Succeeded(new UserImplementationConfiguration { Id = id, IsActive = true }));
        users.Setup(u => u.Delete(id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                _deleted.Add(id);
                return Result.Succeeded();
            });
        return users;
    }

    private IOrganizationMembers Members()
    {
        var members = new Mock<IOrganizationMembers>();
        members.Setup(m => m.Remove(_organizationId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid _, Guid userId, CancellationToken _) =>
            {
                return _roles.Remove(userId, out var held)
                    ? Result<string>.Succeeded(held)
                    : Failure.From(new GenericMessage(MessageSeverity.Warning, "not in the organization", "TEST-30001"));
            });
        members.Setup(m => m.Give(_organizationId, It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid _, Guid userId, string role, CancellationToken _) =>
            {
                var previous = _roles.TryGetValue(userId, out var held) ? held : null;
                _roles[userId] = role;
                return Result<OrganizationMemberChange>.Succeeded(new OrganizationMemberChange(previous, role));
            });
        members.Setup(m => m.List(_organizationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Result<IReadOnlyList<OrganizationMember>>.Succeeded(
                [.. _roles.Select(held => new OrganizationMember(held.Key, held.Value))]));
        return members.Object;
    }

    private static IAdministrativeAudit Audit()
    {
        var audit = new Mock<IAdministrativeAudit>();
        audit.Setup(a => a.Record(It.IsAny<AdministrativeChangeEntry>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        return audit.Object;
    }

    private Action<DefaultHttpContext> Context()
        => context =>
        {
            context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimDefinitions.sub.Name, Guid.CreateVersion7().ToString())], "test"));
            var members = Members();
            var scope = new Mock<IOrganizationScope>();
            scope.Setup(s => s.TenantOf(OrganizationRights.Write, _organizationId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<Guid>.Succeeded(Guid.CreateVersion7()));
            var tenantMembers = new Mock<ITenantMembers>();
            tenantMembers.Setup(m => m.OfTenant(_tenantId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => Result<IReadOnlyList<Guid>>.Succeeded([_tenantMember]));
            tenantMembers.Setup(m => m.OfOrganization(_tenantId, _organizationId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => Result<IReadOnlyList<Guid>>.Succeeded([.. _roles.Keys]));
            var users = new Mock<IUserConfigurationProvider>();
            users.Setup(u => u.Find(It.IsAny<Func<IUserImplementationConfiguration, bool>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<IReadOnlyList<IUserImplementationConfiguration>>.Succeeded([]));
            users.Setup(u => u.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<IUserImplementationConfiguration>.Succeeded(Mock.Of<IUserImplementationConfiguration>()));
            var systemRoles = new Mock<ISystemRoleConfiguration>();
            systemRoles.Setup(r => r.IsPlatformAdmin(It.IsAny<ClaimsPrincipal>())).Returns(true);
            context.AddTestServices(services =>
            {
                if (!NoAudit)
                    services.AddSingleton(Audit());

                services.AddSingleton(systemRoles.Object);
                services.AddSingleton(tenantMembers.Object);
                services.AddSingleton(scope.Object);
                services.AddSingleton(users.Object);
                services.AddSingleton(_signIns.Revocations);
                services.AddSingleton(members);
            });
        };

    private sealed class Delete(IUserConfigurationProvider users) : DeleteUserEndpointBase(NullLogger<DeleteUserEndpointBase>.Instance, users)
    {
        protected override void ConfigureEndpoint()
        {
        }
    }

    private sealed class UpdateUser(IUserConfigurationProvider users) : UpdateUserEndpointBase<UpdateUserRequest>(NullLogger.Instance, users)
    {
        protected override void ConfigureEndpoint()
        {
        }

        protected override Task<Result> Update(UpdateUserRequest request, CancellationToken ct)
            => Task.FromResult(Result.Succeeded());
    }

    private sealed class RemovePasswordLogin(IUserConfigurationProvider users, IUserCredentialService credentials)
        : RemovePasswordLoginEndpointBase(NullLogger<RemovePasswordLoginEndpointBase>.Instance, users, credentials);

    private sealed class Unbind(IUserConfigurationProvider users, IExternalIdentityConfigurationProvider identities)
        : UnbindExternalIdentityEndpointBase(NullLogger<UnbindExternalIdentityEndpointBase>.Instance, users, identities);

    private sealed class UpdateTenant(ITenantWriter writer, ITenantProvider tenants, IAdministrativeAudit audit, ISystemRoleConfiguration roles)
        : UpdateTenantEndpointBase(NullLogger<UpdateTenantEndpointBase>.Instance, writer, tenants, audit, roles)
    {
        protected override void ConfigureEndpoint()
        {
        }
    }

    private sealed class RemoveTenant(ITenantWriter writer, IAdministrativeAudit audit, ISystemRoleConfiguration roles)
        : DeleteTenantEndpointBase(NullLogger<DeleteTenantEndpointBase>.Instance, writer, audit, roles)
    {
        protected override void ConfigureEndpoint()
        {
        }
    }

    private sealed class ChangeOrganization(
        IOrganizationWriter writer, IOrganizationConfigurationProvider organizations, IAdministrativeAudit audit, ISystemRoleConfiguration roles)
        : UpdateOrganizationEndpointBase(NullLogger<UpdateOrganizationEndpointBase>.Instance, writer, organizations, audit, roles)
    {
        protected override void ConfigureEndpoint()
        {
        }
    }

    private sealed class Remove(IOrganizationMembers members, IAdministrativeAudit audit)
        : RemoveOrganizationMemberEndpointBase(NullLogger<RemoveOrganizationMemberEndpointBase>.Instance, members, audit)
    {
        protected override void ConfigureEndpoint()
        {
        }
    }

    private sealed class Give(IOrganizationMembers members, IUserConfigurationProvider users, IAdministrativeAudit audit)
        : GiveOrganizationMemberRoleEndpointBase(NullLogger<GiveOrganizationMemberRoleEndpointBase>.Instance, members, users, audit)
    {
        protected override void ConfigureEndpoint()
        {
        }
    }

    private sealed class ChangeOrganizationRole(IOrganizationRoles roles, IAdministrativeAudit audit)
        : UpdateOrganizationRoleEndpointBase(NullLogger<UpdateOrganizationRoleEndpointBase>.Instance, roles, audit)
    {
        protected override void ConfigureEndpoint()
        {
        }
    }
}
