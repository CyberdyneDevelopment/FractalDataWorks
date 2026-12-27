using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Configuration;
using Fdw.Services.Etl.Execution.AtOnceRecovery;
using Fdw.Services.Etl.Execution.Claims;
using Fdw.Services.Pipelines.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>A half-done run ends by the rule of its own pipeline, whatever other pipelines have the same name (FDW-10862).</summary>
public sealed class RealMsSqlHalfDoneRuleTests(ScopedDomainsFixture fixture) : IClassFixture<ScopedDomainsFixture>
{
    private readonly Guid _acme = Guid.CreateVersion7();
    private readonly Guid _beta = Guid.CreateVersion7();
    private readonly string _pipeline = $"chat-{Guid.CreateVersion7():N}";
    private readonly Runs _runs = new();

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task OnePipelineNameInTwoTenantsEndsTheHalfDoneRunOfEach()
    {
        fixture.RequireDatabase();
        var acmeRun = _runs.Open(_pipeline, await Pipeline(_acme, "End"));
        var betaRun = _runs.Open(_pipeline, await Pipeline(_beta, "End"));
        await using var services = await Services();
        var recovery = Recovery(services);

        recovery.Seen([Lapsed(acmeRun, _acme), Lapsed(betaRun, _beta)]);
        await recovery.Settle(TestContext.Current.CancellationToken);

        _runs.Closed.Keys.ShouldBe([acmeRun, betaRun], ignoreOrder: true);
        recovery.Pending.ShouldBe(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ARunIsJudgedByItsOwnPipelineAndNotByAnotherOneOfTheName(bool isOtherShared)
    {
        fixture.RequireDatabase();
        var own = _runs.Open(_pipeline, await Pipeline(_acme, "End"));
        var otherTenant = isOtherShared ? PlatformTenants.DefaultTenant : _beta;
        var otherPipeline = await Pipeline(otherTenant, "NotOffered");
        var other = _runs.Open(_pipeline, otherPipeline);
        await using var services = await Services();
        var recovery = Recovery(services);

        recovery.Seen([Lapsed(own, _acme), Lapsed(other, otherTenant)]);
        await recovery.Settle(TestContext.Current.CancellationToken);

        _runs.Closed.Keys.ShouldBe([own], ignoreOrder: true);
        recovery.Pending.ShouldBe(1);

        await fixture.Rows(
            "UPDATE pipe.GraphPipelineConfiguration SET HalfDoneRule = 'End' WHERE PipelineRowId = (SELECT RowId FROM pipe.Pipeline WHERE Id = @id);", ("@id", otherPipeline));
        await recovery.Settle(TestContext.Current.CancellationToken);

        _runs.Closed.Keys.ShouldBe([own, other], ignoreOrder: true);
        recovery.Pending.ShouldBe(0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ARunOfATenantEndsByTheRuleOfTheSharedPipelineItIsOf()
    {
        fixture.RequireDatabase();
        await Pipeline(_acme, "NotOffered");
        var run = _runs.Open(_pipeline, await Pipeline(PlatformTenants.DefaultTenant, "End"));
        await using var services = await Services();
        var recovery = Recovery(services);

        recovery.Seen([Lapsed(run, _acme)]);
        await recovery.Settle(TestContext.Current.CancellationToken);

        _runs.Closed.Keys.ShouldBe([run], ignoreOrder: true);
        recovery.Pending.ShouldBe(0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ARunWhosePipelineIsGoneEndsAndIsNotJudgedByAnotherPipelineOfTheName()
    {
        fixture.RequireDatabase();
        var gone = await Pipeline(_acme, "End");
        await fixture.Rows("UPDATE pipe.Pipeline SET IsCurrent = 0, IsDeleted = 1 WHERE Id = @id;", ("@id", gone));
        await Pipeline(_acme, "NotOffered");
        var run = _runs.Open(_pipeline, gone);
        await using var services = await Services();
        var recovery = Recovery(services);

        recovery.Seen([Lapsed(run, _acme)]);
        await recovery.Settle(TestContext.Current.CancellationToken);

        _runs.Closed.ShouldHaveSingleItem().Value.ShouldContain($"no pipeline has the Id {gone}");
        recovery.Pending.ShouldBe(0);
    }

    private static PipelineRunLapsedClaim Lapsed(Guid run, Guid tenant) => new(run, tenant, Guid.CreateVersion7(), "FdwReference.Etl.Server", null, "Claimed");

    private PipelineAtOnceRecovery Recovery(ServiceProvider services)
        => new(_runs, new PipelineHalfDonePipelines(services.GetRequiredService<IServiceScopeFactory>()), NullLogger<PipelineAtOnceRecovery>.Instance);

    // The real pipeline provider over the scratch database.
    private async Task<ServiceProvider> Services()
        => new ServiceCollection()
            .AddSingleton<IAuthenticationContextAccessor>(new AuthenticationContextAccessor())
            .AddSingleton<IPipelineConfigurationProvider>(ScopedDomains.Pipelines(
                new SqlServerConfigurationGateway(await fixture.Store(), fixture.Open),
                ScopedDomains.Answering<IConfigurationPlacement>(),
                ScopedDomains.Answering<IConfigurationAppLinks>()))
            .BuildServiceProvider();

    private async Task<Guid> Pipeline(Guid tenant, string rule)
    {
        var id = Guid.CreateVersion7();
        await fixture.Rows(
            "INSERT pipe.Pipeline (Id, [Name], Domain, Implementation, TenantId) VALUES (@id, @name, 'Pipeline', 'Graph', @tenant); "
            + "INSERT pipe.GraphPipelineConfiguration (PipelineRowId, IsEnabled, LinkCapacity, RequireApprovalToRun, MaxParallelRuns, OverflowBehavior, IsTemplate, TenantId, HalfDoneRule) "
            + "SELECT RowId, 1, 1, 0, 1, 'Refuse', 0, @tenant, @rule FROM pipe.Pipeline WHERE Id = @id;",
            ("@id", id), ("@name", _pipeline), ("@tenant", tenant), ("@rule", rule));
        return id;
    }

    // The open runs, each carried out at once.
    private sealed class Runs : IHalfDoneRunRecords
    {
        private readonly Dictionary<Guid, HalfDoneRunRow> _open = [];

        public Dictionary<Guid, string> Closed { get; } = [];

        public Guid Open(string pipelineName, Guid pipelineId)
        {
            var run = Guid.CreateVersion7();
            _open[run] = new HalfDoneRunRow(run, pipelineName, pipelineId, "AtOnce", true);
            return run;
        }

        public Task<IGenericResult<HalfDoneRunRow?>> Read(Guid tenantId, Guid executionId, CancellationToken cancellationToken = default)
            => Task.FromResult<IGenericResult<HalfDoneRunRow?>>(GenericResult<HalfDoneRunRow?>.Success(_open[executionId]));

        public Task<IGenericResult> Close(Guid tenantId, Guid executionId, string reason, CancellationToken cancellationToken = default)
        {
            Closed.Add(executionId, reason);
            return Task.FromResult<IGenericResult>(GenericResult.Success());
        }
    }
}
