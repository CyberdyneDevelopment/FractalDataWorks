using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Settings;
using Microsoft.Extensions.DependencyInjection;
using Reqnroll;
using Xunit;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The steps of RunLimitsInForce.feature (FDW-9639): runs admitted as the ETL host admits them (the limits read, then a claim queued on the real scheduler), and
/// passes of the real refresh of the run limits over settings the scenario states.
/// </summary>
[Binding]
internal sealed class RunLimitsInForceSteps : IDisposable
{
    private static readonly Guid Tenant = Guid.Parse("55555555-5555-5555-5555-555555555555");

    private readonly RunLimitSettings _settings = new();
    private readonly EventIdLog<PipelineRunScheduler> _schedulerLog = new();
    private readonly EventIdLog<PipelineRunLimitRefresh> _refreshLog = new();
    private readonly ServiceProvider _services;
    private readonly PipelineRunScheduler _scheduler;
    private readonly PipelineRunLimitRefresh _refresh;
    private readonly List<PipelineRunPlace> _places = [];

    /// <summary>Initializes a new instance of the <see cref="RunLimitsInForceSteps"/> class.</summary>
    public RunLimitsInForceSteps()
    {
        _services = new ServiceCollection()
            .AddScoped<IAuthenticationContextAccessor, AuthenticationContextAccessor>()
            .AddSingleton<IEffectiveSettingsProvider>(_settings)
            .BuildServiceProvider();
        _scheduler = new PipelineRunScheduler(TimeProvider.System, _schedulerLog);
        _refresh = new PipelineRunLimitRefresh(_scheduler, _services.GetRequiredService<IServiceScopeFactory>(), TimeSpan.FromMinutes(1), TimeProvider.System, _refreshLog);
    }

    [Given("the settings state a server limit of {int} and a tenant limit of {int}")]
    public void TheSettingsStateTheLimits(int server, int tenant)
    {
        _settings.ServerLimit = server;
        _settings.TenantLimit = tenant;
    }

    [When("the settings state a server limit of {int}")]
    public void TheSettingsStateAServerLimit(int server) => _settings.ServerLimit = server;

    [When("the settings state a tenant limit of {int}")]
    public void TheSettingsStateATenantLimit(int tenant) => _settings.TenantLimit = tenant;

    [When("the settings state no server limit")]
    public void TheSettingsStateNoServerLimit() => _settings.ServerLimit = null;

    [Given("{int} runs of the tenant are admitted")]
    public async Task RunsAreAdmitted(int runs)
    {
        for (var run = 0; run < runs; run++)
        {
            var limits = await PipelineRunLimits.Read(_settings, Tenant, Microsoft.Extensions.Logging.Abstractions.NullLogger<RunLimitsInForceSteps>.Instance, TestContext.Current.CancellationToken);
            var read = Assert.IsType<PipelineRunLimitValues>(limits.ShouldHaveSucceeded());
            var identity = new PipelineRunIdentity(Guid.NewGuid(), Guid.NewGuid(), $"Pipeline {run}", Tenant);
            _places.Add(_scheduler.Queue(new PipelineRunClaim(identity, read.PerServer, read.PerTenant, null)));
        }
    }

    [When("the refresh of the run limits passes")]
    public Task TheRefreshPasses() => _refresh.Refresh(TestContext.Current.CancellationToken);

    [When("a run in flight ends")]
    public void ARunInFlightEnds()
    {
        var ending = _places.First(place => place.StartedAt is not null);
        _places.Remove(ending);
        _scheduler.Release(ending);
    }

    [Then("{int} run(s) is/are in flight and {int} wait")]
    public void RunsAreInFlight(int running, int waiting)
    {
        Assert.Equal(running, _scheduler.Running);
        Assert.Equal(waiting, _scheduler.Waiting);
    }

    [Then("the scheduler said once that the limits changed")]
    public void TheSchedulerSaidTheLimitsChanged() => Assert.Equal(1, _schedulerLog.CountOf(20994));

    [Then("the refresh said once that the limits could not be read")]
    public void TheRefreshSaidTheLimitsWereUnread() => Assert.Equal(1, _refreshLog.CountOf(70994));

    [Then("the settings were read {int} times")]
    public void TheSettingsWereRead(int reads) => Assert.Equal(reads, _settings.Reads);

    /// <inheritdoc />
    public void Dispose()
    {
        _refresh.Dispose();
        _services.Dispose();
    }
}
