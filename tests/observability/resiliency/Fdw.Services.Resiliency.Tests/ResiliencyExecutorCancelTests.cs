using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Resiliency.Abstractions;
using Fdw.Services.Resiliency.RetryNotify;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Resiliency.Tests;

/// <summary>
/// A cancel is not a failure (FDW-6065): the executor returns the caller's cancel as cancelled, where it rethrew it before.
/// </summary>
public sealed class ResiliencyExecutorCancelTests
{
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public async Task ACallersCancelThrownByTheStrategyIsReturnedAsCancelled()
    {
        // Arrange: RetryNotify throws the caller's cancel before its first attempt.
        var policyId = Guid.NewGuid();
        var config = new RetryNotifyResiliencyConfiguration
        {
            Name = "Notify",
            Implementation = "RetryNotify",
            MaxRetries = 2,
            BackoffKind = "Fixed",
            BaseDelayMs = 1,
            MaxDelayMs = 5,
        };
        var provider = new Mock<IResiliencyPolicyProvider>(MockBehavior.Strict);
        provider.Setup(p => p.Get(policyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IGenericConfiguration>.Succeeded(config));
        var ctx = new Mock<IRetryNotifyResiliencyContext>(MockBehavior.Strict);
        ctx.SetupGet(c => c.ExecutionId).Returns(Guid.NewGuid());
        ctx.SetupGet(c => c.StageId).Returns(Guid.NewGuid());
        ctx.SetupGet(c => c.AttemptNumber).Returns(1);
        ctx.SetupGet(c => c.Logger).Returns(NullLogger.Instance);
        var executor = new ResiliencyExecutor(provider.Object);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        var calls = 0;

        // Act
        var result = await executor.Execute(
            policyId,
            _ =>
            {
                calls++;
                return Task.FromResult(Result.Succeeded());
            },
            ctx.Object,
            cts.Token);

        // Assert
        result.IsCancelled.ShouldBeTrue();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
        calls.ShouldBe(0);
    }
}
