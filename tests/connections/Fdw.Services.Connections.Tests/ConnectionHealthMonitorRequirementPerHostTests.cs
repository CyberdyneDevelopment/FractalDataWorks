using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Data;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Multitenancy.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Connections.Tests;

/// <summary>
/// FDW-9929: what the connection domain's Initialize asks for is what the host being initialized registered. Another host registered in the same process, whichever of the
/// two registered last or initializes first, changes nothing: the answer does not depend on when tests run.
/// </summary>
[Collection(nameof(ConnectionTypesStaticStateCollection))]
public sealed class ConnectionHealthMonitorRequirementPerHostTests : IDisposable
{
    private const bool Force = true;

    // The switch as the test found it, put back when it ends.
    private readonly bool _monitorRunsBefore = ConnectionTypes.HealthMonitorRuns;

    public void Dispose() => ConnectionTypes.HealthMonitorRuns = _monitorRunsBefore;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public void WhatInitializeAsksForIsWhatTheHostItselfRegisteredWhicheverHostRegisteredLastOrInitializesFirst(bool theHostWithTheMonitorInitializesFirst)
    {
        // The host without the monitor registers last, which is what a flag set by the last Register in the process would follow.
        using var withMonitor = Registered(monitorRuns: true);
        using var withoutMonitor = Registered(monitorRuns: false);

        IGenericResult<IHost> refused;
        IGenericResult<IHost> initialized;
        if (theHostWithTheMonitorInitializesFirst)
        {
            refused = ConnectionTypes.Initialize(withMonitor, NullLoggerFactory.Instance, Force);
            initialized = ConnectionTypes.Initialize(withoutMonitor, NullLoggerFactory.Instance, Force);
        }
        else
        {
            initialized = ConnectionTypes.Initialize(withoutMonitor, NullLoggerFactory.Instance, Force);
            refused = ConnectionTypes.Initialize(withMonitor, NullLoggerFactory.Instance, Force);
        }

        refused.IsFailure.ShouldBeTrue();
        refused.Messages.Single().Code.ShouldBe("CONNECTIONS-60392");
        initialized.IsSuccess.ShouldBeTrue(initialized.CurrentMessage);
    }

    // A host that registers the connection domain, the cross-tenant change policy and the descriptions services, with the monitor as stated, and no evaluations.
    private static IHost Registered(bool monitorRuns)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Services.AddSingleton<IConfigurationGatewayProvider>(new ConfigurationGatewayProvider());
        builder.Services.AddSingleton<Fdw.Services.Connections.Abstractions.IConnectionPurposeGate>(new PurposeGateDouble());
        builder.Services.AddSingleton<ICrossTenantChangePolicy>(new PermitEverything());
        builder.Services.AddSingleton(new Mock<IDescriptionWriter>(MockBehavior.Strict).Object);
        var queries = new Mock<IDescriptionQueries>(MockBehavior.Strict);
        queries.Setup(q => q.DeclaredBeside(It.IsAny<string>(), "Connection")).Returns(GenericResult.Success());
        builder.Services.AddSingleton(queries.Object);

        ConnectionTypes.HealthMonitorRuns = monitorRuns;
        ConnectionTypes.Configure(builder, NullLoggerFactory.Instance, Force).IsSuccess.ShouldBeTrue();
        ConnectionTypes.Register(builder, NullLoggerFactory.Instance, Force).IsSuccess.ShouldBeTrue();
        return builder.Build();
    }

    private sealed class PermitEverything : ICrossTenantChangePolicy
    {
        public Task<IGenericResult> Permit(string changeName, Guid ownerTenantId, Guid? actorTenantId, CancellationToken cancellationToken = default)
            => Task.FromResult(GenericResult.Success());
    }
}
