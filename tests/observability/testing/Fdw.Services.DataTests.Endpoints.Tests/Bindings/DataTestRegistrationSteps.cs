using Fdw.Services.Connections.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.DataTests.Runs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Shouldly;

namespace Fdw.Services.DataTests.Endpoints.Tests.Bindings;

/// <summary>The steps of DataTestRegistration.feature (FDW-9927): the real registration on a host builder, over stand-ins of what it asks for.</summary>
[Binding]
internal sealed class DataTestRegistrationSteps
{
    private readonly HostApplicationBuilder _builder = Host.CreateApplicationBuilder();
    private Result? _registered;

    [Given("a host that registers data tests")]
    public void AHostThatRegisters()
    {
        Register();
        _registered.ShouldNotBeNull().IsSuccess.ShouldBeTrue();
    }

    [Given("the setting of data test runs at once is {string}")]
    public void TheSettingIs(string stated) => _builder.Configuration["Testing:DataTestRuns:MaxRunsAtOnce"] = stated;

    [When("the host registers data tests")]
    public void Register()
        => _registered = new DefaultDataTestServiceType().Register(_builder, NullLoggerFactory.Instance).WithoutValue();

    [Then("a request's scope resolves the run service")]
    public void AScopeResolvesTheRunService()
    {
        using var provider = Provider();
        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<IDataTestRuns>().ShouldBeOfType<DataTestRuns>();
    }

    [Then("the host runs the service that carries submitted runs")]
    public void TheHostCarriesRuns()
    {
        using var provider = Provider();
        provider.GetServices<IHostedService>().ShouldContain(provider.GetRequiredService<DataTestRunHost>());
    }

    [Then("the registration is refused")]
    public void TheRegistrationIsRefused() => _registered.ShouldNotBeNull().IsFailure.ShouldBeTrue();

    private ServiceProvider Provider()
    {
        _builder.Services.AddSingleton(Mock.Of<IConfigurationGatewayProvider>());
        _builder.Services.AddSingleton(Mock.Of<IExecutionTracker>());
        // A host registers the gateway provider and no gateway, so only the provider is offered here.
        _builder.Services.AddSingleton(Mock.Of<IDataGatewayProvider>(gateways => gateways.ByName(DataGatewayNames.Main) == Mock.Of<IDataGateway>()));
        _builder.Services.AddSingleton(Mock.Of<IDataSetConfigurationProvider>());
        _builder.Services.AddSingleton(Mock.Of<IConnectionConfigurationProvider>());
        _builder.Services.AddSingleton(Mock.Of<IAuthenticationContextAccessor>());
        return _builder.Services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }
}
