using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Notifications.Abstractions;
using Fdw.Services.Notifications.Configuration;
using Fdw.Services.Notifications.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Notifications.Tests.Services;

/// <summary>
/// Tests for <see cref="SqlUserNotificationPreferenceService"/>: the DataGateway-backed
/// query/upsert logic behind <see cref="IUserNotificationPreferenceService"/> — natural-key
/// matching (NotificationType + Channel, case-insensitive), the insert-vs-update branch, write
/// failure propagation, exception handling, and cancellation semantics.
/// </summary>
public sealed class SqlUserNotificationPreferenceServiceTests
{
    private static UserNotificationPreferenceConfiguration Row(
        Guid userId, string notificationType, string channel, bool isEnabled) =>
        new()
        {
            UserId = userId,
            NotificationType = notificationType,
            Channel = channel,
            IsEnabled = isEnabled,
            IsCurrent = true,
            IsDeleted = false,
        };

    private static void SetupQuery(
        Mock<IConfigurationGateway> gateway,
        Result<IEnumerable<UserNotificationPreferenceConfiguration>> result)
    {
        gateway.Setup(g => g.Execute<IEnumerable<UserNotificationPreferenceConfiguration>>(
                It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(result);
    }

    private static void SetupQuerySequence(
        Mock<IConfigurationGateway> gateway,
        params Result<IEnumerable<UserNotificationPreferenceConfiguration>>[] results)
    {
        var sequence = gateway.SetupSequence(g => g.Execute<IEnumerable<UserNotificationPreferenceConfiguration>>(
            It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()));
        foreach (var result in results)
        {
            sequence = sequence.ReturnsAsync(result);
        }
    }

    private static void SetupWrite(Mock<IConfigurationGateway> gateway, Result<int> result)
    {
        gateway.Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(result);
    }

    private static void SetupWriteCapturingCommandType(Mock<IConfigurationGateway> gateway, Result<int> result, List<string> capturedCommandTypes)
    {
        gateway.Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Callback<IDataCommand, DataStoreTarget, CancellationToken>((cmd, _, _) => capturedCommandTypes.Add(cmd.CommandType))
            .ReturnsAsync(result);
    }

    // A stub rather than the real provider: this fixture is about what the service does with a
    // gateway, not about how one is supplied.
    private sealed class StubGatewayProvider(IConfigurationGateway gateway) : IConfigurationGatewayProvider
    {
        public List<string> Asked { get; } = [];

        public int KeyChunkSize => 1000;

        public Result<IConfigurationGateway> Get(string connectionName)
        {
            Asked.Add(connectionName);
            return Result<IConfigurationGateway>.Succeeded(gateway);
        }

        public Result Register(IConfigurationGateway other) => throw new NotSupportedException();
    }

    private static StubGatewayProvider GatewayProviderFor(IConfigurationGateway gateway) =>
        new(gateway);

    private static SqlUserNotificationPreferenceService CreateService(Mock<IConfigurationGateway> gateway) =>
        new(GatewayProviderFor(gateway.Object), NullLogger<SqlUserNotificationPreferenceService>.Instance);

    // ──────────────────────────────────────────── Constructor ───────────────────────────────────────────

    [Fact]
    [Trait("Priority", "P2")]
    [Trait("Category", "DataIntegrity")]
    public void ConstructorSucceedsWhenLoggerIsNull()
    {
        // Arrange
        var gateway = new Mock<IConfigurationGateway>();

        // Act
        var sut = new SqlUserNotificationPreferenceService(GatewayProviderFor(gateway.Object), null);

        // Assert
        sut.ShouldNotBeNull();
    }

    // ─────────────────────────────────────────── GetPreferences ─────────────────────────────────────────

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task GetPreferencesReturnsMappedPreferencesWhenTheQuerySucceeds()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var gateway = new Mock<IConfigurationGateway>();
        SetupQuery(gateway, Result<IEnumerable<UserNotificationPreferenceConfiguration>>.Succeeded([
            Row(userId, "PipelineFailure", "Email", true),
            Row(userId, "ScheduleMissed", "InApp", false),
        ]));
        var sut = CreateService(gateway);

        // Act
        var result = await sut.GetPreferences(userId, TestContext.Current.CancellationToken);

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldNotBeNull();
        resultValue.Count.ShouldBe(2);
        resultValue.Any(p => p.NotificationType == "PipelineFailure" && p.Channel == "Email" && p.IsEnabled).ShouldBeTrue();
        resultValue.Any(p => p.NotificationType == "ScheduleMissed" && p.Channel == "InApp" && !p.IsEnabled).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P2")]
    [Trait("Category", "DataIntegrity")]
    public async Task GetPreferencesReturnsEmptyListWhenNoRowsMatch()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var gateway = new Mock<IConfigurationGateway>();
        SetupQuery(gateway, Result<IEnumerable<UserNotificationPreferenceConfiguration>>.Succeeded(Array.Empty<UserNotificationPreferenceConfiguration>()));
        var sut = CreateService(gateway);

        // Act
        var result = await sut.GetPreferences(userId, TestContext.Current.CancellationToken);

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task GetPreferencesReturnsFailureWhenTheQueryFails()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var gateway = new Mock<IConfigurationGateway>();
        SetupQuery(gateway, Failure.From(Mock.Of<Fdw.Messages.IGenericMessage>(m => m.Message == "connection lost")));
        var sut = CreateService(gateway);

        // Act
        var result = await sut.GetPreferences(userId, TestContext.Current.CancellationToken);

        // Assert
        result.HasSucceeded(out _).ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull();
        result.CurrentMessage.ShouldContain("Failed to query notification preferences");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task GetPreferencesReturnsFailureWhenTheGatewayThrows()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var gateway = new Mock<IConfigurationGateway>();
        gateway.Setup(g => g.Execute<IEnumerable<UserNotificationPreferenceConfiguration>>(
                It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("boom"));
        var sut = CreateService(gateway);

        // Act
        var result = await sut.GetPreferences(userId, TestContext.Current.CancellationToken);

        // Assert
        result.HasSucceeded(out _).ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull();
        result.CurrentMessage.ShouldContain("Failed to query notification preferences");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task GetPreferencesItsCallerCancelledComesBackCancelled()
    {
        // FDW-6066: a cancel of the caller's own token is returned as a cancel, not thrown at the caller.
        using var caller = new CancellationTokenSource();
        await caller.CancelAsync();
        var gateway = new Mock<IConfigurationGateway>(MockBehavior.Strict);
        gateway.Setup(g => g.Execute<IEnumerable<UserNotificationPreferenceConfiguration>>(
                It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new OperationCanceledException(caller.Token));

        var result = await CreateService(gateway).GetPreferences(Guid.NewGuid(), caller.Token);

        result.IsCancelled.ShouldBeTrue();
        result.IsFailure.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task GetPreferencesTreatsACancellationTheCallerDidNotAskForAsAFailedQuery()
    {
        var gateway = new Mock<IConfigurationGateway>(MockBehavior.Strict);
        gateway.Setup(g => g.Execute<IEnumerable<UserNotificationPreferenceConfiguration>>(
                It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new OperationCanceledException("gave up on its own"));

        var result = await CreateService(gateway).GetPreferences(Guid.NewGuid(), TestContext.Current.CancellationToken);

        result.IsCancelled.ShouldBeFalse();
        result.IsFailure.ShouldBeTrue();
        result.ResultCode().ShouldBe(71006);
    }

    // ─────────────────────────────────────────── SavePreferences ────────────────────────────────────────

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task SavePreferencesReturnsFailureAndNeverWritesWhenTheInitialQueryFails()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var gateway = new Mock<IConfigurationGateway>();
        SetupQuery(gateway, Failure.From(Mock.Of<Fdw.Messages.IGenericMessage>(m => m.Message == "connection lost")));
        var sut = CreateService(gateway);
        var preferences = new List<NotificationPreference>
        {
            new() { NotificationType = "PipelineFailure", Channel = "Email", IsEnabled = true },
        };

        // Act
        var result = await sut.SavePreferences(userId, preferences, TestContext.Current.CancellationToken);

        // Assert
        result.HasSucceeded(out _).ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull();
        result.CurrentMessage.ShouldContain("Failed to query notification preferences");
        gateway.Verify(
            g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task SavePreferencesInsertsWhenNoExistingRowMatchesAndReturnsTheRoundTrippedResult()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var gateway = new Mock<IConfigurationGateway>();
        SetupQuerySequence(
            gateway,
            Result<IEnumerable<UserNotificationPreferenceConfiguration>>.Succeeded(Array.Empty<UserNotificationPreferenceConfiguration>()),
            Result<IEnumerable<UserNotificationPreferenceConfiguration>>.Succeeded([
                Row(userId, "PipelineFailure", "Email", true),
            ]));
        var capturedCommandTypes = new List<string>();
        SetupWriteCapturingCommandType(gateway, Result<int>.Succeeded(1), capturedCommandTypes);
        var sut = CreateService(gateway);
        var preferences = new List<NotificationPreference>
        {
            new() { NotificationType = "PipelineFailure", Channel = "Email", IsEnabled = true },
        };

        // Act
        var result = await sut.SavePreferences(userId, preferences, TestContext.Current.CancellationToken);

        // Assert — round-tripped from the second query, not the echoed input.
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldNotBeNull();
        resultValue.Count.ShouldBe(1);
        resultValue[0].NotificationType.ShouldBe("PipelineFailure");
        capturedCommandTypes.ShouldHaveSingleItem();
        capturedCommandTypes[0].ShouldBe("Insert");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task SavePreferencesUpdatesWhenAnExistingRowMatchesNotificationTypeAndChannel()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var gateway = new Mock<IConfigurationGateway>();
        SetupQuerySequence(
            gateway,
            Result<IEnumerable<UserNotificationPreferenceConfiguration>>.Succeeded([
                Row(userId, "PipelineFailure", "Email", false),
            ]),
            Result<IEnumerable<UserNotificationPreferenceConfiguration>>.Succeeded([
                Row(userId, "PipelineFailure", "Email", true),
            ]));
        var capturedCommandTypes = new List<string>();
        SetupWriteCapturingCommandType(gateway, Result<int>.Succeeded(1), capturedCommandTypes);
        var sut = CreateService(gateway);
        var preferences = new List<NotificationPreference>
        {
            new() { NotificationType = "PipelineFailure", Channel = "Email", IsEnabled = true },
        };

        // Act
        var result = await sut.SavePreferences(userId, preferences, TestContext.Current.CancellationToken);

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldNotBeNull();
        resultValue[0].IsEnabled.ShouldBeTrue();
        capturedCommandTypes.ShouldHaveSingleItem();
        capturedCommandTypes[0].ShouldBe("Update");
    }

    [Fact]
    [Trait("Priority", "P2")]
    [Trait("Category", "DataIntegrity")]
    public async Task SavePreferencesMatchesExistingRowsCaseInsensitivelyOnNotificationTypeAndChannel()
    {
        // Arrange — existing row is lowercase; the incoming preference uses different casing.
        var userId = Guid.NewGuid();
        var gateway = new Mock<IConfigurationGateway>();
        SetupQuerySequence(
            gateway,
            Result<IEnumerable<UserNotificationPreferenceConfiguration>>.Succeeded([
                Row(userId, "pipelinefailure", "email", false),
            ]),
            Result<IEnumerable<UserNotificationPreferenceConfiguration>>.Succeeded([
                Row(userId, "pipelinefailure", "email", true),
            ]));
        var capturedCommandTypes = new List<string>();
        SetupWriteCapturingCommandType(gateway, Result<int>.Succeeded(1), capturedCommandTypes);
        var sut = CreateService(gateway);
        var preferences = new List<NotificationPreference>
        {
            new() { NotificationType = "PipelineFailure", Channel = "Email", IsEnabled = true },
        };

        // Act
        await sut.SavePreferences(userId, preferences, TestContext.Current.CancellationToken);

        // Assert — case-insensitive natural-key match routes to Update, not Insert.
        capturedCommandTypes.ShouldHaveSingleItem();
        capturedCommandTypes[0].ShouldBe("Update");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task SavePreferencesReturnsFailureWhenTheUpdateWriteFails()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var gateway = new Mock<IConfigurationGateway>();
        SetupQuery(gateway, Result<IEnumerable<UserNotificationPreferenceConfiguration>>.Succeeded([
            Row(userId, "PipelineFailure", "Email", false),
        ]));
        SetupWrite(gateway, Failure.From(Mock.Of<Fdw.Messages.IGenericMessage>(m => m.Message == "write failed")));
        var sut = CreateService(gateway);
        var preferences = new List<NotificationPreference>
        {
            new() { NotificationType = "PipelineFailure", Channel = "Email", IsEnabled = true },
        };

        // Act
        var result = await sut.SavePreferences(userId, preferences, TestContext.Current.CancellationToken);

        // Assert
        result.HasSucceeded(out _).ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull();
        result.CurrentMessage.ShouldContain("Failed to persist notification preference");
        result.Messages.ShouldContain(message => message.Message == "write failed");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task SavePreferencesReturnsFailureWhenTheInsertWriteFails()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var gateway = new Mock<IConfigurationGateway>();
        SetupQuery(gateway, Result<IEnumerable<UserNotificationPreferenceConfiguration>>.Succeeded(Array.Empty<UserNotificationPreferenceConfiguration>()));
        SetupWrite(gateway, Failure.From(Mock.Of<Fdw.Messages.IGenericMessage>(m => m.Message == "write failed")));
        var sut = CreateService(gateway);
        var preferences = new List<NotificationPreference>
        {
            new() { NotificationType = "PipelineFailure", Channel = "Email", IsEnabled = true },
        };

        // Act
        var result = await sut.SavePreferences(userId, preferences, TestContext.Current.CancellationToken);

        // Assert
        result.HasSucceeded(out _).ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull();
        result.CurrentMessage.ShouldContain("Failed to persist notification preference");
        result.Messages.ShouldContain(message => message.Message == "write failed");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task SavePreferencesReturnsFailureWhenAnExceptionIsThrownDuringSave()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var gateway = new Mock<IConfigurationGateway>();
        SetupQuery(gateway, Result<IEnumerable<UserNotificationPreferenceConfiguration>>.Succeeded(Array.Empty<UserNotificationPreferenceConfiguration>()));
        gateway.Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("write boom"));
        var sut = CreateService(gateway);
        var preferences = new List<NotificationPreference>
        {
            new() { NotificationType = "PipelineFailure", Channel = "Email", IsEnabled = true },
        };

        // Act
        var result = await sut.SavePreferences(userId, preferences, TestContext.Current.CancellationToken);

        // Assert
        result.HasSucceeded(out _).ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull();
        result.CurrentMessage.ShouldContain("Failed to query notification preferences");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task SavePreferencesItsCallerCancelledComesBackCancelled()
    {
        // FDW-6066: a cancel of the caller's own token is returned as a cancel, not thrown at the caller.
        using var caller = new CancellationTokenSource();
        await caller.CancelAsync();
        var gateway = new Mock<IConfigurationGateway>(MockBehavior.Strict);
        gateway.Setup(g => g.Execute<IEnumerable<UserNotificationPreferenceConfiguration>>(
                It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new OperationCanceledException(caller.Token));
        var preferences = new List<NotificationPreference>
        {
            new() { NotificationType = "PipelineFailure", Channel = "Email", IsEnabled = true },
        };

        var result = await CreateService(gateway).SavePreferences(Guid.NewGuid(), preferences, caller.Token);

        result.IsCancelled.ShouldBeTrue();
        result.IsFailure.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task SavePreferencesTreatsACancellationTheCallerDidNotAskForAsAFailedQuery()
    {
        var gateway = new Mock<IConfigurationGateway>(MockBehavior.Strict);
        gateway.Setup(g => g.Execute<IEnumerable<UserNotificationPreferenceConfiguration>>(
                It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new OperationCanceledException("gave up on its own"));
        var preferences = new List<NotificationPreference>
        {
            new() { NotificationType = "PipelineFailure", Channel = "Email", IsEnabled = true },
        };

        var result = await CreateService(gateway).SavePreferences(Guid.NewGuid(), preferences, TestContext.Current.CancellationToken);

        result.IsCancelled.ShouldBeFalse();
        result.IsFailure.ShouldBeTrue();
        result.ResultCode().ShouldBe(71006);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task ACancelledQueryPassesUpAsCancelledNotAsAFailedQuery()
    {
        // FDW-6830: a cancelled query is not QueryFailed.
        var gateway = new Mock<IConfigurationGateway>();
        SetupQuery(gateway, Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<IEnumerable<UserNotificationPreferenceConfiguration>>());
        var sut = CreateService(gateway);

        var result = await sut.GetPreferences(Guid.NewGuid(), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }
}
