using System.Linq;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Apps.Tests;

/// <summary>The app types a host knows, and what the collection registers for them (FDW-9993).</summary>
public sealed class AppTypesTests
{
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public void TheDataPortalOffersTheDataManagementServices()
        => AppTypes.ByName("DataPortal").OfferedServices
            .ShouldBe(["Workspace", "Connection", "DataStore", "DataSet", "Pipeline", "Calculation", "Schedule", "Quality", "Tag"]);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public void EveryServiceTheDataPortalOffersIsOneAnAppCanBeMadeOf()
        => AppTypes.ByName("DataPortal").OfferedServices
            .ShouldAllBe(service => !ReferenceEquals(AppServices.ByName(service), AppServices.NotFound));

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public void TheAppsListsAreWalkedByASave()
    {
        var lists = ConfigurationChildCommands.Check(typeof(Configuration.AppImplementationConfiguration), "App", "DataPortal", NullLogger<AppTypesTests>.Instance);

        lists.IsSuccess.ShouldBeTrue(string.Join(" | ", lists.Messages.Select(message => message.Message)));
        lists.ShouldHaveSucceeded().ShouldNotBeNull().Count.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public void AHostGetsOneProviderOfApps()
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Services.AddLogging();
        builder.Services.AddSingleton(new Mock<IConfigurationGatewayProvider>().Object);

        AppTypes.Register(builder, NullLoggerFactory.Instance, force: true).IsSuccess.ShouldBeTrue();
        AppTypes.Register(builder, NullLoggerFactory.Instance, force: true).IsSuccess.ShouldBeTrue();

        using var host = builder.Build();
        host.Services.GetRequiredService<IAppConfigurationProvider>().ShouldBeSameAs(host.Services.GetRequiredService<AppConfigurationProvider>());

        // Initialize builds the provider and stops the host when a type could not be attached to it.
        var initialized = AppTypes.Initialize(host, NullLoggerFactory.Instance, force: true);
        initialized.IsSuccess.ShouldBeTrue(string.Join(" | ", initialized.Messages.Select(message => message.Message)));
    }
}
