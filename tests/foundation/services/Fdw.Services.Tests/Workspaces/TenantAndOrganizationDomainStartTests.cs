using System.Linq;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy;
using Fdw.Services.Organizations;
using Fdw.Services.Tenants;
using Fdw.Services.Tenants.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Workspaces;

/// <summary>The tenant and organization domains start as every domain does: the collection registers the domain, and each type registers and attaches its own rows.</summary>
[Collection(nameof(ServicesTestCollection))]
[Trait("Priority", "P0")]
[Trait("Category", "Multitenancy")]
public sealed class TenantAndOrganizationDomainStartTests
{
    private static HostApplicationBuilder Builder()
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Services.AddSingleton(Mock.Of<IConfigurationGatewayProvider>());
        builder.Services.AddLogging();
        return builder;
    }

    [Fact]
    public void EveryTypeRegistersTheProviderOfItsOwnRows()
    {
        var builder = Builder();
        new SingleTenantMultitenancyType().Register(builder, NullLoggerFactory.Instance).IsSuccess.ShouldBeTrue();

        TenantTypes.Register(builder, NullLoggerFactory.Instance, force: true).IsSuccess.ShouldBeTrue();
        OrganizationTypes.Register(builder, NullLoggerFactory.Instance, force: true).IsSuccess.ShouldBeTrue();

        using var services = builder.Services.BuildServiceProvider();
        services.GetService<TenantImplementationConfigurationProvider<GlobalTenantConfiguration>>().ShouldNotBeNull();
        services.GetService<TenantImplementationConfigurationProvider<NormalTenantConfiguration>>().ShouldNotBeNull();
        services.GetService<TenantImplementationConfigurationProvider<SystemTenantConfiguration>>().ShouldNotBeNull();
        services.GetService<IOrganizationImplementationConfigurationProvider>().ShouldNotBeNull();
    }

    [Fact]
    public void AHostThatDoesNotSayWhereTenantsOrOrganizationsAreStoredDoesNotStart()
    {
        var builder = Builder();
        TenantTypes.Register(builder, NullLoggerFactory.Instance, force: true).IsSuccess.ShouldBeTrue();
        OrganizationTypes.Register(builder, NullLoggerFactory.Instance, force: true).IsSuccess.ShouldBeTrue();
        using var host = builder.Build();

        TenantTypes.Initialize(host, NullLoggerFactory.Instance, force: true).Messages.Select(message => message.Code).ShouldContain("TENANTTYPES-60001");
        OrganizationTypes.Initialize(host, NullLoggerFactory.Instance, force: true).Messages.Select(message => message.Code).ShouldContain("ORGTYPES-60001");
    }

    [Fact]
    public void EveryTypeAttachesItsRowsToItsDomainWhenTheHostStarts()
    {
        var builder = Builder();
        new SingleTenantMultitenancyType().Register(builder, NullLoggerFactory.Instance).IsSuccess.ShouldBeTrue();
        TenantTypes.Register(builder, NullLoggerFactory.Instance, force: true).IsSuccess.ShouldBeTrue();
        OrganizationTypes.Register(builder, NullLoggerFactory.Instance, force: true).IsSuccess.ShouldBeTrue();
        using var host = builder.Build();

        var tenants = TenantTypes.Initialize(host, NullLoggerFactory.Instance, force: true);
        var organizations = OrganizationTypes.Initialize(host, NullLoggerFactory.Instance, force: true);

        tenants.IsSuccess.ShouldBeTrue(tenants.CurrentMessage);
        organizations.IsSuccess.ShouldBeTrue(organizations.CurrentMessage);
    }
}
