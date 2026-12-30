using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions.Health;
using Fdw.Services.HealthChecks.Monitoring;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.HealthChecks;

/// <summary>
/// Whether a service exists is decided by the services the monitor holds, not by whether it has recorded a check yet
/// (FDW-2337). A registered service that has not been checked has an empty history, which is true; only a name no
/// registered service carries is not found.
/// </summary>
[Trait("Priority", "P1")]
public class HealthMonitorUncheckedServiceTests
{
    private static HealthMonitorService MonitorOf(string serviceName)
    {
        var checkable = new Mock<IHealthCheckable>();
        checkable.SetupGet(c => c.ServiceName).Returns(serviceName);

        return new HealthMonitorService(
            new[] { checkable.Object },
            new Mock<IServiceProvider>().Object,
            new LocalHealthMonitorConfiguration { Name = "Local", CheckIntervalSeconds = 60, HistoryRetentionMinutes = 60, ThroughputWindowSeconds = 60 },
            NullLogger<HealthMonitorService>.Instance);
    }

    [Fact]
    public async Task A_registered_service_that_has_not_been_checked_has_an_empty_history()
    {
        var result = await MonitorOf("Alpha").GetHealthHistory("Alpha", TimeSpan.FromHours(1), TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_registered_service_that_has_not_been_checked_has_no_throughput_data_points()
    {
        var result = await MonitorOf("Alpha").GetThroughput("alpha", TimeSpan.FromHours(1), TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.DataPoints.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_name_no_registered_service_carries_has_no_history()
    {
        var result = await MonitorOf("Alpha").GetHealthHistory("Beta", TimeSpan.FromHours(1), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    public async Task A_name_no_registered_service_carries_has_no_throughput()
    {
        var result = await MonitorOf("Alpha").GetThroughput("Beta", TimeSpan.FromHours(1), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    public async Task A_cancelled_check_passes_up_as_cancelled_and_is_not_an_unhealthy_service()
    {
        // FDW-6830: a check that was cancelled did not find the service unhealthy; both reads answer cancelled.
        var checkable = new Mock<IHealthCheckable>();
        checkable.SetupGet(c => c.ServiceName).Returns("Alpha");
        checkable.Setup(c => c.CheckHealth(It.IsAny<IServiceProvider>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<IHealthCheckResult>());
        var monitor = new HealthMonitorService(
            new[] { checkable.Object },
            new Mock<IServiceProvider>().Object,
            new LocalHealthMonitorConfiguration { Name = "Local", CheckIntervalSeconds = 60, HistoryRetentionMinutes = 60, ThroughputWindowSeconds = 60 },
            NullLogger<HealthMonitorService>.Instance);

        var service = await monitor.GetServiceHealth("Alpha", TestContext.Current.CancellationToken);
        var system = await monitor.GetSystemHealth(TestContext.Current.CancellationToken);

        service.IsFailure.ShouldBeFalse();
        service.ResultCode().ShouldBe(CancelledResult.ResultCode);
        system.IsFailure.ShouldBeFalse();
        system.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }
}
