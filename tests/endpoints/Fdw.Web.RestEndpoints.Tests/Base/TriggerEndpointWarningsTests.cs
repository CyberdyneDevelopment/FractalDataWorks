using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Dispatch;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Results;
using Fdw.Web.Endpoints.Contracts;
using Fdw.Web.RestEndpoints.Base;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Web.RestEndpoints.Tests.Base;

/// <summary>
/// FDW-10710: a trigger whose execution was created answers 201 and tells the caller when the execution was not moved to Triggered or not dispatched.
/// </summary>
public sealed class TriggerEndpointWarningsTests
{
    private sealed class Trigger(IExecutionTracker tracker, IOperationDispatcher dispatcher)
        : TriggerEndpointBase<TriggerOperationRequest>(NullLogger<TriggerEndpointBase<TriggerOperationRequest>>.Instance, tracker, dispatcher)
    {
        protected override string ResourceName => "workflows";

        protected override IExecutionItemType ItemType => ExecutionItemTypes.Job;

        public int FailedTriggers { get; private set; }

        protected override void OnTriggerFailed(string name, string error) => FailedTriggers++;
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task TheAnswerTellsWhatDidNotHappenAfterTheExecutionWasCreated(bool moved, bool dispatched)
    {
        var (status, body, failedTriggers) = await Fired(Answer(moved, "the store is read-only"), Answer(dispatched, "the queue is full"));

        status.ShouldBe(201);
        failedTriggers.ShouldBe((moved ? 0 : 1) + (dispatched ? 0 : 1));
        body.Contains("was created but not moved to the Triggered state", StringComparison.Ordinal).ShouldBe(!moved);
        body.Contains("was created but not dispatched", StringComparison.Ordinal).ShouldBe(!dispatched);
        body.ShouldNotContain("the store is read-only");
        body.ShouldNotContain("the queue is full");
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task ACancelledStepIsToldAndIsNoFailedTrigger(bool moveCancelled, bool dispatchCancelled)
    {
        var (status, body, failedTriggers) = await Fired(CancelledWhen(moveCancelled), CancelledWhen(dispatchCancelled));

        status.ShouldBe(201);
        body.Contains("was created but not moved to the Triggered state", StringComparison.Ordinal).ShouldBe(moveCancelled);
        body.ShouldContain("because the step was cancelled");
        body.Contains("was created but not dispatched", StringComparison.Ordinal).ShouldBe(dispatchCancelled);
        failedTriggers.ShouldBe(0);
    }

    private static Result CancelledWhen(bool cancelled) =>
        cancelled ? Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult() : Result.Succeeded();

    private static Result Answer(bool succeeds, string reason) => succeeds ? Result.Succeeded() : Failure.From(new GenericMessage(reason));

    private static async Task<(int Status, string Body, int FailedTriggers)> Fired(Result moved, Result dispatched)
    {
        var state = new Mock<IExecutionStateType>();
        state.SetupGet(s => s.Name).Returns("Scheduled");
        var item = new Mock<IExecutionItem>();
        item.SetupGet(i => i.Id).Returns(Guid.NewGuid());
        item.SetupGet(i => i.State).Returns(state.Object);

        var tracker = new Mock<IExecutionTracker>(MockBehavior.Strict);
        tracker
            .Setup(t => t.CreateItem(
                It.IsAny<IExecutionItemType>(), It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<Guid?>(), It.IsAny<DateTimeOffset?>(), It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<IReadOnlyDictionary<string, object?>?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IExecutionItem>.Succeeded(item.Object));
        tracker
            .Setup(t => t.TransitionState(It.IsAny<Guid>(), It.IsAny<IExecutionStateType>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(moved);
        var dispatcher = new Mock<IOperationDispatcher>(MockBehavior.Strict);
        dispatcher.Setup(d => d.Dispatch(item.Object, It.IsAny<CancellationToken>())).ReturnsAsync(dispatched);

        var body = new MemoryStream();
        var endpoint = Factory.Create<Trigger>(context => context.Response.Body = body, tracker.Object, dispatcher.Object);
        await endpoint.HandleAsync(
            new TriggerOperationRequest { Name = "Nightly", CorrelationId = "corr-1", TriggerSource = "API:Test" }, TestContext.Current.CancellationToken);

        return (endpoint.HttpContext.Response.StatusCode, Encoding.UTF8.GetString(body.ToArray()), endpoint.FailedTriggers);
    }
}
