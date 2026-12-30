using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Messages;
using Fdw.Web.RestEndpoints.Base;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Web.RestEndpoints.Tests.Base;

// Test implementation for CommandEndpointBase with result
public class TestCommandEndpoint : CommandEndpointBase<TestCommand, TestCommandResult>
{
    private readonly Func<TestCommand, CancellationToken, Task<Result<TestCommandResult>>> _executeFunc;
    private readonly Func<TestCommand, CancellationToken, Task<Result>>? _authFunc;
    private readonly string[]? _requiredRoles;

    public TestCommandEndpoint(
        Func<TestCommand, CancellationToken, Task<Result<TestCommandResult>>> executeFunc,
        Func<TestCommand, CancellationToken, Task<Result>>? authFunc = null,
        string[]? requiredRoles = null)
        : base(NullLogger<GenericEndpointBase<TestCommand, TestCommandResult>>.Instance)
    {
        _executeFunc = executeFunc;
        _authFunc = authFunc;
        _requiredRoles = requiredRoles;
    }

    protected override Task<Result<TestCommandResult>> ExecuteCommand(TestCommand command, CancellationToken ct)
    {
        return _executeFunc(command, ct);
    }

    protected override Task<Result> CheckCommandAuthorization(TestCommand command, CancellationToken ct)
    {
        return _authFunc?.Invoke(command, ct) ?? base.CheckCommandAuthorization(command, ct);
    }

    protected override string[] GetRequiredRoles()
    {
        return _requiredRoles ?? base.GetRequiredRoles();
    }

    // Public wrappers for testing protected methods
    public string[] PublicGetRequiredRoles() => GetRequiredRoles();
    public Task<Result> PublicCheckCommandAuthorizationAsync(TestCommand command, CancellationToken ct) => CheckCommandAuthorization(command, ct);
    public Task<Result<TestCommandResult>> PublicExecuteCommandAsync(TestCommand command, CancellationToken ct) => ExecuteCommand(command, ct);
    public Task<object> PublicExecute(TestCommand command, CancellationToken ct) => Execute(command, ct);
    public Task<Result> PublicCheckAuthorizationAsync(TestCommand command, CancellationToken ct) => CheckAuthorization(command, ct);
}

// Test implementation for void CommandEndpointBase
public class TestVoidCommandEndpoint : CommandEndpointBase<TestCommand>
{
    private readonly Func<TestCommand, CancellationToken, Task<Result>> _executeFunc;

    public TestVoidCommandEndpoint(Func<TestCommand, CancellationToken, Task<Result>> executeFunc)
        : base(NullLogger<GenericEndpointBase<TestCommand, object>>.Instance)
    {
        _executeFunc = executeFunc;
    }

    protected override Task<Result> ExecuteVoidCommand(TestCommand command, CancellationToken ct)
    {
        return _executeFunc(command, ct);
    }

    // Public wrapper for testing protected method
    public Task<Result> PublicExecuteCommandAsync(TestCommand command, CancellationToken ct) => ExecuteVoidCommand(command, ct);
    public Task<object> PublicExecute(TestCommand command, CancellationToken ct) => Execute(command, ct);
}

public class TestCommand
{
    public string Action { get; set; } = string.Empty;
}

public class TestCommandResult
{
    public bool Success { get; set; }
    public string Data { get; set; } = string.Empty;
}

public class CommandEndpointTests
{
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public void CommandEndpoint_CanBeCreated()
    {
        // Arrange & Act
        var endpoint = new TestCommandEndpoint(
            (cmd, ct) => Task.FromResult<Result<TestCommandResult>>(
                Result<TestCommandResult>.Succeeded(new TestCommandResult { Success = true })));

        // Assert
        endpoint.ShouldNotBeNull();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public void GetRequiredRoles_ReturnsDefaultRole()
    {
        // Arrange
        var endpoint = new TestCommandEndpoint(
            (cmd, ct) => Task.FromResult<Result<TestCommandResult>>(
                Result<TestCommandResult>.Succeeded(new TestCommandResult())));

        // Act
        var roles = endpoint.PublicGetRequiredRoles();

        // Assert
        roles.ShouldNotBeNull();
        roles.ShouldBe(new[] { "User" });
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public void GetRequiredRoles_ReturnsCustomRoles()
    {
        // Arrange
        var customRoles = new[] { "Admin", "Manager" };
        var endpoint = new TestCommandEndpoint(
            (cmd, ct) => Task.FromResult<Result<TestCommandResult>>(
                Result<TestCommandResult>.Succeeded(new TestCommandResult())),
            null,
            customRoles);

        // Act
        var roles = endpoint.PublicGetRequiredRoles();

        // Assert
        roles.ShouldBe(customRoles);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task CheckCommandAuthorizationAsync_ReturnsSuccess_ByDefault()
    {
        // Arrange
        var endpoint = new TestCommandEndpoint(
            (cmd, ct) => Task.FromResult<Result<TestCommandResult>>(
                Result<TestCommandResult>.Succeeded(new TestCommandResult())));
        var command = new TestCommand();

        // Act
        var result = await endpoint.PublicCheckCommandAuthorizationAsync(command, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task CheckCommandAuthorizationAsync_ReturnsCustomResult()
    {
        // Arrange
        var endpoint = new TestCommandEndpoint(
            (cmd, ct) => Task.FromResult<Result<TestCommandResult>>(
                Result<TestCommandResult>.Succeeded(new TestCommandResult())),
            (cmd, ct) => Task.FromResult<Result>(Failure.From(new GenericMessage("Not authorized"))));
        var command = new TestCommand();

        // Act
        var result = await endpoint.PublicCheckCommandAuthorizationAsync(command, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeFalse();
        result.CurrentMessage.ShouldBe("Not authorized");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public void VoidCommandEndpoint_CanBeCreated()
    {
        // Arrange & Act
        var endpoint = new TestVoidCommandEndpoint(
            (cmd, ct) => Task.FromResult<Result>(Result.Succeeded()));

        // Assert
        endpoint.ShouldNotBeNull();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task ExecuteVoidCommandAsync_Success_ReturnsSuccessResult()
    {
        // Arrange
        var endpoint = new TestVoidCommandEndpoint(
            (cmd, ct) => Task.FromResult<Result>(Result.Succeeded()));
        var command = new TestCommand { Action = "test" };

        // Act
        var result = await endpoint.PublicExecuteCommandAsync(command, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task Execute_WrapsVoidCommand_Success()
    {
        // Arrange
        var endpoint = new TestVoidCommandEndpoint(
            (cmd, ct) => Task.FromResult<Result>(Result.Succeeded()));
        var command = new TestCommand { Action = "test" };

        // Act
        var result = await endpoint.PublicExecute(command, TestContext.Current.CancellationToken);

        // Assert: a void command's endpoint answers object, so its success is a Result<object>.
        result.ShouldBeOfType<Result<object>>().ShouldHaveSucceeded().ShouldNotBeNull();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task ExecuteCommandAsync_WrapsVoidCommand_Failure()
    {
        // Arrange
        var endpoint = new TestVoidCommandEndpoint(
            (cmd, ct) => Task.FromResult<Result>(Failure.From(new GenericMessage("Command failed"))));
        var command = new TestCommand { Action = "test" };

        // Act
        var result = await endpoint.PublicExecuteCommandAsync(command, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeFalse();
        result.CurrentMessage.ShouldBe("Command failed");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task ExecuteCommandAsync_WrapsVoidCommand_FailureWithNullMessageCarriesTheUnstatedFailure()
    {
        // Arrange
        var endpoint = new TestVoidCommandEndpoint(
            (cmd, ct) => Task.FromResult<Result>(Failure.From(new GenericMessage((string)null!))));
        var command = new TestCommand { Action = "test" };

        // Act
        var result = await endpoint.PublicExecuteCommandAsync(command, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeFalse();
        // A failure built with no message carries the named UnstatedFailure, and the wrapped result keeps it (FDW-3580).
        result.FailureReason().Code.ShouldBe(UnstatedFailure.Code);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task CheckAuthorizationAsync_CallsBaseAndCommandAuthorization_WhenBothPass()
    {
        // Arrange
        var endpoint = new TestCommandEndpoint(
            (cmd, ct) => Task.FromResult<Result<TestCommandResult>>(
                Result<TestCommandResult>.Succeeded(new TestCommandResult())),
            (cmd, ct) => Task.FromResult<Result>(Result.Succeeded()));
        var command = new TestCommand();

        // Act
        var result = await endpoint.PublicCheckAuthorizationAsync(command, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task CheckAuthorizationAsync_ReturnsFailure_WhenCommandAuthorizationFails()
    {
        // Arrange
        var endpoint = new TestCommandEndpoint(
            (cmd, ct) => Task.FromResult<Result<TestCommandResult>>(
                Result<TestCommandResult>.Succeeded(new TestCommandResult())),
            (cmd, ct) => Task.FromResult<Result>(Failure.From(new GenericMessage("Authorization failed"))));
        var command = new TestCommand();

        // Act
        var result = await endpoint.PublicCheckAuthorizationAsync(command, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeFalse();
        result.CurrentMessage.ShouldBe("Authorization failed");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task ExecuteCommandAsync_Success_ReturnsResult()
    {
        // Arrange
        var expectedResult = new TestCommandResult { Success = true, Data = "test data" };
        var endpoint = new TestCommandEndpoint(
            (cmd, ct) => Task.FromResult<Result<TestCommandResult>>(
                Result<TestCommandResult>.Succeeded(expectedResult)));
        var command = new TestCommand { Action = "test" };

        // Act
        var result = await endpoint.PublicExecuteCommandAsync(command, TestContext.Current.CancellationToken);

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldBe(expectedResult);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task ExecuteCommandAsync_Failure_ReturnsFailureResult()
    {
        // Arrange
        var endpoint = new TestCommandEndpoint(
            (cmd, ct) => Task.FromResult<Result<TestCommandResult>>(
                Failure.From(new GenericMessage("Command execution failed"))));
        var command = new TestCommand { Action = "test" };

        // Act
        var result = await endpoint.PublicExecuteCommandAsync(command, TestContext.Current.CancellationToken);

        // Assert
        result.HasSucceeded(out _).ShouldBeFalse();
        result.CurrentMessage.ShouldBe("Command execution failed");
    }

    // HandleAsync answers a failure with 400 only when it arrives as the endpoint's own Result type; any other object is answered 2xx.
    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    [InlineData(typeof(InvalidOperationException))]
    [InlineData(typeof(ArgumentException))]
    public async Task Execute_CaughtException_AnswersAFailureOfTheResultType(Type exceptionType)
    {
        var endpoint = new TestCommandEndpoint((cmd, ct) => Task.FromException<Result<TestCommandResult>>((Exception)Activator.CreateInstance(exceptionType)!));

        var result = await endpoint.PublicExecute(new TestCommand(), TestContext.Current.CancellationToken);

        result.ShouldBeOfType<Result<TestCommandResult>>().IsFailure.ShouldBeTrue();
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    [InlineData(typeof(InvalidOperationException))]
    [InlineData(typeof(ArgumentException))]
    public async Task Execute_CaughtExceptionOfAVoidCommand_AnswersAFailureOfObject(Type exceptionType)
    {
        var endpoint = new TestVoidCommandEndpoint((cmd, ct) => Task.FromException<Result>((Exception)Activator.CreateInstance(exceptionType)!));

        var result = await endpoint.PublicExecute(new TestCommand(), TestContext.Current.CancellationToken);

        result.ShouldBeOfType<Result<object>>().IsFailure.ShouldBeTrue();
    }
}
