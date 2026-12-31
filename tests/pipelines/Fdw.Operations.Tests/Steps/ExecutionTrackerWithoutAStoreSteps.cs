using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Xunit;

namespace Fdw.Operations.Tests.Steps;

/// <summary>
/// The steps of ExecutionTrackerWithoutAStore.feature: a "strict tracker" is the real <see cref="ExecutionTrackingService"/> over a gateway, a caller and a
/// tenant reach that are strict mocks, so a call that reached any of them throws instead of answering (FDW-9639). They replace the xUnit cases of
/// ExecutionTrackingServiceUnnamedStoreTests.
/// </summary>
[Binding]
internal sealed class ExecutionTrackerWithoutAStoreSteps
{
    // Each read the feature names, as the tracker is asked it.
    private static readonly Dictionary<string, Func<ExecutionTrackingService, CancellationToken, Task<Result>>> Reads = new(StringComparer.Ordinal)
    {
        ["GetItem"] = async (tracker, ct) => (await tracker.GetItem(Guid.NewGuid(), ct)).WithoutValue(),
        ["GetEvents"] = async (tracker, ct) => (await tracker.GetEvents(Guid.NewGuid(), ct)).WithoutValue(),
        ["GetChildren"] = async (tracker, ct) => (await tracker.GetChildren(Guid.NewGuid(), ct)).WithoutValue(),
        ["GetItems"] = async (tracker, ct) => (await tracker.GetItems("correlation-id", ct)).WithoutValue(),
    };

    private ExecutionTrackingService? _tracker;
    private Exception? _thrown;
    private Result? _answer;

    [When("a strict tracker is built with no operational store")]
    public void AStrictTrackerIsBuilt() => _thrown = Record.Exception(() => _tracker = Strict(null));

    [Given("a strict tracker with no operational store")]
    public void AStrictTrackerWithNoStore() => _tracker = Strict(null);

    [Given("a strict tracker of the operational store {string}")]
    public void AStrictTrackerOfTheStore(string store) => _tracker = Strict(store);

    [When("the strict tracker is asked for {word}")]
    public async Task TheStrictTrackerIsAskedFor(string read) => _answer = await Reads[read](_tracker!, TestContext.Current.CancellationToken);

    [When("the strict tracker is asked to close an item {string}")]
    public async Task TheStrictTrackerIsAskedToClose(string state)
        => _answer = await _tracker!.Close(Guid.NewGuid(), ExecutionStateTypes.ByName(state), "ServerStopped", "stopped", TestContext.Current.CancellationToken);

    [Then("the strict tracker is built")]
    public void TheStrictTrackerIsBuilt()
    {
        Assert.Null(_thrown);
        Assert.NotNull(_tracker);
    }

    [Then("the strict tracker's call fails")]
    public void TheCallFails() => Assert.True(Assert.IsAssignableFrom<Result>(_answer).IsFailure);

    [Then("the strict tracker's call fails, naming {string}")]
    public void TheCallFailsNaming(string named)
    {
        Assert.True(Assert.IsAssignableFrom<Result>(_answer).IsFailure);
        Assert.Contains(named, Assert.IsType<string>(Assert.IsAssignableFrom<Result>(_answer).CurrentMessage), StringComparison.Ordinal);
    }

    private static ExecutionTrackingService Strict(string? store)
        => new(
            new GatewayProvider(new Mock<IDataGateway>(MockBehavior.Strict).Object),
            NullLoggerFactory.Instance,
            new Mock<IAuthenticationContextAccessor>(MockBehavior.Strict).Object,
            new Mock<IExecutionTenantScopes>(MockBehavior.Strict).Object,
            dataStoreName: store,
            eventAttempts: 3);

    private sealed class GatewayProvider(IDataGateway gateway) : IDataGatewayProvider
    {
        public IDataGateway ByName(string name) => gateway;
    }
}
