using Fdw.Services.Notifications.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Notifications.Tests.Services;

/// <summary>
/// FDW-2931: the collection's NotFound sentinel is generated and built with default constructor arguments, so building the collection is
/// the proof that every argument of <see cref="NotificationTypeBase{TService, TFactory, TConfiguration}"/> tolerates a default. A
/// constructor that rejected one aborted every host at start, before it logged.
/// </summary>
public sealed class NotificationServiceTypesSentinelTests
{

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void NotFoundSentinelDeclaresNoSettings()
    {
        NotificationServiceTypes.NotFound.Settings.ShouldBeEmpty();
    }

    // FDW-9245: a notification of a type nobody registered cannot say what it calls, so the answer is a refusal, never "calls nothing", which would admit it. The member is
    // protected, so the generator stubs it only because the NotFound sentinel states it by hand.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void NotFoundSentinelRefusesToSayWhatAnUnregisteredTypesNotificationCalls()
    {
        var channel = new Mock<INotificationImplementationConfiguration>();
        channel.SetupGet(c => c.Name).Returns("Ops");

        var called = NotificationServiceTypes.NotFound.AddressesCalled(channel.Object, NullLogger.Instance);

        called.IsFailure.ShouldBeTrue();
        called.Code.ShouldNotBeNull().Name.ShouldBe("NotificationAddressUndetermined");
    }
}
