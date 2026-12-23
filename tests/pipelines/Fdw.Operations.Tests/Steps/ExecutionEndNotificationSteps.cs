using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Operations.Data;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Notifications;
using Fdw.Services.Notifications.Abstractions;
using Fdw.Services.Notifications.Configuration;
using Fdw.ServiceTypes;
using Fdw.Tests.Shared;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Xunit;

namespace Fdw.Operations.Tests.Steps;

/// <summary>
/// The steps of ExecutionEndNotifications.feature: the real <see cref="ExecutionTrackingService"/> acting for the system over a mocked gateway that holds
/// one running item, with mocked notification rules and channels (FDW-9639). They replace the xUnit cases of ExecutionTrackingServiceNotificationTests.
/// </summary>
[Binding]
internal sealed class ExecutionEndNotificationSteps
{
    private readonly Mock<IDataGateway> _gateway = new();
    private readonly Mock<INotificationServiceProvider> _channels = new();
    private readonly Mock<INotificationRuleConfigurationProvider> _rules = new();
    private readonly Mock<INotificationService> _channel = new();
    private ExecutionItem? _item;
    private bool _wired = true;
    private IGenericResult? _answer;

    [Given("the running workflow")]
    public void TheRunningWorkflow() => Holds(null);

    [Given("the running workflow, a child of another item")]
    public void TheRunningChildWorkflow() => Holds(Guid.NewGuid());

    [Given("the enabled catch-all rule {string} sends on {string} at the severity {string}")]
    public void AnEnabledCatchAllRule(string name, string service, string severity)
        => Rules(new NotificationRuleImplementationConfiguration
        {
            Name = name, IsEnabled = true, NotificationServiceName = service, NotificationServiceType = "Console", Severity = severity,
            PipelineId = null, WorkflowId = null, ScheduleId = null,
        });

    [Given("the disabled rule {string} sends on {string} at the severity {string}")]
    public void ADisabledRule(string name, string service, string severity)
        => Rules(new NotificationRuleImplementationConfiguration
        {
            Name = name, IsEnabled = false, NotificationServiceName = service, NotificationServiceType = "Console", Severity = severity,
        });

    [Given("the enabled rule {string} for another workflow sends on {string} at the severity {string}")]
    public void ARuleForAnotherWorkflow(string name, string service, string severity)
        => Rules(new NotificationRuleImplementationConfiguration
        {
            Name = name, IsEnabled = true, NotificationServiceName = service, NotificationServiceType = "Console", Severity = severity, WorkflowId = Guid.NewGuid(),
        });

    [Given("the channel {string} sends what it is given")]
    public void TheChannelSends(string service)
    {
        Channel(service);
        _channel
            .Setup(s => s.Send(It.IsAny<INotificationRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<INotificationResult>.Success(new Mock<INotificationResult>().Object));
    }

    [Given("the channel {string} fails to send: {string}")]
    public void TheChannelFails(string service, string reason)
    {
        Channel(service);
        _channel
            .Setup(s => s.Send(It.IsAny<INotificationRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<INotificationResult>.Failure(new GenericMessage(reason)));
    }

    [Given("no notification services are wired")]
    public void NoNotificationServices() => _wired = false;

    [When("the system completes the workflow as succeeded")]
    public Task TheSystemCompletesAsSucceeded() => Complete(success: true);

    [When("the system completes the workflow as failed")]
    public Task TheSystemCompletesAsFailed() => Complete(success: false);

    [Then("the workflow's completion succeeds")]
    public void TheCompletionSucceeds() => Assert.True(_answer!.IsSuccess, _answer.CurrentMessage);

    [Then("the channel {string} was asked for once")]
    public void TheChannelWasAskedForOnce(string service) => _channels.Verify(p => p.Get(service, It.IsAny<CancellationToken>()), Times.Once);

    [Then("one notification was sent on the channel type {string}")]
    public void OneNotificationWasSent(string channelType)
        => _channel.Verify(s => s.Send(It.Is<INotificationRequest>(r => r.ChannelName == channelType), It.IsAny<CancellationToken>()), Times.Once);

    [Then("no notification was sent")]
    public void NoNotificationWasSent() => _channel.Verify(s => s.Send(It.IsAny<INotificationRequest>(), It.IsAny<CancellationToken>()), Times.Never);

    [Then("the notification rules were never read")]
    public void TheRulesWereNeverRead()
        => _rules.Verify(p => p.Get(ConfigurationLevels.WholeAggregate, It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()), Times.Never);

    private static IAuthenticationContextAccessor SystemContext()
    {
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupGet(a => a.Current).Returns(new SystemAuthenticationContext());
        return accessor.Object;
    }

    private void Channel(string service)
        => _channels.Setup(p => p.Get(service, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IPlatformNotification>.Success(_channel.Object));

    private void Rules(params NotificationRuleImplementationConfiguration[] rules)
        => _rules
            .Setup(p => p.Get(ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<NotificationRuleImplementationConfiguration>>.Success(rules));

    // The item the completion reads (once in Complete, once in its state change), the updates it writes and the events it numbers.
    private void Holds(Guid? parent)
    {
        var id = Guid.NewGuid();
        _item = new ExecutionItem
        {
            Id = id, ParentExecutionItemId = parent, RootExecutionItemId = id, ItemType = "Workflow", Name = "Test Workflow", State = "Running",
            CorrelationId = "corr-123", StartedAt = DateTimeOffset.UtcNow.AddMinutes(-1),
        };
        _gateway
            .Setup(g => g.Execute<IEnumerable<ExecutionItem>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<ExecutionItem>>.Success([_item]));
        _gateway
            .Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<int>.Success(1));
        _gateway.WritesThroughUnits();
        _gateway
            .Setup(g => g.Execute<IEnumerable<ExecutionEvent>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<ExecutionEvent>>.Success([]));
    }

    private async Task Complete(bool success)
    {
        var tracker = new ExecutionTrackingService(
            new GatewayProvider(_gateway.Object), NullLoggerFactory.Instance, SystemContext(), new ExecutionReachStore().Scopes(SystemContext()), "OpsDb", 3,
            _wired ? _channels.Object : null, _wired ? _rules.Object : null);
        _answer = await tracker.Complete(_item!.Id, success, cancellationToken: TestContext.Current.CancellationToken);
    }

    private sealed class GatewayProvider(IDataGateway gateway) : IDataGatewayProvider
    {
        public IDataGateway ByName(string name) => gateway;
    }
}
