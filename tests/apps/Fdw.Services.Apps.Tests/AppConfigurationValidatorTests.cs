using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Services.Apps.Configuration;
using Fdw.Validation.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Apps.Tests;

/// <summary>What an app states before it is written (FDW-9993), asked through the runner a save asks.</summary>
public sealed class AppConfigurationValidatorTests
{
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void AcceptsAnAppThatStatesEverything()
        => Refusal(App()).ShouldBeEmpty();

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    [InlineData("a")]
    [InlineData("portal2")]
    [InlineData("data-portal")]
    [InlineData("the-2nd-portal")]
    public void AcceptsASlugOfLowerCaseWordsJoinedByHyphens(string slug)
    {
        var app = App();
        app.Slug = slug;

        Refusal(app).ShouldBeEmpty();
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    [InlineData("Data-Portal")]
    [InlineData("data portal")]
    [InlineData("data_portal")]
    [InlineData("-data")]
    [InlineData("data-")]
    [InlineData("data--portal")]
    [InlineData("data/portal")]
    [InlineData("données")]
    [InlineData("data-portal\n")]
    public void RefusesASlugAnAddressCannotCarry(string slug)
    {
        var app = App();
        app.Slug = slug;

        Refusal(app).ShouldContain("is not lower-case words of letters and digits joined by hyphens");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void RefusesAnAppWithNoName()
    {
        var app = App();
        app.Name = string.Empty;

        Refusal(app).ShouldContain("Name is required");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void RefusesAnAppWithNoDisplayName()
    {
        var app = App();
        app.DisplayName = string.Empty;

        Refusal(app).ShouldContain("DisplayName is required");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void RefusesAnAppWithNoSlug()
    {
        var app = App();
        app.Slug = string.Empty;

        Refusal(app).ShouldContain("Slug is required");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void RefusesAnAppWithNoService()
        => Refusal(App([])).ShouldContain("An app states at least one service");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void RefusesTheSameServiceTwice()
        => Refusal(App(["DataSet", "Tag", "DataSet"])).ShouldContain("An app states each service once");

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public void RefusesTwoServicesInOnePlace()
    {
        var app = App();
        foreach (var service in app.Services)
            service.Ordinal = 0;

        Refusal(app).ShouldContain("Two services of an app cannot have the same place");
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    [InlineData("Payroll")]
    [InlineData("dataset")]
    public void RefusesAServiceThatIsNotOne(string service)
        => Refusal(App(["DataSet", service])).ShouldContain($"'{service}' is not a service an app can be made of");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void RefusesAServiceTheTypeDoesNotOffer()
        => Refusal(App(["DataSet", "Payroll"])).ShouldContain("An app of type 'DataPortal' does not offer the service 'Payroll'");

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public void RefusesAServiceRowWithNoServiceOrBeforeTheFirstPlace()
    {
        Refusal(new AppServiceConfiguration()).ShouldContain("ServiceName is required");
        Refusal(new AppServiceConfiguration { ServiceName = "Tag", Ordinal = -1 }).ShouldContain("from 0");
    }

    private static string Refusal(object configuration)
    {
        var checkedApp = ConfigurationValidatorRunner.Validate(configuration, NullLogger<AppConfigurationValidatorTests>.Instance);
        return checkedApp.IsSuccess ? string.Empty : string.Join(" | ", checkedApp.Messages.Select(message => message.Message));
    }

    private static AppImplementationConfiguration App(IReadOnlyList<string>? services = null) => new()
    {
        Id = Guid.CreateVersion7(),
        Name = "Orders Portal",
        Slug = "orders-portal",
        DisplayName = "Orders",
        Domain = "App",
        Implementation = "DataPortal",
        Services = [.. (services ?? ["Workspace", "DataSet"]).Select((service, place) => new AppServiceConfiguration { ServiceName = service, Ordinal = place })],
    };
}
