using System;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Results;
using Fdw.Services.Notifications.Abstractions;
using Fdw.Services.Notifications.Endpoints;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Notifications.Tests;

/// <summary>
/// FDW-6830: a cancelled read in the notification endpoints answers the HTTP cancel (499), never the not-found (404) it used to be read as.
/// </summary>
public sealed class NotificationEndpointCancelTests
{
    private const int CancelledStatus = 499;
    private static readonly Guid NotificationId = Guid.Parse("bbbbbbbb-0000-0000-0000-0000000000b1");

    private static Result<T> Cancelled<T>() => Fdw.Results.Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<T>();

    private static Result<INotificationImplementationConfiguration> Found()
    {
        var notification = new Mock<INotificationImplementationConfiguration>();
        notification.SetupGet(n => n.Id).Returns(NotificationId);
        notification.SetupGet(n => n.Name).Returns("ops-alerts");
        return Result<INotificationImplementationConfiguration>.Succeeded(notification.Object);
    }

    private sealed class GetNotification(INotificationConfigurationProvider provider)
        : GetNotificationEndpointBase(NullLogger<GetNotificationEndpointBase>.Instance, provider)
    {
        protected override void ConfigureEndpoint()
        {
        }
    }

    private sealed class DeleteNotification(INotificationConfigurationProvider provider)
        : DeleteNotificationEndpointBase(NullLogger<DeleteNotificationEndpointBase>.Instance, provider)
    {
        protected override void ConfigureEndpoint()
        {
        }
    }

    [Fact]
    public async Task GettingANotificationWhoseReadWasCancelledAnswersCancelled()
    {
        var provider = new Mock<INotificationConfigurationProvider>(MockBehavior.Strict);
        provider.Setup(p => p.Get("ops-alerts", It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled<INotificationImplementationConfiguration>());
        var endpoint = Factory.Create<GetNotification>(provider.Object);

        await endpoint.HandleAsync(new NotificationNameRequest { Name = "ops-alerts" }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledStatus);
    }

    // Why the cancel is on the second read: the endpoint reads the notification once to see that it exists and again inside Delete, which is the place
    // FDW-6830 changed. A cancel on the first read, the existence check, is the test below (FDW-7144).
    [Fact]
    public async Task DeletingANotificationWhoseReadWasCancelledAnswersCancelledAndDeletesNothing()
    {
        var provider = new Mock<INotificationConfigurationProvider>(MockBehavior.Strict);
        provider.SetupSequence(p => p.Get("ops-alerts", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Found())
            .ReturnsAsync(Cancelled<INotificationImplementationConfiguration>());
        var endpoint = Factory.Create<DeleteNotification>(provider.Object);

        await endpoint.HandleAsync(new NotificationNameRequest { Name = "ops-alerts" }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledStatus);
    }

    [Fact]
    public async Task DeletingANotificationWhoseExistenceReadWasCancelledAnswersCancelledNotNotFound()
    {
        // FDW-7144: the existence check passed a cancelled read on as "not there", so the delete answered 404.
        var provider = new Mock<INotificationConfigurationProvider>(MockBehavior.Strict);
        provider.Setup(p => p.Get("ops-alerts", It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled<INotificationImplementationConfiguration>());
        var endpoint = Factory.Create<DeleteNotification>(provider.Object);

        await endpoint.HandleAsync(new NotificationNameRequest { Name = "ops-alerts" }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledStatus);
        provider.Verify(p => p.Get("ops-alerts", It.IsAny<CancellationToken>()), Times.Once);
    }
}
