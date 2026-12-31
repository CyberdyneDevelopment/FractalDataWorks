using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Operations.Data;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Tests.Shared;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Xunit;

namespace Fdw.Operations.Tests.Steps;

/// <summary>
/// The steps of ExecutionItemEndsOnce.feature (FDW-6986), ExecutionEventSequence.feature (FDW-4945) and ExecutionStatedFields.feature (FDW-8698): the real
/// <see cref="ExecutionTrackingService"/> acting for the system over a mocked gateway that holds one item, keeping every write it is sent (FDW-9639). They
/// replace the xUnit cases of ExecutionTrackingServiceClosedItemTests, ExecutionTrackingServiceSequenceTests and ExecutionTrackingServiceStatedFieldsTests.
/// </summary>
[Binding]
internal sealed class ExecutionItemChangeSteps
{
    private readonly Mock<IDataGateway> _gateway = new(MockBehavior.Strict);
    private readonly List<IDataCommand> _writes = [];
    private ExecutionItem? _item;
    private Result? _answer;
    private Result<IExecutionEvent>? _event;

    [Given("an item that ended {string} with the code {string} and the message {string}")]
    public void AnItemThatEnded(string state, string code, string message)
        => Holds(new ExecutionItem
        {
            ItemType = "Workflow", Name = "Turn", State = state, ResultCode = code, ResultMessage = message,
            StartedAt = DateTimeOffset.UtcNow.AddMinutes(-1), CompletedAt = DateTimeOffset.UtcNow,
        });

    [Given("the running workflow item, whose events cannot be read: {string}")]
    public void TheRunningWorkflowItemWhoseEventsCannotBeRead(string reason)
    {
        HoldsARunningWorkflow();
        Events(Failure.From(new GenericMessage(reason)));
    }

    [Given("the running workflow item, which has no events")]
    public void TheRunningWorkflowItemWithNoEvents()
    {
        HoldsARunningWorkflow();
        Events(Result<IEnumerable<ExecutionEvent>>.Succeeded([]));
    }

    // What a plain read returns when TenantId is typed Metadata and ResultMessage Descriptive: both at their defaults.
    [Given("a running job read with its tenant and its result message withheld")]
    public void ARunningJobWithheld()
    {
        Holds(new ExecutionItem
        {
            ItemType = "Job", Name = "monthly-sales", State = "Running", StartedAt = DateTimeOffset.UtcNow.AddMinutes(-1), TenantId = Guid.Empty, ResultMessage = null,
        });
        Events(Result<IEnumerable<ExecutionEvent>>.Succeeded([]));
    }

    [When("the system ends the item again as failed with the code {string} and the message {string}")]
    [When("the system ends the withheld job as failed with the code {string} and the message {string}")]
    public async Task TheSystemEndsTheItemAsFailed(string code, string message)
        => _answer = await Tracker().Complete(_item!.Id, success: false, resultCode: code, resultMessage: message, cancellationToken: TestContext.Current.CancellationToken);

    [When("the system records the event {string} on the running workflow item")]
    public async Task TheSystemRecordsTheEvent(string eventType)
    {
        _event = await Tracker().RecordEvent(_item!.Id, eventType, cancellationToken: TestContext.Current.CancellationToken);
        _answer = _event?.WithoutValue();
    }

    [When("the system moves the running workflow item to {string}")]
    [When("the system moves the withheld job to {string}")]
    public async Task TheSystemMovesTheItem(string state)
        => _answer = await Tracker().TransitionState(_item!.Id, ExecutionStateTypes.ByName(state), cancellationToken: TestContext.Current.CancellationToken);

    [Then("the second end is refused")]
    public void TheSecondEndIsRefused() => Assert.True(Assert.IsAssignableFrom<Result>(_answer).IsFailure);

    [Then("the ended item is still {string} with the code {string} and the message {string}")]
    public void TheEndedItemIsStill(string state, string code, string message)
    {
        Assert.Equal(state, _item!.State);
        Assert.Equal(code, _item.ResultCode);
        Assert.Equal(message, _item.ResultMessage);
    }

    [Then("nothing was written to the ended item")]
    [Then("nothing was written for the running workflow item")]
    public void NothingWasWrittenToTheItem() => Assert.Empty(_writes);

    [Then("the event is refused with the code {string} and the message {string}")]
    public void TheEventIsRefused(string code, string message)
    {
        Assert.True(Assert.IsAssignableFrom<Result>(_answer).IsFailure);
        Assert.Contains(Assert.IsAssignableFrom<Result>(_answer).Messages, m => string.Equals(m.Code, code, StringComparison.Ordinal));
        Assert.Contains(Assert.IsAssignableFrom<Result>(_answer).Messages, m => string.Equals(m.Message, message, StringComparison.Ordinal));
    }

    [Then("the state change is refused with the code {string}")]
    public void TheStateChangeIsRefused(string code)
    {
        Assert.True(Assert.IsAssignableFrom<Result>(_answer).IsFailure);
        Assert.Contains(Assert.IsAssignableFrom<Result>(_answer).Messages, m => string.Equals(m.Code, code, StringComparison.Ordinal));
    }

    [Then("the event is recorded with the number {int}")]
    public void TheEventIsRecordedWithTheNumber(int number)
    {
        Assert.True(Assert.IsAssignableFrom<Result<IExecutionEvent>>(_event).IsSuccess, Assert.IsAssignableFrom<Result<IExecutionEvent>>(_event).CurrentMessage);
        Assert.Equal(number, Assert.IsAssignableFrom<Result<IExecutionEvent>>(_event).ShouldHaveSucceeded()!.SequenceNumber);
    }

    [Then("the change of the withheld job succeeds")]
    public void TheChangeSucceeds() => Assert.True(Assert.IsAssignableFrom<Result>(_answer).IsSuccess, Assert.IsAssignableFrom<Result>(_answer).CurrentMessage);

    [Then("the updates of the withheld job state {string}")]
    public void TheUpdatesState(string fields) => Assert.Equal(new[] { Fields(fields) }, Updates());

    [Then("no update of the withheld job states {string}")]
    public void NoUpdateStates(string field) => Assert.All(Updates(), sets => Assert.DoesNotContain(field, sets));

    private static string[] Fields(string fields) => fields.Split(',', StringSplitOptions.TrimEntries);

    private static IAuthenticationContextAccessor SystemContext()
    {
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupGet(a => a.Current).Returns(new SystemAuthenticationContext());
        return accessor.Object;
    }

    private List<string[]> Updates()
        => [.. _writes.OfType<UpdateCommand<ExecutionItem>>().Select(update => Assert.IsAssignableFrom<IEnumerable<string>>(update.Sets).ToArray())];

    private void HoldsARunningWorkflow()
        => Holds(new ExecutionItem
        {
            ItemType = "Workflow", Name = "Test Workflow", State = "Running", CorrelationId = "corr", StartedAt = DateTimeOffset.UtcNow.AddMinutes(-1),
        });

    // The item every read answers, and every write kept. The item is the one the tracker reads, so a write that changed it would show on it.
    private void Holds(ExecutionItem item)
    {
        item.Id = Guid.NewGuid();
        item.RootExecutionItemId = item.Id;
        _item = item;
        _gateway
            .Setup(g => g.Execute<IEnumerable<ExecutionItem>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<ExecutionItem>>.Succeeded([item]));
        _gateway
            .Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Callback((IDataCommand command, DataStoreTarget _, CancellationToken _) => _writes.Add(command))
            .ReturnsAsync(Result<int>.Succeeded(1));
        _gateway.WritesThroughUnits();
    }

    private void Events(Result<IEnumerable<ExecutionEvent>> answer)
        => _gateway
            .Setup(g => g.Execute<IEnumerable<ExecutionEvent>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(answer);

    private ExecutionTrackingService Tracker()
        => new(new GatewayProvider(_gateway.Object), NullLoggerFactory.Instance, SystemContext(), new ExecutionReachStore().Scopes(SystemContext()), "OpsDb", 3);

    private sealed class GatewayProvider(IDataGateway gateway) : IDataGatewayProvider
    {
        public IDataGateway ByName(string name) => gateway;
    }
}
