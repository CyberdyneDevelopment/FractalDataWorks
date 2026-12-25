using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions.Creation;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Workspaces;
using Fdw.Services.Descriptions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;
using Fdw.Tests.Workspaces;

namespace Fdw.Services.Tests.Workspaces;

/// <summary>
/// FDW-4556: the workspaces package registers what it does from its own service type, so a host that references it and serves no workspace endpoint makes the workspace an
/// organization asks for. A host without the package has no maker, and such a request is refused before anything is written (FDW-4178).
/// </summary>
public sealed class DefaultWorkspaceServiceTypeTests
{
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task AHostWithThePackageAndNoWorkspaceEndpointMakesTheWorkspaceAnOrganizationAsksFor()
    {
        var workspaces = new Mock<IWorkspaceConfigurationProvider>();
        var permissions = new Mock<IWorkspacePermissions>();
        IWorkspaceImplementationConfiguration? saved = null;
        workspaces
            .Setup(w => w.Create(It.IsAny<IWorkspaceImplementationConfiguration>(), "Workspace", WorkspaceConfigurationProvider.ImplementationName, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((IWorkspaceImplementationConfiguration workspace, string _, string _, string _, CancellationToken _) => saved = workspace)
            .ReturnsAsync(GenericResult.Success());
        permissions.Setup(p => p.Create(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        Doubles(builder.Services);
        builder.Services.AddSingleton(workspaces.Object);
        builder.Services.AddScoped(_ => permissions.Object);
        builder.Services.AddSingleton(WorkspaceTemplateDoubles.Reading(WorkspaceTemplateDoubles.Template("Data", isDefault: true)));
        new DefaultWorkspaceServiceType().Register(builder, NullLoggerFactory.Instance).IsSuccess.ShouldBeTrue();
        var request = new NewOrganization(Guid.NewGuid(), "Beta", "beta", new NewOrganizationWorkspace(Guid.NewGuid())) { DefaultWorkspaceId = Guid.NewGuid() };

        using var provider = builder.Services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var maker = scope.ServiceProvider.GetServices<ICreatedWith<NewOrganization>>().ShouldHaveSingleItem();
        maker.Part.ShouldBe(OrganizationParts.DefaultWorkspace);
        var made = await maker.Make(request, Guid.NewGuid(), TestContext.Current.CancellationToken);

        made.IsSuccess.ShouldBeTrue(made.CurrentMessage);
        saved.ShouldNotBeNull().Name.ShouldBe("Beta");
        permissions.Verify(p => p.Create(request.DefaultWorkspaceId!.Value, "Beta", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public void ARegistrationRunTwiceLeavesOneProviderAndOneMaker()
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        Doubles(builder.Services);
        var option = new DefaultWorkspaceServiceType();

        option.Register(builder, NullLoggerFactory.Instance).IsSuccess.ShouldBeTrue();
        option.Register(builder, NullLoggerFactory.Instance).IsSuccess.ShouldBeTrue();

        using var provider = builder.Services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<IWorkspaceConfigurationProvider>()
            .ShouldBeSameAs(scope.ServiceProvider.GetRequiredService<WorkspaceConfigurationProvider>());
        scope.ServiceProvider.GetRequiredService<IWorkspacePermissions>().ShouldBeOfType<WorkspacePermissions>();
        scope.ServiceProvider.GetServices<ICreatedWith<NewWorkspace>>().ShouldHaveSingleItem();
        scope.ServiceProvider.GetServices<ICreatedWith<NewOrganization>>().ShouldHaveSingleItem();
    }

    // FDW-6346: nothing registered the access policy, so a service that took it (the data configuration rule service) failed the host build. The package registers it, scoped.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public void ThePackageRegistersTheWorkspaceAccessPolicyScopedAndItBuildsWithValidationOn()
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        Doubles(builder.Services);
        builder.Services.AddSingleton(Mock.Of<IRoleConfigurationProvider>());
        builder.Services.AddSingleton(Mock.Of<IDataSetConfigurationProvider>());

        new DefaultWorkspaceServiceType().Register(builder, NullLoggerFactory.Instance).IsSuccess.ShouldBeTrue();

        var descriptor = builder.Services.Single(d => d.ServiceType == typeof(IWorkspaceAccessPolicy));
        descriptor.Lifetime.ShouldBe(ServiceLifetime.Scoped);
        descriptor.ImplementationType.ShouldBe(typeof(WorkspaceAccessPolicy));
        using var provider = builder.Services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<IWorkspaceAccessPolicy>().ShouldBeOfType<WorkspaceAccessPolicy>();
    }

    // FDW-9122: the open-question and discussion services and the note providers they read through, and the workspace read service, were registered only by the reference
    // workspace endpoints. A host that registers the workspaces package and serves none of them resolves each from the service type alone.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public void AHostWithThePackageAndNoWorkspaceEndpointResolvesTheNoteProvidersAndTheServicesThatReadThroughThem()
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        Doubles(builder.Services);
        builder.Services.AddSingleton(Mock.Of<IRoleConfigurationProvider>());
        builder.Services.AddSingleton(Mock.Of<IDataSetConfigurationProvider>());
        builder.Services.AddSingleton(Mock.Of<IDataSetVariationConfigurationProvider>());
        builder.Services.AddScoped(_ => Mock.Of<IWorkspaceAccessPolicy>());

        new DefaultWorkspaceServiceType().Register(builder, NullLoggerFactory.Instance).IsSuccess.ShouldBeTrue();

        using var provider = builder.Services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<INoteConfigurationProvider>().ShouldBeSameAs(scope.ServiceProvider.GetRequiredService<NoteConfigurationProvider>());
        scope.ServiceProvider.GetRequiredService<INoteImplementationConfigurationProvider>().ShouldNotBeNull();
        scope.ServiceProvider.GetRequiredService<IWorkspaceOpenQuestions>().ShouldBeOfType<WorkspaceOpenQuestions>();
        scope.ServiceProvider.GetRequiredService<IWorkspaceReadService>().ShouldBeOfType<WorkspaceReadService>();
        builder.Services.Single(d => d.ServiceType == typeof(IWorkspaceOpenQuestions)).Lifetime.ShouldBe(ServiceLifetime.Scoped);
        builder.Services.Single(d => d.ServiceType == typeof(IWorkspaceDiscussionReader)).Lifetime.ShouldBe(ServiceLifetime.Scoped);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public void ARegistrationThatTheHostMadeBeforeTheServiceTypeIsKept()
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        Doubles(builder.Services);
        var hosts = Mock.Of<IWorkspaceOpenQuestions>();
        builder.Services.AddScoped(_ => hosts);

        new DefaultWorkspaceServiceType().Register(builder, NullLoggerFactory.Instance).IsSuccess.ShouldBeTrue();

        using var provider = builder.Services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<IWorkspaceOpenQuestions>().ShouldBeSameAs(hosts);
    }

    // What a host holds besides the workspaces package: the gateway provider, the authorization providers, the ambient authentication context and the
    // descriptions writer and query parts the workspace provider describes and searches each workspace with (FDW-6208, FDW-8146).
    private static void Doubles(IServiceCollection services)
    {
        services.AddLogging();
        // Strict: these tests resolve the workspace provider and never describe or read, so any call to either is a fault of the test.
        services.AddSingleton(new Mock<IDescriptionWriter>(MockBehavior.Strict).Object);
        services.AddSingleton(new Mock<IDescriptionQueries>(MockBehavior.Strict).Object);
        services.AddSingleton(Mock.Of<IConfigurationGatewayProvider>());
        services.AddSingleton(Mock.Of<IPermissionConfigurationProvider>());
        services.AddSingleton(Mock.Of<IRolePermissionConfigurationProvider>());
        services.AddSingleton(Mock.Of<IAuthenticationContextAccessor>());
        services.AddSingleton(WorkspaceTemplateDoubles.Limit(null));
    }
}
