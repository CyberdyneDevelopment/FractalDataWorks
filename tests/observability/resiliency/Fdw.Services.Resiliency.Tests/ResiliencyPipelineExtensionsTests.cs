using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.MessageLogging;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using Shouldly;
using Polly;
using Fdw.Services.Resiliency.Abstractions;
using Fdw.Services.Resiliency.Extensions;

namespace Fdw.Services.Resiliency.Tests;

/// <summary>
/// Unit tests for ResiliencyPipelineExtensions.
/// </summary>
public sealed class ResiliencyPipelineExtensionsTests
{
    private readonly Mock<ILogger> _loggerMock;

    // Force TypeCollection initialization before any parallel tests run
    // This prevents race conditions in the source-generated EnsureFrozen() method
    static ResiliencyPipelineExtensionsTests()
    {
        _ = ResiliencyPolicies.All();
    }

    public ResiliencyPipelineExtensionsTests()
    {
        _loggerMock = new Mock<ILogger>();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public void CreatePipelineReturnsPipelineForValidPolicy()
    {
        // Arrange
        var policy = ResiliencyPolicies.ByName("Database");

        // Act
        var pipeline = policy.Create<ResiliencyPipelineExtensionsTests>("TestOperation");

        // Assert
        pipeline.ShouldNotBeNull();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public void CreatePipelineWithLoggerReturnsPipeline()
    {
        // Arrange
        var policy = ResiliencyPolicies.ByName("Database");

        // Act
        var pipeline = policy.Create("TestOperation", _loggerMock.Object.ForOwner<ResiliencyPipelineExtensionsTests>());

        // Assert
        pipeline.ShouldNotBeNull();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public void CreatePipelineWithOperationNameReturnsPipeline()
    {
        // Arrange
        var policy = ResiliencyPolicies.ByName("Database");

        // Act
        var pipeline = policy.Create("TestOperation", _loggerMock.Object.ForOwner<ResiliencyPipelineExtensionsTests>());

        // Assert
        pipeline.ShouldNotBeNull();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public void CreateGenericPipelineReturnsPipelineForValidPolicy()
    {
        // Arrange
        var policy = ResiliencyPolicies.ByName("HttpClient");

        // Act
        var pipeline = policy.CreatePipeline<string, ResiliencyPipelineExtensionsTests>("TestOperation");

        // Assert
        pipeline.ShouldNotBeNull();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public void CreateGenericPipelineWithLoggerReturnsPipeline()
    {
        // Arrange
        var policy = ResiliencyPolicies.ByName("HttpClient");

        // Act
        var pipeline = policy.CreatePipeline<int, ResiliencyPipelineExtensionsTests>("TestOperation", _loggerMock.Object.ForOwner<ResiliencyPipelineExtensionsTests>());

        // Assert
        pipeline.ShouldNotBeNull();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task ExecuteReturnsSuccessForSuccessfulOperation()
    {
        // Arrange
        var policy = ResiliencyPolicies.ByName("Simple");

        // Act
        var result = await policy.Execute<string, ResiliencyPipelineExtensionsTests>(
            _ => Task.FromResult("success"),
            "TestOperation",
            _loggerMock.Object.ForOwner<ResiliencyPipelineExtensionsTests>(),
            cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldBe("success");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task ExecuteWithoutResultReturnsSuccessForSuccessfulOperation()
    {
        // Arrange
        var policy = ResiliencyPolicies.ByName("Simple");
        var executed = false;

        // Act
        var result = await policy.Execute(
            _ =>
            {
                executed = true;
                return Task.CompletedTask;
            },
            "TestOperation",
            _loggerMock.Object.ForOwner<ResiliencyPipelineExtensionsTests>(),
            cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        executed.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task ExecuteReturnsFailureForFailingOperation()
    {
        // Arrange
        var policy = ResiliencyPolicies.ByName("Simple");
        var attemptCount = 0;

        // Act
        var result = await policy.Execute<string, ResiliencyPipelineExtensionsTests>(
            _ =>
            {
                attemptCount++;
                throw new InvalidOperationException("Test failure");
            },
            "TestOperation",
            _loggerMock.Object.ForOwner<ResiliencyPipelineExtensionsTests>(),
            TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeFalse();
        result.Messages.ShouldNotBeEmpty();
        // The operation should have been retried based on the Simple policy
        attemptCount.ShouldBeGreaterThan(1);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task ExecuteRespectsCustomOperationName()
    {
        // Arrange
        var policy = ResiliencyPolicies.ByName("Simple");
        var customOperationName = "CustomTestOperation";

        // Act
        var result = await policy.Execute<string, ResiliencyPipelineExtensionsTests>(
            _ => Task.FromResult("success"),
            customOperationName,
            _loggerMock.Object.ForOwner<ResiliencyPipelineExtensionsTests>(),
            TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task ExecuteReturnsFailureOnCancellation()
    {
        // Arrange
        var policy = ResiliencyPolicies.ByName("Simple");
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        // Act
        var result = await policy.Execute<string, ResiliencyPipelineExtensionsTests>(
            async ct =>
            {
                ct.ThrowIfCancellationRequested();
                await Task.Delay(100, ct);
                return "test";
            },
            "TestOperation",
            _loggerMock.Object.ForOwner<ResiliencyPipelineExtensionsTests>(),
            cancellationToken: cts.Token);

        // Assert - when cancellation is requested before execution, it returns failure
        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public void DifferentPoliciesCreateDifferentPipelines()
    {
        // Arrange
        var databasePolicy = ResiliencyPolicies.ByName("Database");
        var httpPolicy = ResiliencyPolicies.ByName("HttpClient");

        // Act
        var databasePipeline = databasePolicy.Create<ResiliencyPipelineExtensionsTests>("TestOperation");
        var httpPipeline = httpPolicy.Create<ResiliencyPipelineExtensionsTests>("TestOperation");

        // Assert
        databasePipeline.ShouldNotBeNull();
        httpPipeline.ShouldNotBeNull();
        ReferenceEquals(databasePipeline, httpPipeline).ShouldBeFalse();
    }
}
