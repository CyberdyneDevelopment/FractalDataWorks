using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.Evaluations;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Tests.Execution;

/// <summary>
/// The executor's own start (FDW-8827, FDW-9078, FDW-9102): <c>StartAsync</c> opens the queue from its setting and takes up the stored runs before the host listens,
/// passes the host's start token to both reads, and throws <see cref="PipelineStartRefusedException"/> carrying the store's messages when either cannot be read, so the host does not
/// start. The scenarios of ALiveCopyThatCannotReachItsStoreDoesNotStart.feature call <c>StoredRunsAtStart.TakeUp</c> itself; these tests drive the hosted service.
/// </summary>
public sealed class PipelineExecutionBackgroundServiceStartTests
{
    private const string UnreadableStore = "the store could not be signed in to";

    private readonly Mock<IPipelineRunRequestStore> _store = new();
    private readonly Mock<IEffectiveSettingsProvider> _settings = new() { DefaultValueProvider = global::Fdw.Tests.UnstatedSettingsProvider.Instance };

    private ServiceProvider Host()
    {
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupProperty(a => a.Current);
        return new ServiceCollection().AddLogging().AddSingleton(_settings.Object).AddSingleton(accessor.Object).BuildServiceProvider();
    }

    // The executor with its collaborators built once here: the store and the settings are this class's mocks, the rest is the real classes over them.
    private PipelineExecutionBackgroundService Executor(ServiceProvider host)
    {
        var scopes = host.GetRequiredService<IServiceScopeFactory>();
        var role = new Mock<ISlotRole>();
        role.Setup(r => r.BackgroundWorkMayRun()).Returns(Result<bool>.Succeeded(true));
        return new PipelineExecutionBackgroundService(
            new PipelineExecutionQueue(_store.Object, Mock.Of<IPipelineRunStopCheck>()),
            new PipelineRunScheduler(TimeProvider.System),
            new PipelineRunControl(),
            _store.Object,
            Mock.Of<IPipelineRunHolds>(),
            new PipelineRequestProcessor(_store.Object, scopes, new StatedPipelineRuns("OpsDb"), NullLogger<PipelineRequestProcessor>.Instance),
            scopes,
            PipelineStopGrace.Of(TimeSpan.FromSeconds(1)),
            role.Object,
            NullLogger<PipelineExecutionBackgroundService>.Instance);
    }

    private void QueueSizeReadsAs(int capacity, CancellationToken token) =>
        _settings.Setup(s => s.Read<int>(SettingDefinitions.MaxQueuedPipelineTriggers, null, null, token))
            .ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(capacity)));

    private void StoredRunsCannotBeRead(CancellationToken token) =>
        _store.Setup(s => s.Recover(token))
            .ReturnsAsync(Failure.From(PipelineRunRecoveryLog<PipelineExecutionBackgroundServiceStartTests>.RequestUnreadable(NullLogger<PipelineExecutionBackgroundServiceStartTests>.Instance, Guid.NewGuid(), UnreadableStore)));

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task TheHostsStartTokenIsTheOneTheQueueSizeAndTheStoredRunsAreReadWith()
    {
        using var start = new CancellationTokenSource();
        var token = start.Token;
        QueueSizeReadsAs(5, token);
        StoredRunsCannotBeRead(token);
        await using var host = Host();
        using var executor = Executor(host);

        await Should.ThrowAsync<PipelineStartRefusedException>(async () => await executor.StartAsync(token));

        _settings.Verify(s => s.Read<int>(SettingDefinitions.MaxQueuedPipelineTriggers, null, null, token), Times.Once);
        _settings.Verify(s => s.Read<int>(It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<string?>(), It.Is<CancellationToken>(other => other != token)), Times.Never);
        _store.Verify(s => s.Recover(token), Times.Once);
        _store.Verify(s => s.Recover(It.Is<CancellationToken>(other => other != token)), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task ALiveExecutorWhoseStoredRunsCannotBeReadRefusesItsStartWithTheStoresMessagesAndRunsNothing()
    {
        using var start = new CancellationTokenSource();
        var token = start.Token;
        QueueSizeReadsAs(5, token);
        StoredRunsCannotBeRead(token);
        await using var host = Host();
        using var executor = Executor(host);

        var refused = await Should.ThrowAsync<PipelineStartRefusedException>(async () => await executor.StartAsync(token));

        refused.Messages.First().Code.ShouldBe("PIPELINERUN-22121");
        refused.Messages.Select(message => message.Code).ShouldContain("PIPELINERUN-72118");
        executor.ExecuteTask.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task AnExecutorWhoseQueueSizeCannotBeReadRefusesItsStartAndReadsNoStoredRun()
    {
        using var start = new CancellationTokenSource();
        var token = start.Token;
        _settings.Setup(s => s.Read<int>(SettingDefinitions.MaxQueuedPipelineTriggers, null, null, token))
            .ReturnsAsync(Failure.From(PipelineRunRecoveryLog<PipelineExecutionBackgroundServiceStartTests>.RequestUnreadable(NullLogger<PipelineExecutionBackgroundServiceStartTests>.Instance, Guid.NewGuid(), UnreadableStore)));
        await using var host = Host();
        using var executor = Executor(host);

        var refused = await Should.ThrowAsync<PipelineStartRefusedException>(async () => await executor.StartAsync(token));

        refused.Messages.ShouldNotBeEmpty();
        _store.Verify(s => s.Recover(It.IsAny<CancellationToken>()), Times.Never);
        executor.ExecuteTask.ShouldBeNull();
    }
}
