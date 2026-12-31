using System;
using Fdw.Services.Scheduling.Abstractions.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Scheduling.Abstractions.Tests.Logging;

public class SchedulingLoggerTests
{
    private readonly ILogger<SchedulingLoggerTests> _logger = NullLogger<SchedulingLoggerTests>.Instance;

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Scheduling")]
    public void JobScheduledWithoutParametersReturnsMessage()
    {
        // Act
        var message = SchedulingLogger<SchedulingLoggerTests>.JobScheduled(_logger);

        // Assert
        message.ShouldNotBeNull();
        message.Message.ShouldContain("scheduled");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Scheduling")]
    public void JobScheduledWithJobIdReturnsMessage()
    {
        // Act
        var message = SchedulingLogger<SchedulingLoggerTests>.JobScheduled(_logger, "job-123");

        // Assert
        message.ShouldNotBeNull();
        message.Message.ShouldContain("job-123");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Scheduling")]
    public void JobFailedWithoutParametersReturnsMessage()
    {
        // Act
        var message = SchedulingLogger<SchedulingLoggerTests>.JobFailed(_logger);

        // Assert
        message.ShouldNotBeNull();
        message.Message.ShouldContain("failed");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Scheduling")]
    public void JobFailedWithDetailsReturnsMessage()
    {
        // Act
        var message = SchedulingLogger<SchedulingLoggerTests>.JobFailed(_logger, "job-123", "Connection timeout");

        // Assert
        message.ShouldNotBeNull();
        message.Message.ShouldContain("job-123");
        message.Message.ShouldContain("Connection timeout");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Scheduling")]
    public void JobCompletedWithoutParametersReturnsMessage()
    {
        // Act
        var message = SchedulingLogger<SchedulingLoggerTests>.JobCompleted(_logger);

        // Assert
        message.ShouldNotBeNull();
        message.Message.ShouldContain("completed");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Scheduling")]
    public void JobCompletedWithDetailsReturnsMessage()
    {
        // Act
        var message = SchedulingLogger<SchedulingLoggerTests>.JobCompleted(_logger, "job-123", 1500);

        // Assert
        message.ShouldNotBeNull();
        message.Message.ShouldContain("job-123");
        message.Message.ShouldContain("1500");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Scheduling")]
    public void CronExpressionRequiredReturnsMessage()
    {
        // Act
        var message = SchedulingLogger<SchedulingLoggerTests>.CronExpressionRequired(_logger, "CronExpression");

        // Assert
        message.ShouldNotBeNull();
        message.Message.ShouldContain("Cron expression");
        message.Message.ShouldContain("CronExpression");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Scheduling")]
    public void InvalidCronExpressionFormatReturnsMessage()
    {
        // Act
        var message = SchedulingLogger<SchedulingLoggerTests>.InvalidCronExpressionFormat(_logger, "Too few fields", "0 9 *");

        // Assert
        message.ShouldNotBeNull();
        message.Message.ShouldContain("Too few fields");
        message.Message.ShouldContain("0 9 *");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Scheduling")]
    public void InvalidCronExpressionReturnsMessage()
    {
        // Act
        var message = SchedulingLogger<SchedulingLoggerTests>.InvalidCronExpression(_logger, "Invalid day", "0 9 * * 8");

        // Assert
        message.ShouldNotBeNull();
        message.Message.ShouldContain("Invalid day");
        message.Message.ShouldContain("0 9 * * 8");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Scheduling")]
    public void CronExpressionWillNeverExecuteReturnsMessage()
    {
        // Act
        var message = SchedulingLogger<SchedulingLoggerTests>.CronExpressionWillNeverExecute(_logger, "0 0 31 2 *");

        // Assert
        message.ShouldNotBeNull();
        message.Message.ShouldContain("0 0 31 2 *");
        message.Message.ShouldContain("never execute");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Scheduling")]
    public void CronExpressionValidationFailedReturnsMessage()
    {
        // Act
        var message = SchedulingLogger<SchedulingLoggerTests>.CronExpressionValidationFailed(_logger, "Parse error", "bad cron");

        // Assert
        message.ShouldNotBeNull();
        message.Message.ShouldContain("Parse error");
        message.Message.ShouldContain("bad cron");
    }
}
