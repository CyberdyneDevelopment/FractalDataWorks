using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Operations.Endpoints.Executions;
using Fdw.Operations.Logging;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Etl.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Operations.Endpoints.Tests;

/// <summary>
/// FDW-8038: cancel, pause and resume answer their own "not found" only for a run that is not there. A run that could not be read answers the read's own failure, and nothing is changed.
/// </summary>
[Trait("Priority", "P0")]
[Trait("Category", "FDW8038")]
public sealed class ExecutionRunStateReadTests
{
    private static readonly Guid Run = Guid.Parse("33333333-0000-0000-0000-000000000003");

    private sealed class Probe(IExecutionTracker tracker, IExecutionRunControl runControl, IUserNames userNames)
        : ExecutionRunStateEndpointBase(NullLogger<ExecutionRunStateEndpointBase>.Instance, tracker, runControl, userNames)
    {
        public bool SaidNotFound { get; private set; }

        public override void Configure() => Post("/probe/{Id}/cancel");

        protected override IExecutionStateType TargetState => ExecutionStateTypes.Cancelled;

        protected override string Verb => "cancel";

        protected override Result Act(Guid executionId) => throw new InvalidOperationException("A run that was not read is not acted on.");

        protected override void OnRequested(Guid id) { }

        protected override void OnNotFound(Guid id) => SaidNotFound = true;

        protected override void OnTerminal(Guid id, string state) { }

        protected override void OnFailed(Guid id, string error) { }

        protected override void OnDone(Guid id) { }
    }

    private static async Task<(int Status, string Body, bool SaidNotFound)> Cancel(IGenericMessage failure)
    {
        var tracker = new Mock<IExecutionTracker>(MockBehavior.Strict);
        tracker.Setup(t => t.GetItem(Run, It.IsAny<CancellationToken>())).ReturnsAsync(Failure.From(failure));
        var endpoint = Factory.Create<Probe>(tracker.Object, Mock.Of<IExecutionRunControl>(MockBehavior.Strict), Mock.Of<IUserNames>(MockBehavior.Strict));
        using var body = new MemoryStream();
        endpoint.HttpContext.Response.Body = body;

        await endpoint.HandleAsync(new ExecutionStateRequest { Id = Run }, CancellationToken.None);

        return (endpoint.HttpContext.Response.StatusCode, Encoding.UTF8.GetString(body.ToArray()), endpoint.SaidNotFound);
    }

    [Fact]
    public async Task ARunThatIsNotThereIsAnsweredAsNotFound()
    {
        var (status, _, saidNotFound) = await Cancel(OperationsLog<ExecutionRunStateReadTests>.ExecutionItemNotFound(NullLogger<ExecutionRunStateReadTests>.Instance, Run));

        status.ShouldBe(404);
        saidNotFound.ShouldBeTrue();
    }

    [Fact]
    public async Task ARunThatCannotBeReadAnswersTheReadsFailureAndNotThatItIsNotThere()
    {
        var (status, body, saidNotFound) = await Cancel(RunStreamLog<ExecutionRunStateReadTests>.NotRead(NullLogger<ExecutionRunStateReadTests>.Instance, Run, "the database is away"));

        status.ShouldBe(502);
        body.ShouldContain("PIPERUNSTREAM-70854");
        saidNotFound.ShouldBeFalse();
    }
}
