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
/// FDW-8590 (r662): a notification type whose configuration has no mapper can take none of its settings. It is refused when the host starts, and a setting given
/// for it answers the refusal; before, the setting was answered as set while nothing was set.
/// </summary>
public sealed class NotificationSettingsUnmappedTests
{
    private static readonly NotificationSettingField Severity = new("Severity", NotificationSettingTypes.Text, false, false);
    private static readonly NotificationSettingField Secret = new("Token", NotificationSettingTypes.Text, false, true);

    private static INotificationType TypeOf(params NotificationSettingField[] settings)
    {
        var type = new Mock<INotificationType>();
        type.SetupGet(t => t.Name).Returns("Unmapped");
        type.SetupGet(t => t.Settings).Returns(settings);
        type.Setup(t => t.NewConfiguration()).Returns(() => new UnmappedNotificationConfiguration());
        return type.Object;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public void ATypeWhoseConfigurationHasNoMapperIsRefusedAtStartNamingTheTypeAndTheConfiguration()
    {
        var checkedType = NotificationSettings.Check(TypeOf(Severity), NullLogger<NotificationSettingsUnmappedTests>.Instance);

        checkedType.IsFailure.ShouldBeTrue();
        checkedType.Messages[^1].Code.ShouldBe("NOTIFICATION-61031");
        checkedType.CurrentMessage.ShouldNotBeNull().ShouldContain("Unmapped");
        checkedType.CurrentMessage.ShouldContain(nameof(UnmappedNotificationConfiguration));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public void ATypeThatDeclaresOnlySecretSettingsNeedsNoMapper()
    {
        NotificationSettings.Check(TypeOf(Secret), NullLogger<NotificationSettingsUnmappedTests>.Instance).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public void AGivenSettingForAConfigurationWithNoMapperAnswersTheRefusalAndSetsNothing()
    {
        var configuration = new UnmappedNotificationConfiguration();
        var given = new Dictionary<string, JsonElement>(StringComparer.Ordinal) { ["Severity"] = JsonDocument.Parse("\"Warning\"").RootElement };

        var applied = NotificationSettings.Apply(TypeOf(Severity), configuration, given, creating: false, NullLogger<NotificationSettingsUnmappedTests>.Instance);

        applied.IsFailure.ShouldBeTrue();
        applied.Messages[^1].Code.ShouldBe("NOTIFICATION-61031");
        configuration.Severity.ShouldBeEmpty();
    }
}
