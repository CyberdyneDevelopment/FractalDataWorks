using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions.Mappers.PocoMappers;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Notifications.Abstractions;
using Fdw.Services.Notifications.Configuration;
using Fdw.Services.Notifications.Results;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Notifications.Tests;

/// <summary>
/// Tests for the recipients of <see cref="NotificationRuleDelivery"/>: a request is addressed to the rule's stored recipients and the recipients the
/// notification names, and a rule on a channel that needs a recipient and resolves none sends nothing and fails with NoRecipients.
/// </summary>
public sealed class NotificationRuleDeliveryRecipientsTests
{
    private static readonly Guid RuleId = Guid.Parse("00000000-0000-0000-0000-0000000007c1");
    private static readonly Guid Tenant = Guid.Parse("0a000000-0000-7000-8000-000000000001");

    private readonly Mock<INotificationRuleConfigurationProvider> _rules = new();
    private readonly Mock<INotificationServiceProvider> _services = new();
    private readonly Mock<INotificationService> _service = new();
    private readonly List<INotificationRequest> _sent = [];

    private static NotificationRecipientConfiguration Recipient(string address, int ordinal, bool enabled = true) => new()
    {
        Name = $"Email:{address}",
        Recipient = address,
        RecipientType = "Email",
        IsEnabled = enabled,
        Ordinal = ordinal,
    };

    private static NotificationRuleImplementationConfiguration Rule(params NotificationRecipientConfiguration[] recipients) => new()
    {
        Id = RuleId,
        Name = "run-mail",
        IsEnabled = true,
        NotificationServiceName = "mailbox",
        NotificationServiceType = "AzureCommunicationEmail",
        Severity = "Normal",
        Recipients = [.. recipients],
    };

    private static RuleNotification Notification(params string[] recipients) => new()
    {
        RuleName = "run-mail",
        Subject = "Your run ended",
        Message = "<p>Done</p>",
        Metadata = new Dictionary<string, object?>(),
        CorrelationId = "run-1",
        Recipients = recipients,
    };

    public NotificationRuleDeliveryRecipientsTests()
        => _rules.Setup(r => r.TenantOf(RuleId, It.IsAny<CancellationToken>())).ReturnsAsync(Result<Guid>.Succeeded(Tenant));

    private void ServiceOn(string channel)
    {
        _service.Setup(s => s.Channel).Returns(NotificationChannels.ByName(channel));
        _service.Setup(s => s.Send(It.IsAny<INotificationRequest>(), It.IsAny<CancellationToken>()))
            .Callback<INotificationRequest, CancellationToken>((request, _) => _sent.Add(request))
            .ReturnsAsync(Result<INotificationResult>.Succeeded(new Mock<INotificationResult>().Object));
        _services.Setup(s => s.GetInTenant("mailbox", Tenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IPlatformNotification>.Succeeded(_service.Object));
    }

    private Task<Result> Deliver(NotificationRuleImplementationConfiguration rule, RuleNotification notification)
        => NotificationRuleDelivery.Deliver(_services.Object, _rules.Object, rule, notification, NullLogger<NotificationRuleDeliveryRecipientsTests>.Instance, TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Notifications")]
    public async Task TheRequestHoldsTheRulesEnabledRecipientsInTheirOrder()
    {
        // Arrange
        ServiceOn("Email");
        var rule = Rule(Recipient("second@acme.com", 2), Recipient("off@acme.com", 1, enabled: false), Recipient("first@acme.com", 0));

        // Act
        var result = await Deliver(rule, Notification());

        // Assert
        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        _sent.ShouldHaveSingleItem().Recipients.ShouldBe(["first@acme.com", "second@acme.com"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Notifications")]
    public async Task TheRecipientsTheNotificationNamesFollowTheRulesOwnAndEachAddressIsSentToOnce()
    {
        // Arrange
        ServiceOn("Email");
        var rule = Rule(Recipient("oncall@acme.com", 0));

        // Act
        var result = await Deliver(rule, Notification("owner@acme.com", "ONCALL@acme.com", " "));

        // Assert
        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        _sent.ShouldHaveSingleItem().Recipients.ShouldBe(["oncall@acme.com", "owner@acme.com"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Notifications")]
    public async Task ARuleWithNoStoredRecipientSendsToTheRecipientsTheNotificationNames()
    {
        // Arrange
        ServiceOn("Email");

        // Act
        var result = await Deliver(Rule(), Notification("owner@acme.com"));

        // Assert
        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        _sent.ShouldHaveSingleItem().Recipients.ShouldBe(["owner@acme.com"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AnEmailRuleThatResolvesNoRecipientCallsNoChannelAndFailsWithNoRecipients()
    {
        // Arrange
        ServiceOn("Email");
        var rule = Rule(Recipient("off@acme.com", 0, enabled: false));

        // Act
        var result = await Deliver(rule, Notification());

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Code.ShouldBe(NotificationResultCodes.ByName("NoRecipients"));
        _service.Verify(s => s.Send(It.IsAny<INotificationRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Notifications")]
    public async Task AChannelThatNeedsNoRecipientIsStillSentANotificationWithNone()
    {
        // Arrange
        ServiceOn("Console");

        // Act
        var result = await Deliver(Rule(), Notification());

        // Assert
        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        _sent.ShouldHaveSingleItem().Recipients.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Notifications")]
    public async Task APayloadRequestHoldsTheResolvedRecipients()
    {
        // Arrange
        var service = new Mock<IPayloadNotificationService>();
        List<IPayloadNotificationRequest> payloads = [];
        service.Setup(s => s.Channel).Returns(NotificationChannels.ByName("Email"));
        service.Setup(s => s.Handles("Reply")).Returns(true);
        service.Setup(s => s.SendPayload(It.IsAny<IPayloadNotificationRequest>(), It.IsAny<CancellationToken>()))
            .Callback<IPayloadNotificationRequest, CancellationToken>((request, _) => payloads.Add(request))
            .ReturnsAsync(Result<INotificationResult>.Succeeded(new Mock<INotificationResult>().Object));
        _services.Setup(s => s.GetInTenant("mailbox", Tenant, It.IsAny<CancellationToken>())).ReturnsAsync(Result<IPlatformNotification>.Succeeded(service.Object));
        var notification = new RuleNotification
        {
            RuleName = "run-mail",
            Subject = "Your run ended",
            Message = "<p>Done</p>",
            Metadata = new Dictionary<string, object?>(),
            Recipients = ["owner@acme.com"],
            Payload = new NotificationPayload("Reply", new Dictionary<string, string> { ["text"] = "hello" }),
        };

        // Act
        var result = await Deliver(Rule(Recipient("oncall@acme.com", 0)), notification);

        // Assert
        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        payloads.ShouldHaveSingleItem().Recipients.ShouldBe(["oncall@acme.com", "owner@acme.com"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void TheRulesRecipientsAreReadWithTheRuleFromTheirOwnTable()
    {
        // Act
        var child = PocoMapperCollection.ByName(nameof(NotificationRuleImplementationConfiguration)).CascadeChildren
            .Single(descriptor => descriptor.ChildType == typeof(NotificationRecipientConfiguration));
        var command = ConfigurationCommands.All().Single(candidate => candidate.ConfigType == typeof(NotificationRecipientConfiguration));

        // Assert
        child.BoundPropertyName.ShouldBe(nameof(NotificationRuleImplementationConfiguration.Recipients));
        child.IsPropertyCollection.ShouldBeFalse();
        command.ContainerName.ShouldBe("NotificationRecipient");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Notifications")]
    public void OnlyTheEmailChannelNeedsARecipient()
    {
        NotificationChannels.ByName("Email").RequiresRecipients.ShouldBeTrue();
        NotificationChannels.All().Where(channel => channel.RequiresRecipients).Select(channel => channel.Name).ShouldBe(["Email"]);
    }

    private Task<Result<bool>> DeliverIfAddressed(NotificationRuleImplementationConfiguration rule, RuleNotification notification)
        => NotificationRuleDelivery.DeliverIfAddressed(_services.Object, _rules.Object, rule, notification, NullLogger<NotificationRuleDeliveryRecipientsTests>.Instance, TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Notifications")]
    public async Task ARuleWithNobodyToTellIsPassedOverAndOneWithARecipientIsSent()
    {
        ServiceOn("Email");

        var nobody = await DeliverIfAddressed(Rule(), Notification());
        nobody.ShouldHaveSucceeded().ShouldBeFalse();
        _sent.ShouldBeEmpty();

        var somebody = await DeliverIfAddressed(Rule(Recipient("first@acme.com", 0)), Notification());
        somebody.ShouldHaveSucceeded().ShouldBeTrue();
        _sent.ShouldHaveSingleItem();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Notifications")]
    public async Task ARuleWhoseServiceIsNotFoundFailsWithTheSameCodeAsADelivery()
    {
        _services.Setup(s => s.GetInTenant("mailbox", Tenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(NotificationResultCodes.ByName("ChannelNotFound"), NullLogger<NotificationRuleDeliveryRecipientsTests>.Instance));

        var result = await DeliverIfAddressed(Rule(), Notification());

        result.IsFailure.ShouldBeTrue();
        result.Code.ShouldBe(NotificationResultCodes.ByName("ChannelNotFound"));
    }
}
