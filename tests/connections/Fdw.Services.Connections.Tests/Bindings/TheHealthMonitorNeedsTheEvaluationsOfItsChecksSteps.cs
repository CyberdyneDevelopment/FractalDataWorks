using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Fdw.Services.Data;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Multitenancy.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Reqnroll;

namespace Fdw.Services.Connections.Tests.Bindings;

/// <summary>The steps of TheHealthMonitorNeedsTheEvaluationsOfItsChecks.feature (FDW-9498): the connection domain's Initialize refuses a host that runs the health monitor without the evaluations of connection checks.</summary>
[Binding]
internal sealed class TheHealthMonitorNeedsTheEvaluationsOfItsChecksSteps : IDisposable
{
    // The collections are static; Force runs each phase again for this host.
    private const bool Force = true;

    // The switch as the scenario found it, put back when the scenario ends.
    private readonly bool _monitorRunsBefore = ConnectionTypes.HealthMonitorRuns;
    private HostApplicationBuilder? _builder;
    private IHost? _host;
    private IGenericResult<IHost>? _initialized;

    [Given("a host that registers the connection domain, the cross-tenant change policy and the descriptions services")]
    public void GivenAHost()
    {
        _builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        _builder.Services.AddSingleton<IConfigurationGatewayProvider>(new ConfigurationGatewayProvider());
        _builder.Services.AddSingleton<Fdw.Services.Connections.Abstractions.IConnectionPurposeGate>(new PurposeGateDouble());
        _builder.Services.AddSingleton<ICrossTenantChangePolicy>(new PermitEverything());
        _builder.Services.AddSingleton(new Mock<IDescriptionWriter>(MockBehavior.Strict).Object);
        var queries = new Mock<IDescriptionQueries>(MockBehavior.Strict);
        queries.Setup(q => q.DeclaredBeside(It.IsAny<string>(), "Connection")).Returns(GenericResult.Success());
        _builder.Services.AddSingleton(queries.Object);
    }

    [Given("the host registers the evaluations of connection checks")]
    public void GivenTheEvaluations() => Builder().Services.AddSingleton(new Mock<IEvaluations<ConnectionCheck>>(MockBehavior.Strict).Object);

    [Given("the host does not run the health monitor")]
    public static void GivenNoMonitor() => ConnectionTypes.HealthMonitorRuns = false;

    [When("the connection domain initializes")]
    public void WhenItInitializes()
    {
        Assert.True(ConnectionTypes.Configure(Builder(), NullLoggerFactory.Instance, Force).IsSuccess);
        Assert.True(ConnectionTypes.Register(Builder(), NullLoggerFactory.Instance, Force).IsSuccess);
        _host = Builder().Build();
        _initialized = ConnectionTypes.Initialize(_host, NullLoggerFactory.Instance, Force);
    }

    [Then("the host is refused with the code {string}, which says {string}")]
    public void ThenRefused(string code, string says)
    {
        var initialized = Initialized();
        Assert.True(initialized.IsFailure);
        var refused = Assert.Single(initialized.Messages);
        Assert.Equal(code, refused.Code);
        Assert.Contains(says, refused.Message, StringComparison.Ordinal);
    }

    [Then("the host initializes")]
    public void ThenInitializes()
    {
        var initialized = Initialized();
        Assert.True(initialized.IsSuccess, initialized.CurrentMessage);
    }

    public void Dispose()
    {
        ConnectionTypes.HealthMonitorRuns = _monitorRunsBefore;
        _host?.Dispose();
    }

    private HostApplicationBuilder Builder() => _builder is { } builder ? builder : throw new InvalidOperationException("The scenario has no host; its first Given makes it.");

    private IGenericResult<IHost> Initialized() => _initialized is { } initialized ? initialized : throw new InvalidOperationException("The connection domain has not initialized; the scenario's When does it.");

    private sealed class PermitEverything : ICrossTenantChangePolicy
    {
        public Task<IGenericResult> Permit(string changeName, Guid ownerTenantId, Guid? actorTenantId, CancellationToken cancellationToken = default)
            => Task.FromResult(GenericResult.Success());
    }
}
