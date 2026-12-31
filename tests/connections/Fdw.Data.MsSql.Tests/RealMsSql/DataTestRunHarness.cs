using Fdw.Services.Connections.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Data;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.DataTests;
using Fdw.Services.DataTests.Configuration;
using Fdw.Services.DataTests.Runs;
using Fdw.Testing.DataTests;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>
/// A data test run service over a scratch database: the real suite providers and execution tracker, a caller of one tenant, and data sets
/// of which only "Orders" exists. Shared by the run tests and the Gherkin scenarios.
/// </summary>
internal sealed class DataTestRunHarness(DataTestSuiteDatabaseFixture fixture)
{
    public const string Trigger = "Test";

    // Only a hang takes this long; a slow machine does not.
    private static readonly TimeSpan HangLimit = TimeSpan.FromMinutes(5);

    private readonly RunHostLog _hostLog = new();

    public Guid Tenant { get; } = Guid.CreateVersion7();

    public DataTestRunControl Control { get; } = new();

    public DataTestRunHost? Host { get; private set; }

    public static void Succeeds(Result result)
        => result.IsSuccess.ShouldBeTrue(string.Join(" | ", result.Messages.Select(message => message.Message)));

    // Why not Succeeds(result.WithoutValue()): a None would pass as a success, and every read these tests check must find what it asked for.
    public static void Succeeds<T>(Result<T> result)
        => result.IsSuccess.ShouldBeTrue(string.Join(" | ", result.Messages.Select(message => message.Message)));

    /// <summary>The report of a run that has ended. Fails when the host is done with the run and its record is not ended, and when the run hangs.</summary>
    public async Task<DataTestRunReport> Ended(IDataTestRuns runs, Guid runId)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        limit.CancelAfter(HangLimit);
        DataTestRunReport? last = null;
        try
        {
            while (true)
            {
                // Asked before the read: the host lets go of a run after it wrote the run's end.
                var isHeld = Control.Holds(runId);
                var read = await runs.Read(runId, limit.Token);
                Succeeds(read);
                last = read.ShouldHaveSucceeded();
                if (last.CompletedAt is not null)
                    return last;

                isHeld.ShouldBeTrue($"the host is done with run {runId}, and its record reads {Progress(last)}. The host logged: {_hostLog}");
                await Task.Delay(TimeSpan.FromMilliseconds(100), limit.Token);
            }
        }
        catch (OperationCanceledException) when (!TestContext.Current.CancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"Run {runId} did not end in {HangLimit}; its record reads {Progress(last)}. The host logged: {_hostLog}");
        }
    }

    private static string Progress(DataTestRunReport? report)
        => report is null
            ? "nothing"
            : $"{report.State.Name} [{string.Join(", ", report.Scenarios.Select(scenario => $"{scenario.State.Name}, {scenario.Steps.Count} steps"))}]";

    private async Task<SqlServerConfigurationGateway> Gateway()
    {
        fixture.RequireDatabase();
        return new SqlServerConfigurationGateway(await fixture.Store(), fixture.Open);
    }

    public async Task<DataTestSuiteConfigurationProvider> Suites()
    {
        var gateway = await Gateway();
        var suites = new DataTestSuiteConfigurationProvider(
            NullLogger<DataTestSuiteConfigurationProvider>.Instance, gateway, DataTestSuiteDatabaseFixture.StoreName, DataTestSuiteDatabaseFixture.Schema, "DataTestSuite");
        suites.Register("DataTestSuite", new DataTestSuiteImplementationConfigurationProvider(
            NullLogger<DataTestSuiteImplementationConfigurationProvider>.Instance,
            gateway,
            DataTestSuiteDatabaseFixture.StoreName,
            DataTestSuiteDatabaseFixture.Schema,
            "DataTestSuiteConfiguration"));
        return suites;
    }

    public async Task<string> Save(string text)
    {
        var suite = new DataTestSuiteImplementationConfiguration
        {
            Name = $"run-{Guid.CreateVersion7():N}",
            Owner = "dana",
            FeatureText = text,
            Language = "en",
        };
        Succeeds(await (await Suites()).SaveSuite(suite, TestContext.Current.CancellationToken));
        return suite.Name;
    }

    // The data set "Orders" exists and no other does; asked is told each time a step asks for one.
    public Task<DataTestRuns> Runs(Action<string> asked) => Runs(name =>
    {
        asked(name);
        return Task.CompletedTask;
    });

    public async Task<DataTestRuns> Runs(Func<string, Task> asked, Guid? tenant = null, int places = 4)
    {
        var owner = tenant is { } stated ? stated : Tenant;
        var caller = new Mock<IAuthenticationContext>();
        caller.SetupGet(context => context.ActiveTenantId).Returns(owner);
        var authentication = new Mock<IAuthenticationContextAccessor>();
        authentication.SetupGet(accessor => accessor.Current).Returns(caller.Object);

        var scopes = new Mock<IExecutionTenantScopes>();
        scopes.Setup(s => s.ToReadItems(It.IsAny<IAuthenticationContext?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ExecutionTenantScope>.Succeeded(ExecutionTenantScope.Only(owner)));
        scopes.Setup(s => s.ToChangeItems(It.IsAny<IAuthenticationContext?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ExecutionTenantScope>.Succeeded(ExecutionTenantScope.Only(owner)));

        var tracker = new ExecutionTrackingService(
            RunRecordGateway(await Gateway()), NullLoggerFactory.Instance, authentication.Object, scopes.Object,
            DataTestSuiteDatabaseFixture.StoreName, eventAttempts: 3);

        var dataSets = new Mock<IDataSetConfigurationProvider>();
        dataSets.Setup(d => d.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(async (string name, CancellationToken _) =>
            {
                await asked(name);
                // A name the store does not hold is a None, as the provider answers it.
                return string.Equals(name, "Orders", StringComparison.Ordinal)
                    ? Result<IDataSetImplementationConfiguration>.Succeeded(Mock.Of<IDataSetImplementationConfiguration>())
                    : Result<IDataSetImplementationConfiguration>.NoValue();
            });

        // A submitted run takes its service from a scope of its own; here every scope hands back the one instance.
        DataTestRuns? runs = null;
        var services = new ServiceCollection();
        services.AddScoped(_ => runs!);
        Host = new DataTestRunHost(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), places, _hostLog);

        runs = new DataTestRuns(
            await Suites(), tracker, Control, Host,
            new DataTestRunContext(Mock.Of<IDataGateway>(), dataSets.Object, Mock.Of<IConnectionConfigurationProvider>(), TimeProvider.System),
            authentication.Object);
        return runs;
    }

    // The tracker asks the data gateway; this one hands each call to the real SQL Server, and keeps a write it is given alone.
    private static IDataGatewayProvider RunRecordGateway(SqlServerConfigurationGateway sql)
    {
        var gateway = new Mock<IDataGateway>(MockBehavior.Strict);
        gateway.Setup(g => g.Execute<IEnumerable<ExecutionItem>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Returns((IDataCommand command, DataStoreTarget target, CancellationToken token) => sql.Execute<IEnumerable<ExecutionItem>>(command, target, token));
        gateway.Setup(g => g.Execute<IEnumerable<ExecutionEvent>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Returns((IDataCommand command, DataStoreTarget target, CancellationToken token) => sql.Execute<IEnumerable<ExecutionEvent>>(command, target, token));
        gateway.Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Returns(async (IDataCommand command, DataStoreTarget target, CancellationToken token) =>
            {
                await using var unit = (await sql.BeginTransaction(DataTestSuiteDatabaseFixture.StoreName, token)).ShouldHaveSucceeded();
                var written = await unit.Execute<int>(command, target, token);
                if (written.IsSuccess)
                    await unit.Commit(token);
                return written;
            });
        gateway.Setup(g => g.BeginTransaction(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string name, CancellationToken token) => sql.BeginTransaction(name, token));

        var provider = new Mock<IDataGatewayProvider>();
        provider.Setup(p => p.ByName(It.IsAny<string>())).Returns(gateway.Object);
        return provider.Object;
    }
}
