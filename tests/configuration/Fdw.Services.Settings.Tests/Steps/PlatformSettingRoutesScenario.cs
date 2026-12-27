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
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Settings.Configuration;
using Fdw.Services.Settings.Endpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Tests;
using Moq;

namespace Fdw.Services.Settings.Tests.Steps;

/// <summary>
/// What one scenario of PlatformSettingRoutes.feature holds (FDW-8356): the stored settings, and the routes over them. The routes and the
/// inherited settings service are the real ones; the stores, the audit and the descriptions are stand-ins that note what was written.
/// </summary>
internal sealed class PlatformSettingRoutesScenario
{
    private static readonly Guid Tenant = new("aaaaaaaa-0000-0000-0000-000000000001");

    /// <summary>Gets the server's records.</summary>
    public List<IServerSettingImplementationConfiguration> Server { get; } = [];

    /// <summary>Gets the tenants' records.</summary>
    public List<ITenantSettingImplementationConfiguration> Tenants { get; } = [];

    /// <summary>Gets or sets a value indicating whether the server's records cannot be read.</summary>
    public bool ServerUnreadable { get; set; }

    /// <summary>Gets or sets a value indicating whether the descriptions cannot be read.</summary>
    public bool DescriptionsUnreadable { get; set; }

    /// <summary>Gets the names of the records written.</summary>
    public List<string> Written { get; } = [];

    /// <summary>Gets what the audit recorded.</summary>
    public List<AdministrativeChangeEntry> Recorded { get; } = [];

    /// <summary>Gets the status the route answered.</summary>
    public int Status { get; private set; }

    /// <summary>Gets the body the route answered.</summary>
    public JsonElement Body { get; private set; }

    /// <summary>The tenant's own record, locked.</summary>
    /// <param name="name">The setting.</param>
    /// <param name="value">The value it states.</param>
    public void TenantLocked(string name, string value) => Tenants.Add(new TenantSettingImplementationConfiguration
    {
        Name = $"{Tenant}/{name}", TenantId = Tenant, SettingName = name, SettingValue = value, IsActive = true, IsLocked = true,
    });

    /// <summary>Sets and locks the platform's value through the platform route.</summary>
    /// <param name="name">The setting.</param>
    /// <param name="value">The value.</param>
    /// <returns>The call.</returns>
    public Task SetPlatform(string name, string value) => Ask(
        context => Factory.Create<SetPlatformRoute>(context, Inherited(), Audit(), Administrator()),
        endpoint => endpoint.HandleAsync(
            new SetPlatformInheritedSettingRequest { SettingName = name, Value = value, Locked = true }, TestContext.Current.CancellationToken));

    /// <summary>Sets a tenant's value through the tenant route.</summary>
    /// <param name="name">The setting.</param>
    /// <param name="value">The value.</param>
    /// <returns>The call.</returns>
    public Task SetTenant(string name, string value) => Ask(
        context => Factory.Create<SetTenantRoute>(context, Inherited(), Audit(), Administrator()),
        endpoint => endpoint.HandleAsync(
            new SetTenantInheritedSettingRequest { TenantId = Tenant, SettingName = name, Value = value }, TestContext.Current.CancellationToken));

    /// <summary>Lifts a tenant's lock through its route.</summary>
    /// <param name="name">The setting.</param>
    /// <returns>The call.</returns>
    public Task LiftTenant(string name) => Ask(
        context => Factory.Create<LiftTenantRoute>(context, Inherited(), Audit(), Administrator()),
        endpoint => endpoint.HandleAsync(
            new TenantInheritedSettingKeyRequest { TenantId = Tenant, SettingName = name }, TestContext.Current.CancellationToken));

    /// <summary>Updates a server setting through the server settings route.</summary>
    /// <param name="name">The setting.</param>
    /// <param name="value">The value stated.</param>
    /// <param name="isActive">Whether the request states the record active; null when it states nothing.</param>
    /// <returns>The call.</returns>
    public Task UpdateServer(string name, string value, bool? isActive) => Ask(
        context => Factory.Create<UpdateServerRoute>(context, NullLogger<UpdateServerSettingEndpointBase>.Instance, ServerProvider(), Reader()),
        endpoint => endpoint.HandleAsync(
            new UpdateServerSettingRequest { SettingName = name, SettingValue = value, IsActive = isActive }, TestContext.Current.CancellationToken));

    // One call of one route, answered into a body the steps read.
    private async Task Ask<TEndpoint>(Func<Action<DefaultHttpContext>, TEndpoint> create, Func<TEndpoint, Task> handle)
        where TEndpoint : BaseEndpoint
    {
        using var body = new MemoryStream();
        var endpoint = create(context =>
        {
            context.AddTestServices(services => services.AddLogging());
            context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimDefinitions.tenantId.Name, Tenant.ToString())], "test"));
            context.Response.Body = body;
        });

        await handle(endpoint);

        Status = endpoint.HttpContext.Response.StatusCode;
        using var sent = JsonDocument.Parse(body.ToArray());
        Body = sent.RootElement.Clone();
    }

    private InheritedSettings Inherited() => new(
        ServerProvider(), TenantProvider(), OrganizationProvider(), new Mock<IOrganizationScope>().Object, Reader(), NullLogger<InheritedSettings>.Instance);

    private IServerSettingConfigurationProvider ServerProvider()
    {
        var provider = new Mock<IServerSettingConfigurationProvider>();
        provider.Setup(p => p.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => ServerSettingStore.Records());
        provider.Setup(p => p.Get(It.IsAny<CancellationToken>())).ReturnsAsync(() => ServerUnreadable
            ? GenericResult<IReadOnlyList<IServerSettingImplementationConfiguration>>.Failure(new GenericMessage("the store did not answer"))
            : GenericResult<IReadOnlyList<IServerSettingImplementationConfiguration>>.Success([.. Server]));
        provider.AnswersTogether(() => ServerUnreadable
            ? GenericResult<IReadOnlyList<IServerSettingImplementationConfiguration>>.Failure(new GenericMessage("the store did not answer"))
            : GenericResult<IReadOnlyList<IServerSettingImplementationConfiguration>>.Success([.. Server]));
        provider.Setup(p => p.Get(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((string name, CancellationToken _) => ServerUnreadable
            ? GenericResult<IServerSettingImplementationConfiguration>.Failure(new GenericMessage("the store did not answer"))
            : GenericResult<IServerSettingImplementationConfiguration>.Success(
                Server.SingleOrDefault(row => string.Equals(row.Name, name, StringComparison.OrdinalIgnoreCase))!));
        provider.Setup(p => p.Save(It.IsAny<IServerSettingImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IServerSettingImplementationConfiguration row, string _, string _, string _, CancellationToken _) => Keep(Server, row, row.Name));
        provider.Setup(p => p.Update(It.IsAny<IServerSettingImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IServerSettingImplementationConfiguration row, string _, string _, string _, CancellationToken _) => Keep(Server, row, row.Name));
        return provider.Object;
    }

    private ITenantSettingConfigurationProvider TenantProvider()
    {
        var provider = new Mock<ITenantSettingConfigurationProvider>();
        provider.Setup(p => p.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => ServerSettingStore.Records());
        provider.Setup(p => p.Get(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<IReadOnlyList<ITenantSettingImplementationConfiguration>>.Success([.. Tenants]));
        provider.HoldsRows(() => GenericResult<IReadOnlyList<ITenantSettingImplementationConfiguration>>.Success([.. Tenants]));
        provider.Setup(p => p.Save(It.IsAny<ITenantSettingImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ITenantSettingImplementationConfiguration row, string _, string _, string _, CancellationToken _) => Keep(Tenants, row, row.Name));
        provider.Setup(p => p.Update(It.IsAny<ITenantSettingImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ITenantSettingImplementationConfiguration row, string _, string _, string _, CancellationToken _) => Keep(Tenants, row, row.Name));
        return provider.Object;
    }

    private static IOrganizationSettingConfigurationProvider OrganizationProvider()
    {
        var provider = new Mock<IOrganizationSettingConfigurationProvider>();
        provider.Setup(p => p.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => ServerSettingStore.Records());
        provider.Setup(p => p.Get(It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<IOrganizationSettingImplementationConfiguration>>.Success([]));
        provider.HoldsRows(() => GenericResult<IReadOnlyList<IOrganizationSettingImplementationConfiguration>>.Success([]));
        return provider.Object;
    }

    // A write stores the record it was given, replacing the one of the same name, and is noted.
    private IGenericResult Keep<TRow>(List<TRow> rows, TRow row, string name)
    {
        if (!rows.Contains(row))
            rows.Add(row);
        Written.Add(name);
        return GenericResult.Success();
    }

    private IDescriptionReader Reader()
    {
        var reader = new Mock<IDescriptionReader>();
        reader.Setup(r => r.ReadMany(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyDictionary<Guid, DescriptionEntry>>.Success(new Dictionary<Guid, DescriptionEntry>()));
        reader.Setup(r => r.Fill(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<ServerSettingDetailDto>>(), It.IsAny<Func<ServerSettingDetailDto, Guid>>(),
                It.IsAny<Action<ServerSettingDetailDto, string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => DescriptionsUnreadable ? GenericResult.Failure(new GenericMessage("the server has no description language")) : GenericResult.Success());
        return reader.Object;
    }

    private IAdministrativeAudit Audit()
    {
        var audit = new Mock<IAdministrativeAudit>();
        audit.Setup(a => a.Record(It.IsAny<AdministrativeChangeEntry>(), It.IsAny<CancellationToken>()))
            .Callback((AdministrativeChangeEntry entry, CancellationToken _) => Recorded.Add(entry))
            .ReturnsAsync(GenericResult.Success());
        return audit.Object;
    }

    private static ISystemRoleConfiguration Administrator()
    {
        var roles = new Mock<ISystemRoleConfiguration>();
        roles.Setup(r => r.IsPlatformAdmin(It.IsAny<ClaimsPrincipal>())).Returns(true);
        return roles.Object;
    }

    private sealed class SetPlatformRoute(IInheritedSettings settings, IAdministrativeAudit audit, ISystemRoleConfiguration roles)
        : SetPlatformInheritedSettingEndpointBase(NullLogger.Instance, settings, audit, roles)
    {
        protected override void ConfigureEndpoint() => AllowAnonymous();
    }

    private sealed class SetTenantRoute(IInheritedSettings settings, IAdministrativeAudit audit, ISystemRoleConfiguration roles)
        : SetTenantInheritedSettingEndpointBase(NullLogger.Instance, settings, audit, roles)
    {
        protected override void ConfigureEndpoint() => AllowAnonymous();
    }

    private sealed class LiftTenantRoute(IInheritedSettings settings, IAdministrativeAudit audit, ISystemRoleConfiguration roles)
        : LiftTenantSettingLockEndpointBase(NullLogger.Instance, settings, audit, roles)
    {
        protected override void ConfigureEndpoint() => AllowAnonymous();
    }

    private sealed class UpdateServerRoute(
        Microsoft.Extensions.Logging.ILogger<UpdateServerSettingEndpointBase> logger, IServerSettingConfigurationProvider provider, IDescriptionReader reader)
        : UpdateServerSettingEndpointBase(logger, provider, reader);
}
