using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Evaluations;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Flow;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Notifications;
using Fdw.Services.Settings;
using Microsoft.Extensions.DependencyInjection;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// What one scenario of AStandbyCopySendsOnlyItsOwnWork.feature (FDW-8432) holds: stores that would answer another copy's run, counted; this copy's own
/// scheduler, which holds no run; and what the publisher broadcast and the reporter's scopes reached.
/// </summary>
internal sealed class OwnWorkScenario
{
    private readonly Mock<IPipelineConfigurationProvider> _pipelines = new();
    private readonly Mock<IPipelineRunRequestStore> _requests = new();
    private readonly Mock<IPipelineStatusBroadcaster> _broadcaster = new();
    private readonly PipelineRunScheduler _scheduler = new(TimeProvider.System);
    private int _scopes;

    public int Broadcasts => _broadcaster.Invocations.Count;

    public int StoreReads => _pipelines.Invocations.Count + _requests.Invocations.Count;

    public int ScopesOpened => Volatile.Read(ref _scopes);

    /// <summary>Makes the stores answer a run of <paramref name="pipeline"/> that the other copy started, as a clone of its stores would.</summary>
    public void OtherCopysRun(string pipeline)
    {
        var request = new PipelineExecutionRequest
        {
            ExecutionId = Guid.NewGuid(), PipelineId = Guid.NewGuid(), PipelineName = pipeline, TriggerSource = "Schedule", RunRoles = ["DataWriter"],
        };
        _requests.Setup(r => r.Recover(It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<PipelineRunRecovery>.Success(new PipelineRunRecovery([], [], [new InterruptedRun(request, 0)], 0)));
        var configuration = new Mock<IPipelineImplementationConfiguration>();
        configuration.SetupGet(c => c.Name).Returns(pipeline);
        _pipelines.Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IPipelineImplementationConfiguration>.Success(configuration.Object));
    }

    public void NoRunOfItsOwn() => _scheduler.Snapshot().Running.ShouldBeEmpty();

    public async Task PublishOnce()
    {
        var publisher = new PipelineComponentsPublisher(_scheduler, new RunningFlows(), Mock.Of<IEffectiveSettingsProvider>(), Scopes());
        await publisher.PublishOnce([], TestContext.Current.CancellationToken);
    }

    public Task ReportQueue() => new WaitEvaluationReporter(Scopes(), TimeProvider.System).Report(_scheduler.Snapshot(), TestContext.Current.CancellationToken);

    // The stores and the broadcaster, behind a scope factory that counts the scopes opened.
    private CountingScopes Scopes()
    {
        var services = new ServiceCollection();
        services.AddScoped(_ => _broadcaster.Object);
        services.AddScoped(_ => _pipelines.Object);
        services.AddSingleton(_requests.Object);
        return new CountingScopes(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), () => Interlocked.Increment(ref _scopes));
    }

    private sealed class CountingScopes(IServiceScopeFactory inner, Action opened) : IServiceScopeFactory
    {
        public IServiceScope CreateScope()
        {
            opened();
            return inner.CreateScope();
        }
    }
}
