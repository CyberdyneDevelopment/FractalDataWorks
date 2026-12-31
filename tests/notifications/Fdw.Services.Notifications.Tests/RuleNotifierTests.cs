using Fdw.Services.Abstractions;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Notifications.Abstractions;
using Fdw.Services.Notifications.Configuration;
using Fdw.Services.Notifications.Results;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Notifications.Tests;

/// <summary>
/// Tests for <see cref="RuleNotifier"/> (FDW-1120): a notification goes through its named rule, the rule's own conditions
/// decide whether it sends, and a rule, channel or severity that cannot be used is a loud failure rather than a skipped send.
/// </summary>
public sealed class RuleNotifierTests
{
    private static readonly Guid RuleId = Guid.Parse("00000000-0000-0000-0000-0000000007c2");
    private static readonly Guid Tenant = Guid.Parse("0a000000-0000-7000-8000-000000000001");
    private static readonly Guid OtherTenant = Guid.Parse("0b000000-0000-7000-8000-000000000001");

    private readonly Mock<INotificationRuleConfigurationProvider> _rules = new();
    private readonly Mock<INotificationServiceProvider> _services = new();
    private readonly Mock<INotificationService> _channel = new();
    private readonly List<INotificationRequest> _sent = [];

    private RuleNotifier Sut() => new(_rules.Object, _services.Object, NullLogger<RuleNotifier>.Instance);

    private static NotificationRuleImplementationConfiguration Rule(string severity = "Info", bool enabled = true, Guid? pipeline = null) => new()
    {
        Id = RuleId,
        Name = "ops-alerts",
        IsEnabled = enabled,
        NotificationServiceName = "console-channel",
        NotificationServiceType = "Console",
        Severity = severity,
        PipelineId = pipeline
    };

    private static RuleNotification Notification(Guid? pipelineId = null, Guid? tenantId = null) => new()
    {
        TenantId = tenantId,
        RuleName = "ops-alerts",
        Subject = "copy: Alert",
        Message = "113 rows loaded",
        PipelineId = pipelineId,
        Metadata = new Dictionary<string, object?> { ["RowsLoaded"] = "113" },
        CorrelationId = "run-1"
    };

    private void RuleExists(NotificationRuleImplementationConfiguration rule)
    {
        _rules.Setup(r => r.TenantOf(RuleId, It.IsAny<CancellationToken>())).ReturnsAsync(Result<Guid>.Succeeded(Tenant));
        _rules.Setup(r => r.Get("ops-alerts", ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<INotificationRuleImplementationConfiguration>.Succeeded(rule));
    }

    private void RuleHeardBy(Guid runTenant, Result<Guid> ruleTenant)
    {
        _rules.Setup(r => r.GetHeard(runTenant, "ops-alerts", It.IsAny<CancellationToken>())).ReturnsAsync(Result<INotificationRuleImplementationConfiguration>.Succeeded(Rule()));
        _rules.Setup(r => r.TenantOf(RuleId, It.IsAny<CancellationToken>())).ReturnsAsync(ruleTenant);
        _services.Setup(s => s.GetInTenant("console-channel", It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IPlatformNotification>.Succeeded(_channel.Object));
    }

    private void RuleMissing() =>
        _rules.Setup(r => r.Get("ops-alerts", ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<INotificationRuleImplementationConfiguration>.NoValue());

    private void ChannelResolves(bool sends = true)
    {
        _services.Setup(s => s.GetInTenant("console-channel", Tenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IPlatformNotification>.Succeeded(_channel.Object));
        _channel.Setup(c => c.Send(It.IsAny<INotificationRequest>(), It.IsAny<CancellationToken>()))
            .Callback<INotificationRequest, CancellationToken>((request, _) => _sent.Add(request))
            .ReturnsAsync(sends
                ? Result<INotificationResult>.Succeeded(new Mock<INotificationResult>().Object)
                : Failure.From(new GenericMessage("smtp refused")));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Notifications")]
    public async Task NotifySendsThroughTheRulesChannelCarryingTheCallersWordsAndMetadata()
    {
        // Arrange
        RuleExists(Rule());
        ChannelResolves();

        // Act
        var result = await Sut().Notify(Notification(), TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        var request = _sent.ShouldHaveSingleItem();
        request.ChannelName.ShouldBe("Console");
        request.Subject.ShouldBe("copy: Alert");
        request.Message.ShouldBe("113 rows loaded");
        request.CorrelationId.ShouldBe("run-1");
        request.Metadata!["RowsLoaded"].ShouldBe("113");
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Notifications")]
    [InlineData("Low", "Low")]
    [InlineData("Info", "Normal")]
    [InlineData("information", "Normal")]
    [InlineData("Warning", "High")]
    [InlineData("Error", "Critical")]
    [InlineData("Fatal", "Critical")]
    public async Task TheRulesSeverityBecomesTheDeliveryPriority(string severity, string priority)
    {
        // Arrange
        RuleExists(Rule(severity));
        ChannelResolves();

        // Act
        var result = await Sut().Notify(Notification(), TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        _sent.ShouldHaveSingleItem().Priority.Name.ShouldBe(priority);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Notifications")]
    public async Task ADisabledRuleDeclinesAndSendsNothing()
    {
        // Arrange
        RuleExists(Rule(enabled: false));
        ChannelResolves();

        // Act
        var result = await Sut().Notify(Notification(), TestContext.Current.CancellationToken);

        // Assert: declining is a success that sent nothing
        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        _sent.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Notifications")]
    public async Task ARuleScopedToAnotherPipelineDeclinesAndARuleScopedToThisOneSends()
    {
        // Arrange
        var mine = Guid.NewGuid();
        ChannelResolves();

        // Act + Assert: another pipeline's rule declines
        RuleExists(Rule(pipeline: Guid.NewGuid()));
        (await Sut().Notify(Notification(mine), TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
        _sent.ShouldBeEmpty();

        // Act + Assert: this pipeline's rule sends
        RuleExists(Rule(pipeline: mine));
        (await Sut().Notify(Notification(mine), TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
        _sent.ShouldHaveSingleItem();
    }

    public static TheoryData<Guid, Guid, bool> RuleAndRunTenants => new()
    {
        { Tenant, Tenant, true },
        { PlatformTenants.GlobalTenant, Tenant, true },
        { PlatformTenants.DefaultTenant, Tenant, true },
        { PlatformTenants.GlobalTenant, PlatformTenants.GlobalTenant, true },
        { OtherTenant, Tenant, false },
        { OtherTenant, PlatformTenants.GlobalTenant, false },
        { OtherTenant, Guid.Empty, false },
        { PlatformTenants.SystemTenant, Tenant, false },
    };

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    [MemberData(nameof(RuleAndRunTenants))]
    public async Task ARuleSendsForARunOfItsOwnTenantAndAPlatformRuleForEveryRun(Guid ruleTenant, Guid runTenant, bool sends)
    {
        // Arrange
        ChannelResolves();
        RuleHeardBy(runTenant, Result<Guid>.Succeeded(ruleTenant));

        // Act
        var result = await Sut().Notify(Notification(tenantId: runTenant), TestContext.Current.CancellationToken);

        // Assert: declining is a success that sent nothing
        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        _sent.Count.ShouldBe(sends ? 1 : 0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ARuleWhoseTenantCannotBeReadFailsWithTheReadsOwnCodeAndNothingIsSent()
    {
        // Arrange
        ChannelResolves();
        RuleHeardBy(Tenant, Failure.From(new GenericMessage(MessageSeverity.Error, "the store refused the query", "FDW-90021")));

        // Act
        var result = await Sut().Notify(Notification(tenantId: Tenant), TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(message => message.Code == "FDW-90021");
        _sent.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ARuleThatDoesNotExistFailsWithRuleNotFoundAndNothingIsSent()
    {
        // Arrange
        RuleMissing();
        ChannelResolves();

        // Act
        var result = await Sut().Notify(Notification(), TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Code.ShouldBe(NotificationResultCodes.ByName("RuleNotFound"));
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("ops-alerts");
        _sent.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ARuleWhoseReadFailsFailsWithTheReadsOwnCodeNotRuleNotFoundAndNothingIsSent()
    {
        // Arrange
        _rules.Setup(r => r.Get("ops-alerts", ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage(MessageSeverity.Error, "the store refused the query", "FDW-90021")));
        ChannelResolves();

        // Act
        var result = await Sut().Notify(Notification(), TestContext.Current.CancellationToken);
        var exists = await Sut().Exists("ops-alerts", null, TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("FDW-90021");
        exists.IsFailure.ShouldBeTrue();
        exists.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("FDW-90021");
        _sent.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task TheRuleNotFoundMessageNamesTheRuleAndLeavesNoEmptyParentheses()
    {
        // Arrange
        RuleMissing();
        ChannelResolves();

        // Act
        var result = await Sut().Notify(Notification(), TestContext.Current.CancellationToken);

        // Assert
        var message = result.CurrentMessage.ShouldNotBeNull();
        message.ShouldContain("'ops-alerts'");
        message.ShouldNotContain("()");
        message.TrimEnd().ShouldEndWith("was not found");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ASeverityThatMapsToNoPriorityFailsWithRuleSeverityInvalidAndNothingIsSent()
    {
        // Arrange
        RuleExists(Rule("Dramatic"));
        ChannelResolves();

        // Act
        var result = await Sut().Notify(Notification(), TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Code.ShouldBe(NotificationResultCodes.ByName("RuleSeverityInvalid"));
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("Dramatic");
        _sent.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AChannelThatCannotBeResolvedFailsWithChannelNotFound()
    {
        // Arrange
        RuleExists(Rule());
        _services.Setup(s => s.GetInTenant("console-channel", Tenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage(MessageSeverity.Error, "no such channel", "TEST-31001")));

        // Act
        var result = await Sut().Notify(Notification(), TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Code.ShouldBe(NotificationResultCodes.ByName("ChannelNotFound"));
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("console-channel");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AChannelThatCannotBeReadKeepsTheReadsFailureAndIsNotReportedAsNotFound()
    {
        // Arrange
        RuleExists(Rule());
        _services.Setup(s => s.GetInTenant("console-channel", Tenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage(MessageSeverity.Error, "the store is down", "TEST-71001")));

        // Act
        var result = await Sut().Notify(Notification(), TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("TEST-71001");
        result.CurrentMessage.ShouldBe("the store is down");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AChannelThatRefusesTheSendFailsWithSendFailedAndSaysWhy()
    {
        // Arrange
        RuleExists(Rule());
        ChannelResolves(sends: false);

        // Act
        var result = await Sut().Notify(Notification(), TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Code.ShouldBe(NotificationResultCodes.ByName("SendFailed"));
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("smtp refused");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Notifications")]
    public async Task ExistsSucceedsForAConfiguredRuleAndFailsWithRuleNotFoundForAMissingOne()
    {
        // Arrange + Act
        RuleExists(Rule());
        var found = await Sut().Exists("ops-alerts", null, TestContext.Current.CancellationToken);
        RuleMissing();
        var missing = await Sut().Exists("ops-alerts", null, TestContext.Current.CancellationToken);

        // Assert
        found.IsSuccess.ShouldBeTrue(found.CurrentMessage);
        missing.IsFailure.ShouldBeTrue();
        missing.Code.ShouldBe(NotificationResultCodes.ByName("RuleNotFound"));
    }

    private static RuleNotification WithPayload(string type) => new()
    {
        RuleName = "ops-alerts",
        Subject = "copy: Alert",
        Message = "113 rows loaded",
        Metadata = new Dictionary<string, object?>(),
        CorrelationId = "run-1",
        Payload = new NotificationPayload(type, new Dictionary<string, string> { ["text"] = "hello" }),
    };

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ARuleWhoseTenantCannotBeReadFailsAndAsksForNoChannel()
    {
        // Arrange
        RuleExists(Rule());
        ChannelResolves();
        _rules.Setup(r => r.TenantOf(RuleId, It.IsAny<CancellationToken>())).ReturnsAsync(Failure.From(new GenericMessage("the store refused the query")));

        // Act
        var result = await Sut().Notify(Notification(), TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("the store refused the query");
        _services.VerifyNoOtherCalls();
    }

    private (Mock<IPayloadNotificationService> Service, List<INotificationRequest> Words, List<IPayloadNotificationRequest> Payloads) ChannelThatHandles(params string[] types)
    {
        var service = new Mock<IPayloadNotificationService>();
        List<INotificationRequest> words = [];
        List<IPayloadNotificationRequest> payloads = [];
        service.Setup(s => s.Handles(It.IsAny<string>())).Returns<string>(type => Array.IndexOf(types, type) >= 0);
        service.Setup(s => s.Send(It.IsAny<INotificationRequest>(), It.IsAny<CancellationToken>()))
            .Callback<INotificationRequest, CancellationToken>((request, _) => words.Add(request))
            .ReturnsAsync(Result<INotificationResult>.Succeeded(new Mock<INotificationResult>().Object));
        service.Setup(s => s.SendPayload(It.IsAny<IPayloadNotificationRequest>(), It.IsAny<CancellationToken>()))
            .Callback<IPayloadNotificationRequest, CancellationToken>((request, _) => payloads.Add(request))
            .ReturnsAsync(Result<INotificationResult>.Succeeded(new Mock<INotificationResult>().Object));
        _services.Setup(s => s.GetInTenant("console-channel", Tenant, It.IsAny<CancellationToken>())).ReturnsAsync(Result<IPlatformNotification>.Succeeded(service.Object));
        return (service, words, payloads);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Notifications")]
    public async Task APayloadOfATypeTheServiceHandlesIsGivenToItWithTheWordsAlongside()
    {
        RuleExists(Rule());
        var (_, words, payloads) = ChannelThatHandles("Reply");

        var result = await Sut().Notify(WithPayload("Reply"), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        words.ShouldBeEmpty();
        var request = payloads.ShouldHaveSingleItem();
        request.Payload.TypeName.ShouldBe("Reply");
        request.Payload.Fields["text"].ShouldBe("hello");
        request.Subject.ShouldBe("copy: Alert");
        request.Message.ShouldBe("113 rows loaded");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Notifications")]
    public async Task APayloadOfATypeTheServiceDoesNotHandleSendsTheWordsInstead()
    {
        RuleExists(Rule());
        var (_, words, payloads) = ChannelThatHandles("Card");

        var result = await Sut().Notify(WithPayload("Reply"), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        payloads.ShouldBeEmpty();
        words.ShouldHaveSingleItem().Message.ShouldBe("113 rows loaded");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Notifications")]
    public async Task AServiceThatKnowsNoPayloadsIsSentTheWordsWhateverThePayload()
    {
        RuleExists(Rule());
        ChannelResolves();

        var result = await Sut().Notify(WithPayload("Reply"), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        var request = _sent.ShouldHaveSingleItem();
        request.ShouldNotBeAssignableTo<IPayloadNotificationRequest>();
        request.Message.ShouldBe("113 rows loaded");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Notifications")]
    public async Task ANotificationWithNoPayloadIsSentAsWordsEvenToAServiceThatHandlesPayloads()
    {
        RuleExists(Rule());
        var (_, words, payloads) = ChannelThatHandles("Reply");

        var result = await Sut().Notify(Notification(), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        payloads.ShouldBeEmpty();
        words.ShouldHaveSingleItem();
    }
}
