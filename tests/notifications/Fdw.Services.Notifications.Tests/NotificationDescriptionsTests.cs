using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Data.Abstractions.Mappers.PocoMappers;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Notifications.Abstractions;
using Fdw.Services.Notifications.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Notifications.Tests;

/// <summary>
/// A notification's description lives in the descriptions table and not on <c>notify.Notification</c> (FDW-7203, a group of FDW-6208): the provider describes the notification in the unit of
/// its save, fills the text once for every set of composed notifications and removes it with the notification; a page of domain records joins its text in its query (FDW-8145). The writer and
/// reader are strict stand-ins; <c>DescriptionServiceTests</c> covers what they do.
/// </summary>
[Trait("Category", "Descriptions")]
public sealed class NotificationDescriptionsTests
{
    private static readonly Guid First = Guid.Parse("00000000-0000-0000-0000-0000000007a1");
    private static readonly Guid Second = Guid.Parse("00000000-0000-0000-0000-0000000007a2");

    private readonly Mock<IDescriptionWriter> _writer = new(MockBehavior.Strict);
    private readonly Mock<IDescriptionReader> _reader = new(MockBehavior.Strict);

    private NotificationConfigurationProvider Provider()
        => new(
            NullLogger<NotificationConfigurationProvider>.Instance, new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict).Object, "PlatformConfiguration", "notify", "Notification",
            _writer.Object, _reader.Object, new Mock<IDescriptionQueries>(MockBehavior.Strict).Object);

    private sealed class UndescribedNotification : INotificationImplementationConfiguration
    {
        public Guid Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public string Domain { get; set; } = string.Empty;

        public string Implementation { get; set; } = "GraphMail";

        public bool IsEnabled { get; set; }

        public string? SecretManagerName { get; set; }

        public string? SecretKeyName { get; set; }

        public Guid? SecretReferenceStatedBy { get; set; }
    }

    private static Fdw.Services.Notifications.System.SystemNotificationConfiguration Record(Guid id, string name, string? text = null)
        => new() { Id = id, Name = name, Description = text };

    // The reader answers with the texts it holds, put on each record through the provider's own Id and fill delegates.
    private void TheReaderHolds<T>(Dictionary<Guid, string> texts)
        => _reader
            .Setup(r => r.Fill("Notification", "Text", It.IsAny<IReadOnlyList<T>>(), It.IsAny<Func<T, Guid>>(), It.IsAny<Action<T, string>>(), It.IsAny<CancellationToken>()))
            .Callback<string, string, IReadOnlyList<T>, Func<T, Guid>, Action<T, string>, CancellationToken>(
                (_, _, things, idOf, fill, _) =>
                {
                    foreach (var thing in things)
                    {
                        if (texts.TryGetValue(idOf(thing), out var text)) fill(thing, text);
                    }
                })
            .ReturnsAsync(GenericResult.Success());

    private void TheReaderFails<T>()
        => _reader
            .Setup(r => r.Fill("Notification", "Text", It.IsAny<IReadOnlyList<T>>(), It.IsAny<Func<T, Guid>>(), It.IsAny<Action<T, string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Failure(new Fdw.Messages.GenericMessage("language not stated")));

    [Fact]
    [Trait("Priority", "P0")]
    public void TheProviderDeclaresTheWriteReadAndPageObserversAndTheRemovalSoEveryPathOfTheBaseCallsThem()
    {
        var provider = Provider();

        provider.ShouldBeAssignableTo<IConfigurationWriteObserver<INotificationImplementationConfiguration>>();
        provider.ShouldBeAssignableTo<IConfigurationReadObserver<INotificationImplementationConfiguration>>();
        provider.ShouldBeAssignableTo<IReferencedConfigurationProvider<INotificationImplementationConfiguration>>();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void TheDomainRecordsMapperHasNoDescriptionSoNoReadSelectsTheColumnAndNoSaveWritesIt()
    {
        var mapper = PocoMapperCollection.ByName(nameof(NotificationDomainConfiguration));

        mapper.ShouldNotBeSameAs(PocoMapperCollection.NotFound);
        mapper.GetPropertyNames().ShouldNotContain("Description");
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("Where a dev failure is announced")]
    [InlineData(null)]
    [InlineData("")]
    public async Task ASavedNotificationIsDescribedUnderTheTypeWithTheTextItCarriesOrNone(string? text)
    {
        _writer
            .Setup(w => w.Describe("Notification", "Text", First, "DevConsole", text, It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Success());

        var written = await Provider().Written(Record(First, "DevConsole", text), null!, TestContext.Current.CancellationToken);

        written.IsSuccess.ShouldBeTrue();
        _writer.VerifyAll();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ANotificationWhoseKindHoldsNoDescriptionIsSavedWithoutTouchingTheStoredText()
    {
        var written = await Provider().Written(new UndescribedNotification { Id = First, Name = "Mail" }, null!, TestContext.Current.CancellationToken);

        written.IsSuccess.ShouldBeTrue(written.CurrentMessage);
        _writer.VerifyNoOtherCalls();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AFillOverNotificationsOfAKindThatHoldsNoDescriptionPutsTheTextOnlyOnThoseThatHoldOne()
    {
        var things = new List<INotificationImplementationConfiguration> { new UndescribedNotification { Id = First, Name = "Mail" }, Record(Second, "other") };
        TheReaderHolds<INotificationImplementationConfiguration>(new Dictionary<Guid, string> { [First] = "Sends the mail", [Second] = "Where a dev failure is announced" });

        var read = await Provider().Read(things, null, TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        ((IDescribedConfiguration)things[1]).Description.ShouldBe("Where a dev failure is announced");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AFailedDescriptionFailsTheSaveSoItsUnitRollsBack()
    {
        _writer
            .Setup(w => w.Describe("Notification", "Text", First, "DevConsole", "Where a dev failure is announced", It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Failure(new Fdw.Messages.GenericMessage("language not stated")));

        var written = await Provider().Written(Record(First, "DevConsole", "Where a dev failure is announced"), null!, TestContext.Current.CancellationToken);

        written.IsFailure.ShouldBeTrue();
        written.CurrentMessage.ShouldNotBeNull().ShouldContain("language not stated");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task OneFillPutsTheTextOnEveryComposedNotificationAndOneWithNoneStaysEmpty()
    {
        var things = new List<INotificationImplementationConfiguration> { Record(First, "DevConsole"), Record(Second, "other") };
        TheReaderHolds<INotificationImplementationConfiguration>(new Dictionary<Guid, string> { [First] = "Where a dev failure is announced" });

        var read = await Provider().Read(things, null, TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue();
        ((IDescribedConfiguration)things[0]).Description.ShouldBe("Where a dev failure is announced");
        ((IDescribedConfiguration)things[1]).Description.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AFailedFillFailsTheReadOfComposedNotifications()
    {
        TheReaderFails<INotificationImplementationConfiguration>();

        var composed = await Provider().Read([Record(Second, "other")], null, TestContext.Current.CancellationToken);

        composed.IsFailure.ShouldBeTrue();
        composed.CurrentMessage.ShouldNotBeNull().ShouldContain("language not stated");
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task EachReadPassesTheCallersTokenToTheFill()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        _reader
            .Setup(r => r.Fill("Notification", "Text", It.IsAny<IReadOnlyList<INotificationImplementationConfiguration>>(), It.IsAny<Func<INotificationImplementationConfiguration, Guid>>(), It.IsAny<Action<INotificationImplementationConfiguration, string>>(), cancelled.Token))
            .ReturnsAsync(GenericResult.Success());

        await Provider().Read([Record(First, "DevConsole")], null, cancelled.Token);

        _reader.VerifyAll();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task DeletingANotificationRemovesItsDescriptionsInEveryLanguage()
    {
        _writer.Setup(w => w.DeleteAbout("Notification", First, It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());

        (await Provider().RemoveReferences(First, null!, TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();

        _writer.VerifyAll();
    }
}
