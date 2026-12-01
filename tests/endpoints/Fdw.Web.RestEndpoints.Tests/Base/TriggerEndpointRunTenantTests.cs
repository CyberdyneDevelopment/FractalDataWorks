using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Claims.Abstractions;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Results;
using Fdw.Web.Endpoints.Contracts;
using Fdw.Web.RestEndpoints.Base;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Web.RestEndpoints.Tests.Base;

/// <summary>
/// The tenant a trigger records its execution item in (FDW-7989): the caller's own tenant, as before, unless the host's trigger states the run's tenant
/// through <c>RunTenantOf</c>, as an event trigger whose run belongs to another tenant than the workload that calls it must. Whatever it states, the
/// tracker judges it: these tests check only what the trigger hands the tracker.
/// </summary>
[Trait("Priority", "P0")]
[Trait("Category", "Security")]
public sealed class TriggerEndpointRunTenantTests
{
    private static readonly Guid Global = Guid.Parse("FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF");
    private static readonly Guid Own = Guid.Parse("0a000000-0000-0000-0000-00000000000a");

    private readonly Mock<IExecutionTracker> _tracker = new();
    private readonly List<Guid?> _recordedFor = [];

    public TriggerEndpointRunTenantTests()
    {
        var state = new Mock<IExecutionStateType>();
        state.SetupGet(s => s.Name).Returns("Scheduled");
        var item = new Mock<IExecutionItem>();
        item.SetupGet(i => i.Id).Returns(Guid.NewGuid());
        item.SetupGet(i => i.State).Returns(state.Object);
        _tracker
            .Setup(t => t.CreateItem(
                It.IsAny<IExecutionItemType>(), It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<IReadOnlyDictionary<string, object?>?>(), It.IsAny<CancellationToken>()))
            .Callback<IExecutionItemType, string, Guid?, Guid?, string?, string?, IReadOnlyDictionary<string, object?>?, CancellationToken>(
                (_, _, tenant, _, _, _, _, _) => _recordedFor.Add(tenant))
            .ReturnsAsync(GenericResult<IExecutionItem>.Success(item.Object));
        _tracker
            .Setup(t => t.TransitionState(It.IsAny<Guid>(), It.IsAny<IExecutionStateType>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Success());
    }

    private static TriggerOperationRequest Fired() => new() { Name = "OnArrival", CorrelationId = "arrival-1", TriggerSource = "Event" };

    private static Action<Microsoft.AspNetCore.Http.DefaultHttpContext> As(string? tenantClaim) => context =>
    {
        var claims = new List<Claim> { new(ClaimDefinitions.sub.Name, "ak-events-client_credentials") };
        if (tenantClaim is not null)
            claims.Add(new Claim(ClaimDefinitions.tenantId.Name, tenantClaim));
        context.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Bearer"));
    };

    [Fact]
    public async Task ATriggerThatStatesNoRunTenantRecordsTheItemInTheCallersOwnTenant()
    {
        var endpoint = Factory.Create<PlainTrigger>(As(Own.ToString("D")), NullLogger.Instance, _tracker.Object);

        await endpoint.HandleAsync(Fired(), TestContext.Current.CancellationToken);

        _recordedFor.ShouldBe([Own]);
    }

    [Fact]
    public async Task AnEventTriggerRecordsTheItemInTheTenantOfTheRunItStates()
    {
        var endpoint = Factory.Create<EventTrigger>(As(null), NullLogger.Instance, _tracker.Object);

        await endpoint.HandleAsync(Fired(), TestContext.Current.CancellationToken);

        _recordedFor.ShouldBe([Global]);
    }

    // The tracker's refusal is answered by its own code (FDW-7989): the empty tenant is the caller's mistake, a 400, never the fixed 500 it was.
    [Fact]
    public async Task ATrackerRefusalOfTheEmptyTenantIsAnsweredAsTheCallersMistake()
    {
        _tracker
            .Setup(t => t.CreateItem(
                It.IsAny<IExecutionItemType>(), It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<IReadOnlyDictionary<string, object?>?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IExecutionItem>.Failure(
                Mock.Of<Fdw.Messages.IGenericMessage>(m => m.Code == "OPERATIONS-21007" && m.Message == "Execution item 'OnArrival' states the empty tenant")));
        var endpoint = Factory.Create<PlainTrigger>(As(Guid.Empty.ToString("D")), NullLogger.Instance, _tracker.Object);

        await endpoint.HandleAsync(Fired(), TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(400);
    }

    private sealed class PlainTrigger(Microsoft.Extensions.Logging.ILogger logger, IExecutionTracker tracker)
        : TriggerEndpointBase<TriggerOperationRequest>(logger, tracker)
    {
        protected override string ResourceName => "events";

        protected override IExecutionItemType ItemType => ExecutionItemTypes.Job;
    }

    // An event trigger whose run belongs to the global tenant, called by a workload whose token states no tenant.
    private sealed class EventTrigger(Microsoft.Extensions.Logging.ILogger logger, IExecutionTracker tracker)
        : TriggerEndpointBase<TriggerOperationRequest>(logger, tracker)
    {
        protected override string ResourceName => "events";

        protected override IExecutionItemType ItemType => ExecutionItemTypes.Job;

        protected override Guid? RunTenantOf(TriggerOperationRequest req) => Global;
    }
}
