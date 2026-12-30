using System;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Buffering;
using Fdw.Services.Connections.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Reqnroll;
using Xunit;

namespace Fdw.Services.Connections.Tests.Bindings;

/// <summary>
/// The steps of ConnectionHealthRecords.feature (FDW-9639): the generated <c>BufferedConnectionHealthRecords</c> registered in the Host scope as the Connections
/// collection registers it, over a health service that keeps what it wrote.
/// </summary>
[Binding]
internal sealed class ConnectionHealthRecordsSteps : IDisposable
{
    private static readonly Guid Connection = Guid.Parse("96390000-0000-0000-0000-0000000000c1");

    private readonly ServiceCollection _services = new();
    private ServiceProvider? _host;

    [Given("the connection health records writer is registered as the host registers it")]
    public void TheWriterIsRegistered()
    {
        _services.AddSingleton<RecordedHealthChecks.History>();
        _services.AddSingleton<IAuthenticationContextAccessor, AuthenticationContextAccessor>();
        _services.AddScoped<IConnectionHealthService, RecordedHealthChecks>();
        BufferedConnectionHealthRecords.Register(
            _services, BufferScopes.Host, new BufferedWriterOptions(FullQueueRules.Refuse, 10, TimeSpan.FromSeconds(5)), provider => new ConnectionHealthRecords(
                provider.GetRequiredService<IConnectionHealthService>(), provider.GetRequiredService<IAuthenticationContextAccessor>()));
        _host = _services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    [When("a test of the connection {string} made in the tenant {string} records that it is healthy")]
    public Task ATestRecords(string name, string tenant)
        => Host.GetRequiredService<IConnectionHealthRecords>().Record(
            new ConnectionHealthCheckEntry(Connection, name, true, 12, null, Guid.Parse(tenant)), TestContext.Current.CancellationToken);

    [When("the host stops")]
    public Task TheHostStops()
        => Assert.Single(Host.GetServices<IHostedService>().OfType<BufferedHostDrain>()).StopAsync(TestContext.Current.CancellationToken);

    [Then("a reader of the connection's health history sees {string} healthy")]
    public async Task AReaderSeesIt(string name)
    {
        await using var scope = Host.CreateAsyncScope();
        var read = await scope.ServiceProvider.GetRequiredService<IConnectionHealthService>().GetHistory(Connection, 20, TestContext.Current.CancellationToken);
        var check = Assert.Single(Assert.IsAssignableFrom<System.Collections.Generic.IReadOnlyList<ConnectionHealthCheckRecord>>(read.ShouldHaveSucceeded()));
        Assert.Equal(name, check.ConnectionName);
        Assert.True(check.IsHealthy);
    }

    [Then("the record was written as the system acting in the tenant {string}")]
    public void WrittenAsTheSystem(string tenant)
    {
        var context = Assert.Single(Host.GetRequiredService<RecordedHealthChecks.History>().WrittenAs);
        Assert.True(Assert.IsAssignableFrom<IAuthenticationContext>(context).IsSystemContext);
        Assert.Equal(Guid.Parse(tenant), context!.ActiveTenantId);
    }

    [Then("the host's writer holds nothing unwritten")]
    public void NothingUnwritten() => Assert.Equal(0, Assert.IsAssignableFrom<IBufferedWriter>(Host.GetRequiredService<IConnectionHealthRecords>()).Unwritten);

    /// <inheritdoc />
    public void Dispose() => _host?.Dispose();

    private ServiceProvider Host => Assert.IsType<ServiceProvider>(_host);
}
