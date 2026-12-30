using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Apps.Configuration;
using Fdw.Services.Apps.Endpoints;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Apps.Tests;

/// <summary>What the app routes ask of the caller and of the app domain (FDW-9994).</summary>
public sealed class AppEndpointTests
{
    private static readonly Guid PortalId = Guid.Parse("00000000-0000-0000-0000-0000000000a1");

    private sealed class ListProbe(IAppConfigurationProvider apps) : ListAppsEndpointBase(NullLogger<ListAppsEndpointBase>.Instance, apps)
    {
        public string AskedPolicy => ReadPolicy;
    }

    private sealed class TypesProbe() : ListAppTypesEndpointBase(NullLogger<ListAppTypesEndpointBase>.Instance)
    {
        public string AskedPolicy => ReadPolicy;

        public Task<Result<List<AppTypeResponse>>> Load(CancellationToken ct) => LoadItems(ct);
    }

    private sealed class GetProbe(IAppConfigurationProvider apps) : GetAppEndpointBase(NullLogger<GetAppEndpointBase>.Instance, apps)
    {
        public string AskedPolicy => ReadPolicy;

        public Task<Result<AppResponse?>> Find(string name, CancellationToken ct) => FindByIdentifier(new AppNameRequest { Name = name }, ct);
    }

    private sealed class CreateProbe(IAppConfigurationProvider apps) : CreateAppEndpointBase(NullLogger<CreateAppEndpointBase>.Instance, apps)
    {
        public string AskedPolicy => WritePolicy;

        public Task<Result> Validate(CreateAppRequest request, CancellationToken ct) => ValidateCreate(request, ct);

        public Task<Result<AppResponse>> Make(CreateAppRequest request, CancellationToken ct) => Create(request, ct);
    }

    private sealed class UpdateProbe(IAppConfigurationProvider apps) : UpdateAppEndpointBase(NullLogger<UpdateAppEndpointBase>.Instance, apps)
    {
        public string AskedPolicy => WritePolicy;

        public async Task<Result<AppResponse>> Change(UpdateAppRequest request, CancellationToken ct)
            => await Update(request, (await FindForUpdate(request, ct)).ShouldHaveSucceeded().ShouldNotBeNull(), ct);
    }

    private sealed class DeleteProbe(IAppConfigurationProvider apps) : DeleteAppEndpointBase(NullLogger<DeleteAppEndpointBase>.Instance, apps)
    {
        public string AskedPolicy => DeletePolicy;

        public Task<Result<bool>> Exists(string name, CancellationToken ct) => CheckExistsForDelete(new AppNameRequest { Name = name }, ct);

        public Task<Result> Remove(string name, CancellationToken ct) => Delete(new AppNameRequest { Name = name }, ct);
    }

    private static AppImplementationConfiguration Portal() => new()
    {
        Id = PortalId,
        Domain = "App",
        Implementation = "DataPortal",
        Name = "Portal",
        Slug = "data-portal",
        DisplayName = "Data Portal",
        Services = [new() { ServiceName = "DataSet", Ordinal = 1 }, new() { ServiceName = "Workspace", Ordinal = 0 }],
    };

    private static Mock<IAppConfigurationProvider> Apps(Result<IAppImplementationConfiguration> answer)
    {
        var apps = new Mock<IAppConfigurationProvider>(MockBehavior.Strict);
        apps.Setup(provider => provider.Get(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(answer);
        apps.Setup(provider => provider.Get(PortalId, It.IsAny<CancellationToken>())).ReturnsAsync(answer);
        return apps;
    }

    private static Mock<IAppConfigurationProvider> Holding(IAppImplementationConfiguration app)
        => Apps(Result<IAppImplementationConfiguration>.Succeeded(app));

    private static Mock<IAppConfigurationProvider> Empty()
        => Apps(Result<IAppImplementationConfiguration>.NoValue());

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void EveryRouteAsksForThePermissionOfWhatItDoes()
    {
        var apps = Empty().Object;

        new ListProbe(apps).AskedPolicy.ShouldBe("apps:read");
        new TypesProbe().AskedPolicy.ShouldBe("apps:read");
        new GetProbe(apps).AskedPolicy.ShouldBe("apps:read");
        new CreateProbe(apps).AskedPolicy.ShouldBe("apps:write");
        new UpdateProbe(apps).AskedPolicy.ShouldBe("apps:write");
        new DeleteProbe(apps).AskedPolicy.ShouldBe("apps:write");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task TheTypesRouteGivesTheServicesATypeOffers()
    {
        var types = await new TypesProbe().Load(TestContext.Current.CancellationToken);

        types.IsSuccess.ShouldBeTrue();
        types.ShouldHaveSucceeded().ShouldNotBeNull().Single(type => string.Equals(type.Name, "DataPortal", StringComparison.Ordinal)).Services.ShouldBe(AppTypes.ByName("DataPortal").OfferedServices);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task AnAppIsReadWithItsServicesInOrder()
    {
        var found = await new GetProbe(Holding(Portal()).Object).Find("data-portal", TestContext.Current.CancellationToken);

        var app = found.ShouldHaveSucceeded().ShouldNotBeNull();
        app.Id.ShouldBe(PortalId);
        app.AppType.ShouldBe("DataPortal");
        app.Services.ShouldBe(["Workspace", "DataSet"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task AnAppThatIsNotThereAnswersNoApp()
    {
        var found = await new GetProbe(Empty().Object).Find("nothing", TestContext.Current.CancellationToken);

        found.IsNone.ShouldBeTrue(found.CurrentMessage);
        (await new DeleteProbe(Empty().Object).Exists("nothing", TestContext.Current.CancellationToken)).ShouldHaveSucceeded().ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task ARefusedReadIsPassedUpAndNotAnsweredAsNotThere()
    {
        var refused = Failure.From(new GenericMessage("two apps match"));

        (await new GetProbe(Apps(refused).Object).Find("portal", TestContext.Current.CancellationToken)).CurrentMessage.ShouldBe("two apps match");
        (await new DeleteProbe(Apps(refused).Object).Exists("portal", TestContext.Current.CancellationToken)).CurrentMessage.ShouldBe("two apps match");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Validation")]
    public async Task AnAppOfATypeThePlatformDoesNotHaveIsRefused()
    {
        var request = new CreateAppRequest { Name = "Portal", Slug = "portal", DisplayName = "Portal", AppType = "Nothing", Services = ["DataSet"] };

        var refused = await new CreateProbe(Empty().Object).Validate(request, TestContext.Current.CancellationToken);

        refused.IsFailure.ShouldBeTrue();
        refused.CurrentMessage.ShouldNotBeNull().ShouldContain("'Nothing' is not an app type");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task ACreatedAppKeepsItsServicesInTheOrderOfTheRequest()
    {
        AppImplementationConfiguration? written = null;
        var apps = Holding(Portal());
        apps.Setup(provider => provider.Create(It.IsAny<AppImplementationConfiguration>(), "App", "DataPortal", "Portal", It.IsAny<CancellationToken>()))
            .Callback((AppImplementationConfiguration app, string _, string _, string _, CancellationToken _) => written = app)
            .ReturnsAsync(Result.Succeeded());

        var created = await new CreateProbe(apps.Object).Make(
            new CreateAppRequest { Name = "Portal", Slug = "data-portal", DisplayName = "Data Portal", AppType = "DataPortal", Services = ["Workspace", "DataSet"] },
            TestContext.Current.CancellationToken);

        created.IsSuccess.ShouldBeTrue();
        written.ShouldNotBeNull().Services.Select(service => (service.ServiceName, service.Ordinal)).ShouldBe([("Workspace", 0), ("DataSet", 1)]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Regression")]
    public async Task AChangeFoundByTheSlugKeepsTheAppsNameAndWhatTheRequestLeavesOut()
    {
        var stored = Portal();
        var apps = Holding(stored);
        apps.Setup(provider => provider.Update<IAppImplementationConfiguration>(stored, "App", "DataPortal", "Portal", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded());

        var changed = await new UpdateProbe(apps.Object).Change(
            new UpdateAppRequest { Name = "data-portal", DisplayName = "The Portal" }, TestContext.Current.CancellationToken);

        var app = changed.ShouldHaveSucceeded().ShouldNotBeNull();
        app.Name.ShouldBe("Portal");
        app.Slug.ShouldBe("data-portal");
        app.DisplayName.ShouldBe("The Portal");
        app.Services.ShouldBe(["Workspace", "DataSet"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Regression")]
    public async Task AnAppFoundByTheSlugIsDeletedByItsId()
    {
        var apps = Holding(Portal());
        apps.Setup(provider => provider.Delete(PortalId, It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());

        (await new DeleteProbe(apps.Object).Remove("data-portal", TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();

        apps.Verify(provider => provider.Delete(PortalId, It.IsAny<CancellationToken>()), Times.Once);
    }
}
