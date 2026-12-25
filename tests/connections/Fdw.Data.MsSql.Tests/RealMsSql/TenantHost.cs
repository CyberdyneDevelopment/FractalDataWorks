using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Abstractions.Creation;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Organizations;
using Fdw.Services.Tenants;
using Fdw.Services.Tenants.Configuration;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>The tenant and organization providers and writers as a host registers them, over the tenant tables of a scratch database.</summary>
internal sealed record TenantHost(TenantConfigurationProvider Tenants, OrganizationConfigurationProvider Organizations, TenantWriter Writer)
{
    internal static readonly Guid Global = PlatformTenants.GlobalTenant;

    /// <summary>Makes a host whose organizations are made with the given parts, with the global tenant whose colors a new tenant takes.</summary>
    internal static async Task<TenantHost> Over(TenantDatabaseFixture fixture, Func<Task<SqlConnection>>? open, params ICreatedWith<NewOrganization>[] parts)
    {
        fixture.RequireDatabase();
        var gateway = new SqlServerConfigurationGateway(await fixture.Store(), open is { } stated ? stated : fixture.Open);
        var tenants = new TenantConfigurationProvider(
            NullLogger<TenantConfigurationProvider>.Instance, gateway, TenantDatabaseFixture.StoreName, TenantDatabaseFixture.Schema, "Tenants");
        tenants.Register("Global", Implementation<GlobalTenantConfiguration>(gateway));
        tenants.Register("Normal", Implementation<NormalTenantConfiguration>(gateway));
        tenants.Register("System", Implementation<SystemTenantConfiguration>(gateway));
        var organizations = new OrganizationConfigurationProvider(
            NullLogger<OrganizationConfigurationProvider>.Instance, gateway, TenantDatabaseFixture.StoreName, TenantDatabaseFixture.Schema, "Organization");
        organizations.Register("Organization", new OrganizationImplementationConfigurationProvider(
            NullLogger<OrganizationImplementationConfigurationProvider>.Instance, gateway, TenantDatabaseFixture.StoreName, TenantDatabaseFixture.Schema, "OrganizationConfiguration"));

        if ((await fixture.Rows("SELECT RowId FROM tenant.Tenants WHERE Id = @id;", ("@id", Global))).Count == 0)
        {
            var home = await tenants.Create(Home(), "Tenant", "Global", "Home", TestContext.Current.CancellationToken);
            home.IsSuccess.ShouldBeTrue(string.Join(" | ", home.Messages.Select(message => message.Message)));
        }

        var organizationWriter = new OrganizationWriter(organizations, organizations, tenants, parts);
        return new TenantHost(tenants, organizations, new TenantWriter(tenants, organizationWriter, [new DefaultOrganizationOfTenant(organizationWriter)]));
    }

    /// <summary>A part of an organization that is accepted and not written, for a test that is not about it.</summary>
    internal static ICreatedWith<NewOrganization> Accepted(string name)
    {
        var part = new Mock<ICreatedWith<NewOrganization>>();
        part.SetupGet(p => p.Part).Returns(name);
        part.Setup(p => p.Check(It.IsAny<NewOrganization>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());
        part.Setup(p => p.Make(It.IsAny<NewOrganization>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());
        part.Setup(p => p.Remove(It.IsAny<NewOrganization>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());
        return part.Object;
    }

    private static TenantImplementationConfigurationProvider<TConfiguration> Implementation<TConfiguration>(SqlServerConfigurationGateway gateway)
        where TConfiguration : class, ITenantImplementationConfiguration, new()
        => new(
            NullLogger<TenantImplementationConfigurationProvider<TConfiguration>>.Instance, gateway, TenantDatabaseFixture.StoreName, TenantDatabaseFixture.Schema,
            typeof(TConfiguration).Name);

    private static GlobalTenantConfiguration Home() => new()
    {
        Id = Global,
        Slug = "home",
        IsActive = true,
        PrimaryColor = "#101010",
        SecondaryColor = "#202020",
        AccentColor = "#303030",
        BackgroundColor = "#404040",
        SurfaceColor = "#505050",
        OverlayColor = "#606060",
        SuccessColor = "#707070",
        WarningColor = "#808080",
        ErrorColor = "#909090",
        InfoColor = "#A0A0A0",
        TextMainColor = "#B0B0B0",
        TextMutedColor = "#C0C0C0",
        DarkModeDefault = true,
    };
}
