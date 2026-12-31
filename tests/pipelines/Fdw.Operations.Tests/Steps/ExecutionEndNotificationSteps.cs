using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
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
using Microsoft.Extensions.Logging;
using Moq;
using Reqnroll;
using Xunit;

namespace Fdw.Operations.Tests.Steps;

/// <summary>
/// The steps of ExecutionEndNotifications.feature: the real <see cref="ExecutionTrackingService"/> acting for the system over a mocked gateway that holds
/// one running item, with mocked notification rules and channels (FDW-9639). They replace the xUnit cases of ExecutionTrackingServiceNotificationTests.
/// The rules are those of every tenant, as the system reads them, and the read keeps the ones its filter selects.
/// </summary>
[Binding]
internal sealed class ExecutionEndNotificationSteps
{
    private static readonly Guid Tenant = Guid.Parse("0a000000-0000-7000-8000-000000000001");
    private static readonly Guid AnotherTenant = Guid.Parse("0a000000-0000-7000-8000-000000000002");

    private static readonly Guid Pipeline = Guid.Parse("0b000000-0000-7000-8000-000000000001");
    private static readonly Guid Schedule = Guid.Parse("0c000000-0000-7000-8000-000000000001");

    private readonly List<(Guid Tenant, INotificationRuleImplementationConfiguration Rule)> _stored = [];
    private readonly List<ExecutionItem> _items = [];
    private readonly Mock<IDataGateway> _gateway = new();
    private readonly Mock<INotificationServiceProvider> _channels = new();
    private readonly Mock<INotificationRuleConfigurationProvider> _rules = new();
    private readonly Mock<INotificationService> _channel = new();
    private readonly List<LogLevel> _levels = [];
    private ExecutionItem? _item;
    private bool _wired = true;
    private Result? _answer;

    [Given("the running workflow")]
    public void TheRunningWorkflow() => Holds(null);

    [Given("the running workflow, a child of another item")]
    public void TheRunningChildWorkflow()
    {
        var parent = Guid.NewGuid();
        Holds(parent);
        _item!.RootExecutionItemId = parent;
    }

    [Given("the running workflow, which states no tenant")]
    public void TheRunningWorkflowWithoutATenant()
    {
        Holds(null);
        _item!.TenantId = Guid.Empty;
    }

    [Given("the running run of the pipeline, started by hand")]
    public void ARunStartedByHand() => HoldsRun(null);

    [Given("the running run of the pipeline, started by a fire of the schedule")]
    public void ARunStartedByAFire()
    {
        var fire = new ExecutionItem
        {
            Id = Guid.NewGuid(), ItemType = "ScheduleFire", Name = "Nightly", State = "Completed", SubjectId = Schedule, TenantId = Tenant,
        };
        fire.RootExecutionItemId = fire.Id;
        HoldsRun(fire.Id);
        _items.Add(fire);
    }

    [Given("the running run of the pipeline, started by a fire that cannot be read")]
    public void ARunStartedByAFireThatCannotBeRead() => HoldsRun(Guid.NewGuid());

    [Given("the enabled rule {string} for {string} sends on {string} at the severity {string}")]
    public void ALimitedRule(string name, string subject, string service, string severity)
    {
        var rule = CatchAll(name, service, severity);
        switch (subject)
        {
            case "the pipeline": rule.PipelineId = Pipeline; break;
            case "another pipeline": rule.PipelineId = Guid.NewGuid(); break;
            case "the schedule": rule.ScheduleId = Schedule; break;
            case "another schedule": rule.ScheduleId = Guid.NewGuid(); break;
            default: throw new ArgumentOutOfRangeException(nameof(subject), subject, "The scenarios have no such subject.");
        }

        Rule(Tenant, rule);
    }

    [Given("the enabled catch-all rule {string} sends on {string} at the severity {string}")]
    public void AnEnabledCatchAllRule(string name, string service, string severity) => Rule(Tenant, CatchAll(name, service, severity));

    [Given("the enabled catch-all rule {string} of {string} sends on {string} at the severity {string}")]
    public void AnEnabledCatchAllRuleOf(string name, string owner, string service, string severity)
        => Rule(Owner(owner), CatchAll(name, service, severity));

    private static Guid Owner(string owner) => owner switch
    {
        "the execution's tenant" => Tenant,
        "another tenant" => AnotherTenant,
        "the global tenant" => PlatformTenants.GlobalTenant,
        "the default tenant" => PlatformTenants.DefaultTenant,
        _ => throw new ArgumentOutOfRangeException(nameof(owner), owner, "The scenarios have no such tenant."),
    };

    [Given("the enabled rule {string} of another tenant for this workflow sends on {string} at the severity {string}")]
    public void ARuleOfAnotherTenantForThisWorkflow(string name, string service, string severity)
    {
        var rule = CatchAll(name, service, severity);
        rule.WorkflowId = _item!.RootExecutionItemId;
        Rule(AnotherTenant, rule);
    }

    [Given("the disabled rule {string} sends on {string} at the severity {string}")]
    public void ADisabledRule(string name, string service, string severity)
        => Rule(Tenant, new NotificationRuleImplementationConfiguration
        {
            Name = name, IsEnabled = false, NotificationServiceName = service, NotificationServiceType = "Console", Severity = severity,
        });

    [Given("the enabled rule {string} for another workflow sends on {string} at the severity {string}")]
    public void ARuleForAnotherWorkflow(string name, string service, string severity)
        => Rule(Tenant, new NotificationRuleImplementationConfiguration
        {
            Name = name, IsEnabled = true, NotificationServiceName = service, NotificationServiceType = "Console", Severity = severity, WorkflowId = Guid.NewGuid(),
        });

    [Given("the channel {string} sends what it is given")]
    public void TheChannelSends(string service)
    {
        Channel(service);
        _channel
            .Setup(s => s.Send(It.IsAny<INotificationRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<INotificationResult>.Succeeded(new Mock<INotificationResult>().Object));
    }

    [Given("the channel {string} fails to send: {string}")]
    public void TheChannelFails(string service, string reason)
    {
        Channel(service);
        _channel
            .Setup(s => s.Send(It.IsAny<INotificationRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage(reason)));
    }

    [Given("the channel {string} needs a recipient")]
    public void TheChannelNeedsARecipient(string service)
    {
        Channel(service);
        _channel.Setup(s => s.Channel).Returns(NotificationChannels.ByName("Email"));
    }

    [Given("the channel {string} sends only payloads")]
    public void TheChannelSendsOnlyPayloads(string service)
    {
        _channel.As<IPayloadOnlyNotificationService>();
        Channel(service);
    }

    [Given("no notification services are wired")]
    public void NoNotificationServices() => _wired = false;

    [When("the system completes the workflow as succeeded")]
    public Task TheSystemCompletesAsSucceeded() => Complete(success: true);

    [When("the system completes the workflow as failed")]
    public Task TheSystemCompletesAsFailed() => Complete(success: false);

    [Then("the workflow's completion succeeds")]
    public void TheCompletionSucceeds() => Assert.True(Assert.IsAssignableFrom<Result>(_answer).IsSuccess, Assert.IsAssignableFrom<Result>(_answer).CurrentMessage);

    [Then("the channel {string} was asked for once")]
    public void TheChannelWasAskedForOnce(string service) => _channels.Verify(p => p.GetInTenant(service, It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Once);

    [Then("the channel {string} was never asked for")]
    public void TheChannelWasNeverAskedFor(string service) => _channels.Verify(p => p.GetInTenant(service, It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);

    [Then("the channel {string} was asked for in {string}")]
    public void TheChannelWasAskedForIn(string service, string owner)
        => _channels.Verify(p => p.GetInTenant(service, Owner(owner), It.IsAny<CancellationToken>()), Times.Once);

    [Then("one notification was sent on the channel type {string}")]
    public void OneNotificationWasSent(string channelType)
        => _channel.Verify(s => s.Send(It.Is<INotificationRequest>(r => r.ChannelName == channelType), It.IsAny<CancellationToken>()), Times.Once);

    [Then("no notification was sent")]
    public void NoNotificationWasSent() => _channel.Verify(s => s.Send(It.IsAny<INotificationRequest>(), It.IsAny<CancellationToken>()), Times.Never);

    [Then("nothing above Information was logged")]
    public void NothingAboveInformationWasLogged() => Assert.DoesNotContain(_levels, level => level > LogLevel.Information);

    [Then("the notification rules were never read")]
    public void TheRulesWereNeverRead()
        => _rules.Verify(p => p.Get(It.IsAny<DomainQuery>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()), Times.Never);

    private static IAuthenticationContextAccessor SystemContext()
    {
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupGet(a => a.Current).Returns(new SystemAuthenticationContext());
        return accessor.Object;
    }

    private void Channel(string service)
        => _channels.Setup(p => p.GetInTenant(service, It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result<IPlatformNotification>.Succeeded(_channel.Object));

    private static NotificationRuleImplementationConfiguration CatchAll(string name, string service, string severity) => new()
    {
        Name = name, IsEnabled = true, NotificationServiceName = service, NotificationServiceType = "Console", Severity = severity,
        PipelineId = null, WorkflowId = null, ScheduleId = null,
    };

    private void Rule(Guid tenant, NotificationRuleImplementationConfiguration rule)
    {
        rule.Id = Guid.NewGuid();
        _stored.Add((tenant, rule));
        _rules.Setup(p => p.TenantOf(rule.Id, It.IsAny<CancellationToken>())).ReturnsAsync(Result<Guid>.Succeeded(tenant));
        _rules
            .Setup(p => p.Get(It.IsAny<DomainQuery>(), ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DomainQuery query, int _, ConfigurationReadOptions _, CancellationToken _) =>
                Result<ConfigurationPage<INotificationRuleImplementationConfiguration>>.Succeeded(new ConfigurationPage<INotificationRuleImplementationConfiguration>(
                    query.Skip, query.Take, false, _ => _stored.Where(stored => Selects(query, stored.Tenant)).Select(stored => stored.Rule).ToAsyncEnumerable())));
    }

    // Whether the query selects a rule of the tenant; one that asks for no tenant selects the rules of all.
    private static bool Selects(DomainQuery query, Guid tenant)
        => query.Filter?.Root is not { } root || FilterNodeKinds.Matches(root, condition =>
        {
            Assert.Equal("TenantId", condition.PropertyName);
            return Assert.IsAssignableFrom<FilterOperatorBase>(condition.Operator).Matches(tenant, condition.Value);
        });

    private void HoldsRun(Guid? fire)
    {
        Holds(fire);
        _item!.ItemType = "Job";
        _item.SubjectId = Pipeline;
    }

    // The items a read by Id finds.
    private List<ExecutionItem> Read(IDataCommand command)
        => Assert.IsType<FilterCondition>(Assert.IsType<QueryCommand<ExecutionItem>>(command).Filter?.Root) is { PropertyName: "Id", Value: Guid id }
            ? _items.Where(item => item.Id == id).ToList()
            : throw new InvalidOperationException("The end of an execution reads its items by Id.");

    // The item the completion reads (once in Complete, once in its state change), the updates it writes and the events it numbers.
    private void Holds(Guid? parent)
    {
        var id = Guid.NewGuid();
        _item = new ExecutionItem
        {
            Id = id, ParentExecutionItemId = parent, RootExecutionItemId = id, ItemType = "Workflow", Name = "Test Workflow", State = "Running",
            CorrelationId = "corr-123", StartedAt = DateTimeOffset.UtcNow.AddMinutes(-1), TenantId = Tenant,
        };
        _items.Add(_item);
        _gateway
            .Setup(g => g.Execute<IEnumerable<ExecutionItem>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) => Result<IEnumerable<ExecutionItem>>.Succeeded(Read(command)));
        _gateway
            .Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<int>.Succeeded(1));
        _gateway.WritesThroughUnits();
        _gateway
            .Setup(g => g.Execute<IEnumerable<ExecutionEvent>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<ExecutionEvent>>.Succeeded([]));
    }

    private async Task Complete(bool success)
    {
        var tracker = new ExecutionTrackingService(
            new GatewayProvider(_gateway.Object), new LevelsKept(_levels), SystemContext(), new ExecutionReachStore().Scopes(SystemContext()), "OpsDb", 3,
            _wired ? _channels.Object : null, _wired ? _rules.Object : null);
        _answer = await tracker.Complete(_item!.Id, success, cancellationToken: TestContext.Current.CancellationToken);
    }

    private sealed class GatewayProvider(IDataGateway gateway) : IDataGatewayProvider
    {
        public IDataGateway ByName(string name) => gateway;
    }

    private sealed class LevelsKept(List<LogLevel> levels) : ILoggerFactory, ILogger
    {
        public ILogger CreateLogger(string categoryName) => this;

        public void AddProvider(ILoggerProvider provider)
        {
        }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => levels.Add(logLevel);

        public void Dispose()
        {
        }
    }
}
