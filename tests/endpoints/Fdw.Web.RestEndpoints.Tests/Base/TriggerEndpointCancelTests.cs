using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Results;
using Fdw.Web.Endpoints.Contracts;
using Fdw.Web.RestEndpoints.Base;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Web.RestEndpoints.Tests.Base;

/// <summary>
/// FDW-6830: a trigger whose execution item could not be created because the caller cancelled is no failed trigger; it answers the HTTP
/// cancel (499), not the 500 "trigger validation failed". A cancel after the item exists answers 201 with a warning
/// (<see cref="TriggerEndpointWarningsTests"/>).
/// </summary>
public sealed class TriggerEndpointCancelTests
{
    private sealed class Trigger(IExecutionTracker tracker, IExecutionItemType itemType)
        : TriggerEndpointBase<TriggerOperationRequest>(NullLogger<TriggerEndpointBase<TriggerOperationRequest>>.Instance, tracker)
    {
        protected override string ResourceName => "workflows";

        protected override IExecutionItemType ItemType => itemType;
    }

    private static TriggerOperationRequest Request() => new()
    {
        Name = "Nightly",
        CorrelationId = "corr-1",
        TriggerSource = "API:Test",
    };

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task ACancelledCreateOfTheExecutionItemAnswersCancelledNotAFailedTrigger()
    {
        var tracker = new Mock<IExecutionTracker>(MockBehavior.Strict);
        tracker.Setup(t => t.CreateItem(
                It.IsAny<IExecutionItemType>(),
                It.IsAny<string>(),
                It.IsAny<Guid?>(),
                It.IsAny<Guid?>(),
                It.IsAny<DateTimeOffset?>(),
                It.IsAny<Guid?>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<IReadOnlyDictionary<string, object?>?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<IExecutionItem>());
        var endpoint = Factory.Create<Trigger>(tracker.Object, new Mock<IExecutionItemType>().Object);

        await endpoint.HandleAsync(Request(), CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(499);
        tracker.VerifyAll();
    }
}
