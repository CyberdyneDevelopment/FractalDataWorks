using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Notifications.Abstractions;
using Fdw.Services.Notifications.Endpoints;
using Fdw.Services.Notifications.Results;
using Fdw.Services.Outbound;
using Fdw.Services.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Notifications.Tests;

/// <summary>
/// FDW-9245: a notification channel that calls an address a caller stated is saved only when the platform administrator's list allows every address
/// it would call. The channel's type states the addresses; a type that cannot is a refusal, never "none"; a type that calls none is asked of nothing.
/// </summary>
public sealed class NotificationAddressGateTests
{
    private static readonly Uri Teams = new("https://contoso.webhook.office.com/webhookb2/abc");
    private static readonly Uri MailServer = new("smtp://mail.example.com:587");
    private static readonly Uri Internal = new("http://10.20.30.40:8080/api");

    private static (Mock<INotificationType> Type, INotificationImplementationConfiguration Channel) Calling(IGenericResult<IReadOnlyList<Uri>> answer)
    {
        var channel = new Mock<INotificationImplementationConfiguration>();
        channel.SetupGet(c => c.Name).Returns("OnCall");
        var type = new Mock<INotificationType>();
        type.SetupGet(t => t.Name).Returns("Teams");
        type.Setup(t => t.AddressesCalled(channel.Object, It.IsAny<ILogger>())).Returns(answer);
        return (type, channel.Object);
    }

    private static IGenericResult<IReadOnlyList<Uri>> Addresses(params Uri[] addresses)
        => GenericResult<IReadOnlyList<Uri>>.Success(addresses);

    private static Mock<IOutboundAddressPolicy> Policy(params Uri[] allowed)
    {
        var policy = new Mock<IOutboundAddressPolicy>(MockBehavior.Strict);
        policy
            .Setup(p => p.Check(It.IsAny<Uri>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Uri address, CancellationToken _) => Array.IndexOf(allowed, address) >= 0
                ? GenericResult.Success()
                : GenericResult.Failure(
                    ServicesResultCodes.ByName("OutboundAddressNotAllowed"),
                    ResultDetails.Create("address", address.ToString(), "setting", "AllowedOutboundAddresses")));
        return policy;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Notifications.FDW9245")]
    public async Task AChannelWhoseAddressesAreAllowedIsAdmitted()
    {
        var (type, channel) = Calling(Addresses(Teams, MailServer));

        var result = await NotificationAddressGate.Admit(type.Object, channel, Policy(Teams, MailServer).Object, NullLogger.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Notifications.FDW9245")]
    public async Task AChannelWhoseAddressIsNotAllowedIsRefusedWithTheCodeForIt()
    {
        var (type, channel) = Calling(Addresses(Internal));

        var result = await NotificationAddressGate.Admit(type.Object, channel, Policy(Teams).Object, NullLogger.Instance, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(message => message.Code == "SERVICES-20190");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Notifications.FDW9245")]
    public async Task OneAddressNotAllowedRefusesAChannelThatCallsAnAllowedOneToo()
    {
        var (type, channel) = Calling(Addresses(Teams, Internal));

        var result = await NotificationAddressGate.Admit(type.Object, channel, Policy(Teams).Object, NullLogger.Instance, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Notifications.FDW9245")]
    public async Task AChannelTypeThatCannotDecideItsAddressesIsRefusedAndTheListIsNeverAsked()
    {
        var undetermined = GenericResult<IReadOnlyList<Uri>>.Failure(
            NotificationResultCodes.ByName("NotificationAddressUndetermined"),
            ResultDetails.Create("name", "OnCall", "reason", "the address is not absolute"));
        var (type, channel) = Calling(undetermined);
        var policy = new Mock<IOutboundAddressPolicy>(MockBehavior.Strict);

        var result = await NotificationAddressGate.Admit(type.Object, channel, policy.Object, NullLogger.Instance, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(message => message.Code == "NOTIFICATION-21005");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Notifications.FDW9245")]
    public async Task AChannelThatCallsNoAddressIsAdmittedWithoutAskingTheList()
    {
        var (type, channel) = Calling(Addresses());
        var policy = new Mock<IOutboundAddressPolicy>(MockBehavior.Strict);

        var result = await NotificationAddressGate.Admit(type.Object, channel, policy.Object, NullLogger.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
    }
}
