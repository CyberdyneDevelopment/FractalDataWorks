using Fdw.Services.Scheduling.Abstractions.Models;
using Shouldly;
using Xunit;

namespace Fdw.Services.Scheduling.Abstractions.Tests.Models;

public class ScheduleValidationTests
{
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Scheduling")]
    public void ValidateFailsWhenIdIsNull()
    {
        // Arrange - Create schedule with valid trigger but force null Id via Create with null
        var trigger = Trigger.CreateCron("Test Trigger", "0 9 * * *");
        var config = new { Setting = "Value" };

        Should.Throw<ArgumentException>(() =>
            Schedule.Create(
                id: null!,
                name: "Test",
                processType: "Process",
                processConfiguration: config,
                trigger: trigger,
                createdAt: DateTime.UtcNow,
                updatedAt: DateTime.UtcNow,
                isActive: true
            ));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Scheduling")]
    public void ValidateFailsWhenIdIsWhitespace()
    {
        // Arrange
        var trigger = Trigger.CreateCron("Test Trigger", "0 9 * * *");
        var config = new { Setting = "Value" };

        Should.Throw<ArgumentException>(() =>
            Schedule.Create(
                id: "   ",
                name: "Test",
                processType: "Process",
                processConfiguration: config,
                trigger: trigger,
                createdAt: DateTime.UtcNow,
                updatedAt: DateTime.UtcNow,
                isActive: true
            ));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Scheduling")]
    public void ValidateFailsWhenNameIsWhitespace()
    {
        // Arrange
        var trigger = Trigger.CreateCron("Test Trigger", "0 9 * * *");
        var config = new { Setting = "Value" };

        Should.Throw<ArgumentException>(() =>
            Schedule.Create(
                id: "test-id",
                name: "   ",
                processType: "Process",
                processConfiguration: config,
                trigger: trigger,
                createdAt: DateTime.UtcNow,
                updatedAt: DateTime.UtcNow,
                isActive: true
            ));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Scheduling")]
    public void ExtractsCronExpressionFromTriggerConfiguration()
    {
        // Arrange
        var trigger = Trigger.CreateCron("Test Trigger", "0 9 * * *");
        var config = new { Setting = "Value" };

        // Act
        var schedule = Schedule.CreateNew(
            name: "Test",
            processType: "Process",
            processConfiguration: config,
            trigger: trigger,
            isActive: true
        );

        // Assert
        schedule.CronExpression.ShouldBe("0 9 * * *");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Scheduling")]
    public void ExtractsTimeZoneFromTriggerConfiguration()
    {
        // Arrange
        var trigger = Trigger.CreateCron("Test Trigger", "0 9 * * *", "America/New_York");
        var config = new { Setting = "Value" };

        // Act
        var schedule = Schedule.CreateNew(
            name: "Test",
            processType: "Process",
            processConfiguration: config,
            trigger: trigger,
            isActive: true
        );

        // Assert
        schedule.TimeZoneId.ShouldBe("America/New_York");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Scheduling")]
    public void ANonCronTriggerGivesTheScheduleNoCronExpression()
    {
        // Arrange
        var trigger = Trigger.CreateManual("Test Trigger");
        var config = new { Setting = "Value" };

        // Act
        var schedule = Schedule.CreateNew(
            name: "Test",
            processType: "Process",
            processConfiguration: config,
            trigger: trigger,
            isActive: true
        );

        // Assert
        schedule.CronExpression.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Scheduling")]
    public void ATriggerWithoutATimeZoneGivesTheScheduleNoTimeZone()
    {
        // Arrange
        var trigger = Trigger.CreateManual("Test Trigger");
        var config = new { Setting = "Value" };

        // Act
        var schedule = Schedule.CreateNew(
            name: "Test",
            processType: "Process",
            processConfiguration: config,
            trigger: trigger,
            isActive: true
        );

        // Assert
        schedule.TimeZoneId.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Scheduling")]
    public void EqualsReturnsFalseForNull()
    {
        // Arrange
        var trigger = Trigger.CreateCron("Test Trigger", "0 9 * * *");
        var config = new { Setting = "Value" };
        var schedule = Schedule.CreateNew("Test", "Process", config, trigger, isActive: true);

        // Act & Assert
        schedule.Equals(null).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Scheduling")]
    public void EqualsReturnsFalseForDifferentType()
    {
        // Arrange
        var trigger = Trigger.CreateCron("Test Trigger", "0 9 * * *");
        var config = new { Setting = "Value" };
        var schedule = Schedule.CreateNew("Test", "Process", config, trigger, isActive: true);

        // Act & Assert
        schedule.Equals("not a schedule").ShouldBeFalse();
    }
}
