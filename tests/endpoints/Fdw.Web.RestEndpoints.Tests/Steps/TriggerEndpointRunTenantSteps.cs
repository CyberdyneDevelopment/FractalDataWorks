using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Claims.Abstractions;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Results;
using Fdw.Web.Endpoints.Contracts;
using Fdw.Web.RestEndpoints.Base;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Reqnroll;

namespace Fdw.Web.RestEndpoints.Tests.Steps;

/// <summary>
/// The steps of TriggerEndpointRunTenant.feature: a trigger built on <see cref="TriggerEndpointBase{TRequest}"/> over a mocked tracker, checking only the
/// tenant it hands the tracker and how it answers the tracker's refusal (FDW-7989). They replace the xUnit cases this project held (FDW-9523).
/// </summary>
[Binding]
internal sealed class TriggerEndpointRunTenantSteps
{
    private readonly Mock<IExecutionTracker> _tracker = new();
    private readonly List<Guid?> _recordedFor = [];
    private Func<Action<DefaultHttpContext>, TriggerEndpointBase<TriggerOperationRequest>>? _trigger;
    private TriggerEndpointBase<TriggerOperationRequest>? _fired;

    public TriggerEndpointRunTenantSteps()
    {
        var state = new Mock<IExecutionStateType>();
        state.SetupGet(s => s.Name).Returns("Scheduled");
        var item = new Mock<IExecutionItem>();
        item.SetupGet(i => i.Id).Returns(Guid.NewGuid());
        item.SetupGet(i => i.State).Returns(state.Object);
        TrackerAnswers(Result<IExecutionItem>.Succeeded(item.Object));
        _tracker
            .Setup(t => t.TransitionState(It.IsAny<Guid>(), It.IsAny<IExecutionStateType>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded());
    }

    [Given("a trigger that states no run tenant")]
    public void ATriggerThatStatesNoRunTenant()
        => _trigger = caller => Factory.Create<PlainTrigger>(caller, NullLogger<PlainTrigger>.Instance, _tracker.Object);

    [Given("an event trigger whose run belongs to the tenant {string}")]
    public void AnEventTriggerWhoseRunBelongsTo(string tenant)
        => _trigger = caller => Factory.Create<EventTrigger>(caller, NullLogger<EventTrigger>.Instance, _tracker.Object, Guid.Parse(tenant));

    [Given("the tracker refuses the item with the code {string} and the text {string}")]
    public void TheTrackerRefusesTheItem(string code, string text)
        => TrackerAnswers(Failure.From(Mock.Of<IGenericMessage>(m => m.Code == code && m.Message == text)));

    [When("a caller of the tenant {string} fires it")]
    public Task ACallerOfTheTenantFiresIt(string tenant) => Fire(As(tenant));

    [When("a caller of no tenant fires it")]
    public Task ACallerOfNoTenantFiresIt() => Fire(As(null));

    [Then("the tracker was asked to record one item, in the tenant {string}")]
    public void TheTrackerWasAskedToRecordOneItemIn(string tenant) => Assert.Equal<Guid?>(Guid.Parse(tenant), Assert.Single(_recordedFor));

    [Then("the trigger answers with the HTTP status {int}")]
    public void TheTriggerAnswersWith(int status) => Assert.Equal(status, _fired!.HttpContext.Response.StatusCode);

    private async Task Fire(Action<DefaultHttpContext> caller)
    {
        _fired = _trigger!(caller);
        await _fired.HandleAsync(new TriggerOperationRequest { Name = "OnArrival", CorrelationId = "arrival-1", TriggerSource = "Event" }, TestContext.Current.CancellationToken);
    }

    private void TrackerAnswers(Result<IExecutionItem> answer)
        => _tracker
            .Setup(t => t.CreateItem(
                It.IsAny<IExecutionItemType>(), It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<Guid?>(), It.IsAny<DateTimeOffset?>(), It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<IReadOnlyDictionary<string, object?>?>(), It.IsAny<CancellationToken>()))
            .Callback<IExecutionItemType, string, Guid?, Guid?, DateTimeOffset?, Guid?, string?, string?, IReadOnlyDictionary<string, object?>?, CancellationToken>(
                (_, _, tenant, _, _, _, _, _, _, _) => _recordedFor.Add(tenant))
            .ReturnsAsync(answer);

    // A workload's token: its subject, and the tenant claim only when it states one.
    private static Action<DefaultHttpContext> As(string? tenantClaim) => context =>
    {
        var claims = new List<Claim> { new(ClaimDefinitions.sub.Name, "ak-events-client_credentials") };
        if (tenantClaim is not null)
            claims.Add(new Claim(ClaimDefinitions.tenantId.Name, tenantClaim));
        context.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Bearer"));
    };

    private sealed class PlainTrigger(ILogger<PlainTrigger> logger, IExecutionTracker tracker)
        : TriggerEndpointBase<TriggerOperationRequest>(logger, tracker)
    {
        protected override string ResourceName => "events";

        protected override IExecutionItemType ItemType => ExecutionItemTypes.Job;
    }

    // An event trigger whose run belongs to the tenant it was given, called by a workload whose token may state no tenant.
    private sealed class EventTrigger(ILogger<EventTrigger> logger, IExecutionTracker tracker, Guid runTenant)
        : TriggerEndpointBase<TriggerOperationRequest>(logger, tracker)
    {
        protected override string ResourceName => "events";

        protected override IExecutionItemType ItemType => ExecutionItemTypes.Job;

        protected override Guid? RunTenantOf(TriggerOperationRequest req) => runTenant;
    }
}
