using System;
using System.Collections.Generic;
using System.Text.Json;
using Fdw.Services.Notifications.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Notifications.Tests.Services;

/// <summary>
/// FDW-8590: a notification setting the configuration cannot take, because the property is init-only, is refused when the host starts, and where a request gets past
/// that it answers the mapper's failure and not success with nothing set.
/// </summary>
public sealed class NotificationSettingsInitOnlyTests
{
    private static readonly NotificationSettingField Channel = new("Channel", NotificationSettingTypes.Text, false, false);
    private static readonly NotificationSettingField Severity = new("Severity", NotificationSettingTypes.Text, false, false);

    private static INotificationType TypeOf(params NotificationSettingField[] settings)
    {
        var type = new Mock<INotificationType>();
        type.SetupGet(t => t.Name).Returns("InitOnly");
        type.SetupGet(t => t.Settings).Returns(settings);
        type.Setup(t => t.NewConfiguration()).Returns(() => new InitOnlyNotificationConfiguration());
        return type.Object;
    }

    private static Dictionary<string, JsonElement> Given(string name, string json)
        => new(StringComparer.Ordinal) { [name] = JsonDocument.Parse(json).RootElement };

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public void AGivenSettingThatIsInitOnlyAnswersTheFailureAndSetsNothing()
    {
        var configuration = new InitOnlyNotificationConfiguration();

        var applied = NotificationSettings.Apply(TypeOf(Channel), configuration, Given("Channel", "\"mail\""), creating: false, NullLogger<NotificationSettingsInitOnlyTests>.Instance);

        applied.IsFailure.ShouldBeTrue();
        applied.Messages[^1].Code.ShouldBe("MAPPER-60310");
        configuration.Channel.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public void AGivenSettingWithASetterIsSet()
    {
        var configuration = new InitOnlyNotificationConfiguration();

        var applied = NotificationSettings.Apply(TypeOf(Severity), configuration, Given("Severity", "\"Warning\""), creating: false, NullLogger<NotificationSettingsInitOnlyTests>.Instance);

        applied.IsSuccess.ShouldBeTrue(applied.CurrentMessage);
        configuration.Severity.ShouldBe("Warning");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public void ATypeThatDeclaresAnInitOnlySettingIsRefusedAtStartNamingTheTypeAndTheSetting()
    {
        var checkedType = NotificationSettings.Check(TypeOf(Channel, Severity), NullLogger<NotificationSettingsInitOnlyTests>.Instance);

        checkedType.IsFailure.ShouldBeTrue();
        checkedType.Messages[^1].Code.ShouldBe("NOTIFICATION-61030");
        checkedType.CurrentMessage.ShouldNotBeNull().ShouldContain("InitOnly");
        checkedType.CurrentMessage.ShouldContain("Channel");
        checkedType.CurrentMessage.ShouldNotContain("Severity");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public void ATypeWhoseSettingsAllHaveSettersIsNotRefusedAtStart()
    {
        NotificationSettings.Check(TypeOf(Severity), NullLogger<NotificationSettingsInitOnlyTests>.Instance).IsSuccess.ShouldBeTrue();
    }
}
