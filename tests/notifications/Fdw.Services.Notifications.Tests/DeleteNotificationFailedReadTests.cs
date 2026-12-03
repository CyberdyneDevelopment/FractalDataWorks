using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Notifications.Abstractions;
using Fdw.Services.Notifications.Endpoints;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Notifications.Tests;

/// <summary>
/// FDW-7144: a delete reads the notification to see that it is there. A read that failed (a cancel, a store that is down) is the read's own failure,
/// passed up whole, and never "not there" (404). Stand-ins are strict: a call the delete is not expected to make fails the test.
/// </summary>
public sealed class DeleteNotificationFailedReadTests
{
    private sealed class Probe(INotificationConfigurationProvider provider)
        : DeleteNotificationEndpointBase(NullLogger<DeleteNotificationEndpointBase>.Instance, provider)
    {
        public Task<IGenericResult<bool>> Exists(string name, CancellationToken ct) => CheckExistsForDelete(new NotificationNameRequest { Name = name }, ct);

        public Task<IGenericResult> Remove(string name, CancellationToken ct) => Delete(new NotificationNameRequest { Name = name }, ct);
    }

    private static Mock<INotificationConfigurationProvider> Reading(IGenericResult<INotificationImplementationConfiguration> answer)
    {
        var provider = new Mock<INotificationConfigurationProvider>(MockBehavior.Strict);
        provider.Setup(p => p.Get("ops-alerts", It.IsAny<CancellationToken>())).ReturnsAsync(answer);
        return provider;
    }

    private static IGenericResult<INotificationImplementationConfiguration> Failed() =>
        GenericResult<INotificationImplementationConfiguration>.Failure(new GenericMessage("the store is down"));

    [Fact]
    public async Task AFailedExistenceReadIsPassedUpAndNotAnsweredAsNotThere()
    {
        var exists = await new Probe(Reading(Failed()).Object).Exists("ops-alerts", TestContext.Current.CancellationToken);

        exists.IsFailure.ShouldBeTrue();
        exists.CurrentMessage.ShouldBe("the store is down");
    }

    [Fact]
    public async Task AReadThatFindsNothingStillAnswersNotThere()
    {
        var exists = await new Probe(Reading(GenericResult<INotificationImplementationConfiguration>.Success(null!)).Object).Exists("ops-alerts", TestContext.Current.CancellationToken);

        exists.IsSuccess.ShouldBeTrue();
        exists.Value.ShouldBeFalse();
    }

    [Fact]
    public async Task AFailedReadInsideTheDeleteIsPassedUpAndNothingIsDeleted()
    {
        var removed = await new Probe(Reading(Failed()).Object).Remove("ops-alerts", TestContext.Current.CancellationToken);

        removed.IsFailure.ShouldBeTrue();
        removed.CurrentMessage.ShouldBe("the store is down");
    }
}
