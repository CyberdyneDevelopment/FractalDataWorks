using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;
using Fdw.Abstractions;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Messages;
using Fdw.Services.Connections.Abstractions;

namespace Fdw.Services.Connections.Tests;

public sealed class ConnectionBaseTests : IDisposable
{
    private readonly Mock<IDataCommandTranslator<TestNativeCommand>> _mockTranslator;
    private readonly Mock<IDataContainer> _mockContainer;
    private readonly TestConnectionConfiguration _config;
    private readonly TestConnection _sut;

    public ConnectionBaseTests()
    {
        _mockTranslator = new Mock<IDataCommandTranslator<TestNativeCommand>>();
        _mockContainer = new Mock<IDataContainer>();
        _config = new TestConnectionConfiguration { Name = "TestConn" };
        _sut = new TestConnection(NullLogger<TestConnection>.Instance, _config, _mockTranslator.Object);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task ExecuteGenericWithContainerReturnsFailureWhenTranslatorNotFound()
    {
        // Arrange
        var emptyTranslator = new Mock<IDataCommandTranslator<TestNativeCommand>>();
        emptyTranslator.Setup(t => t.Name).Returns("NotFound");

        var sut = new TestConnection(
            NullLogger<TestConnection>.Instance,
            _config,
            emptyTranslator.Object);

        var command = new Mock<IDataCommand>();
        command.Setup(c => c.CommandType).Returns("Query");

        // Act
        var result = await sut.Execute<object>(command.Object, _mockContainer.Object, TestContext.Current.CancellationToken);

        // Assert
        result.HasSucceeded(out _).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task ExecuteGenericWithContainerReturnsFailureWhenTranslationFails()
    {
        // Arrange
        _mockTranslator.Setup(t => t.Name).Returns("Query");
        _mockTranslator
            .Setup(t => t.Translate(It.IsAny<IDataCommand>(), It.IsAny<IStorageContainer>(), It.IsAny<ILogger>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("Translation failed")));

        var command = new Mock<IDataCommand>();
        command.Setup(c => c.CommandType).Returns("Query");

        // Act
        var result = await _sut.Execute<object>(command.Object, _mockContainer.Object, TestContext.Current.CancellationToken);

        // Assert
        result.HasSucceeded(out _).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task ExecuteGenericWithContainerReturnsFailureWhenTranslationReturnsNullValue()
    {
        // Arrange
        _mockTranslator.Setup(t => t.Name).Returns("Query");
        _mockTranslator
            .Setup(t => t.Translate(It.IsAny<IDataCommand>(), It.IsAny<IStorageContainer>(), It.IsAny<ILogger>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<TestNativeCommand>.NoValue());

        var command = new Mock<IDataCommand>();
        command.Setup(c => c.CommandType).Returns("Query");

        // Act
        var result = await _sut.Execute<object>(command.Object, _mockContainer.Object, TestContext.Current.CancellationToken);

        // Assert
        result.HasSucceeded(out _).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task ExecuteGenericWithContainerReturnsSuccessWhenTranslationSucceeds()
    {
        // Arrange
        var nativeCommand = new TestNativeCommand { Sql = "SELECT 1" };
        _mockTranslator.Setup(t => t.Name).Returns("Query");
        _mockTranslator
            .Setup(t => t.Translate(It.IsAny<IDataCommand>(), It.IsAny<IStorageContainer>(), It.IsAny<ILogger>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<TestNativeCommand>.Succeeded(nativeCommand));

        var command = new Mock<IDataCommand>();
        command.Setup(c => c.CommandType).Returns("Query");

        // Act
        var result = await _sut.Execute<string>(command.Object, _mockContainer.Object, TestContext.Current.CancellationToken);

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldBe("executed");
    }

    // ask feefdc1b: a list read that finds nothing answers an empty list, never a None; the test connection answers a None for any type but string.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task ExecuteGenericWithContainerAnswersAnEmptyListWhenAListReadFindsNothing()
    {
        _mockTranslator.Setup(t => t.Name).Returns("Query");
        _mockTranslator
            .Setup(t => t.Translate(It.IsAny<IDataCommand>(), It.IsAny<IStorageContainer>(), It.IsAny<ILogger>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<TestNativeCommand>.Succeeded(new TestNativeCommand { Sql = "SELECT 1" }));
        var command = new Mock<IDataCommand>();
        command.Setup(c => c.CommandType).Returns("Query");

        var rows = await _sut.Execute<IEnumerable<string>>(command.Object, _mockContainer.Object, TestContext.Current.CancellationToken);

        rows.IsSuccess.ShouldBeTrue(rows.CurrentMessage);
        rows.HasSucceeded(out var rowsValue).ShouldBeTrue();
        rowsValue.ShouldNotBeNull().ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task ExecuteByRowTypeAnswersAnEmptyListWhenTheReadFindsNothing()
    {
        _mockTranslator.Setup(t => t.Name).Returns("Query");
        _mockTranslator
            .Setup(t => t.Translate(It.IsAny<IDataCommand>(), It.IsAny<IStorageContainer>(), It.IsAny<ILogger>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<TestNativeCommand>.Succeeded(new TestNativeCommand { Sql = "SELECT 1" }));
        var command = new Mock<IDataCommand>();
        command.Setup(c => c.CommandType).Returns("Query");

        var rows = await _sut.Execute(command.Object, _mockContainer.Object, typeof(string), TestContext.Current.CancellationToken);

        rows.IsSuccess.ShouldBeTrue(rows.CurrentMessage);
        rows.HasSucceeded(out var rowsValue).ShouldBeTrue();
        rowsValue.ShouldNotBeNull().ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task ExecuteGenericWithContainerKeepsANoneForASingleRead()
    {
        _mockTranslator.Setup(t => t.Name).Returns("Query");
        _mockTranslator
            .Setup(t => t.Translate(It.IsAny<IDataCommand>(), It.IsAny<IStorageContainer>(), It.IsAny<ILogger>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<TestNativeCommand>.Succeeded(new TestNativeCommand { Sql = "SELECT 1" }));
        var command = new Mock<IDataCommand>();
        command.Setup(c => c.CommandType).Returns("Query");

        var row = await _sut.Execute<object>(command.Object, _mockContainer.Object, TestContext.Current.CancellationToken);

        row.IsNone.ShouldBeTrue(row.CurrentMessage);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task ExecuteNonGenericWithContainerReturnsSuccessWhenExecutionSucceeds()
    {
        // Arrange
        var nativeCommand = new TestNativeCommand { Sql = "INSERT 1" };
        _mockTranslator.Setup(t => t.Name).Returns("Insert");
        _mockTranslator
            .Setup(t => t.Translate(It.IsAny<IDataCommand>(), It.IsAny<IStorageContainer>(), It.IsAny<ILogger>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<TestNativeCommand>.Succeeded(nativeCommand));

        var command = new Mock<IDataCommand>();
        command.Setup(c => c.CommandType).Returns("Insert");

        // Act
        var result = await _sut.Execute(command.Object, _mockContainer.Object, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task ExecuteNonGenericWithContainerReturnsFailureWhenExecutionFails()
    {
        // Arrange
        var nativeCommand = new TestNativeCommand { Sql = "FAIL" };
        _mockTranslator.Setup(t => t.Name).Returns("Query");
        _mockTranslator
            .Setup(t => t.Translate(It.IsAny<IDataCommand>(), It.IsAny<IStorageContainer>(), It.IsAny<ILogger>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<TestNativeCommand>.Succeeded(nativeCommand));

        var command = new Mock<IDataCommand>();
        command.Setup(c => c.CommandType).Returns("Query");

        var failSut = new TestConnectionThatFails(NullLogger<TestConnectionThatFails>.Instance, _config, _mockTranslator.Object);

        // Act
        var result = await failSut.Execute(command.Object, _mockContainer.Object, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task ExecuteNonGenericWithContainerReturnsFailureWhenTranslatorEmpty()
    {
        // Arrange
        var emptyTranslator = new Mock<IDataCommandTranslator<TestNativeCommand>>();
        emptyTranslator.Setup(t => t.Name).Returns("NotFound");

        var sut = new TestConnection(
            NullLogger<TestConnection>.Instance,
            _config,
            emptyTranslator.Object);

        var command = new Mock<IDataCommand>();
        command.Setup(c => c.CommandType).Returns("Query");

        // Act
        var result = await sut.Execute(command.Object, _mockContainer.Object, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task ExecuteWithoutContainerGenericReturnsFailure()
    {
        // Arrange
        var command = new Mock<IDataCommand>();

        // Act
        var result = await _sut.Execute<object>(command.Object, TestContext.Current.CancellationToken);

        // Assert
        result.HasSucceeded(out _).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task ExecuteWithoutContainerNonGenericReturnsFailure()
    {
        // Arrange
        var command = new Mock<IDataCommand>();

        // Act
        var result = await _sut.Execute(command.Object, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task ExecuteNonGenericWithContainerReturnsFailureWhenTranslationFailsWithNoMessages()
    {
        // Arrange
        _mockTranslator.Setup(t => t.Name).Returns("Query");
        _mockTranslator
            .Setup(t => t.Translate(It.IsAny<IDataCommand>(), It.IsAny<IStorageContainer>(), It.IsAny<ILogger>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new Fdw.Messages.GenericMessage("the stand-in call failed")));

        var command = new Mock<IDataCommand>();
        command.Setup(c => c.CommandType).Returns("Query");

        // Act
        var result = await _sut.Execute(command.Object, _mockContainer.Object, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task ExecuteNonGenericWithContainerReturnsFailureWithMessagesWhenExecutionFailsWithMessages()
    {
        // Arrange
        var nativeCommand = new TestNativeCommand { Sql = "FAIL" };
        _mockTranslator.Setup(t => t.Name).Returns("Query");
        _mockTranslator
            .Setup(t => t.Translate(It.IsAny<IDataCommand>(), It.IsAny<IStorageContainer>(), It.IsAny<ILogger>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<TestNativeCommand>.Succeeded(nativeCommand));

        var command = new Mock<IDataCommand>();
        command.Setup(c => c.CommandType).Returns("Query");

        var failSut = new TestConnectionThatFailsWithMessages(
            NullLogger<TestConnectionThatFailsWithMessages>.Instance, _config, _mockTranslator.Object);

        // Act
        var result = await failSut.Execute(command.Object, _mockContainer.Object, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeFalse();
        result.Messages.ShouldNotBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task ExecuteGenericWithContainerForwardsTranslationMessagesWhenTranslationFailsWithMessages()
    {
        // Arrange - Translation fails WITH messages, so messages should be forwarded
        _mockTranslator.Setup(t => t.Name).Returns("Query");
        _mockTranslator
            .Setup(t => t.Translate(It.IsAny<IDataCommand>(), It.IsAny<IStorageContainer>(), It.IsAny<ILogger>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("Specific translation error")));

        var command = new Mock<IDataCommand>();
        command.Setup(c => c.CommandType).Returns("Query");

        // Act
        var result = await _sut.Execute<object>(command.Object, _mockContainer.Object, TestContext.Current.CancellationToken);

        // Assert
        result.HasSucceeded(out _).ShouldBeFalse();
        result.Messages.ShouldNotBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task ExecuteGenericWithContainerReturnsTranslationFailedWhenNoMessagesOnFailure()
    {
        // Arrange - Translation fails without messages, should get TranslationFailed message
        _mockTranslator.Setup(t => t.Name).Returns("Query");
        _mockTranslator
            .Setup(t => t.Translate(It.IsAny<IDataCommand>(), It.IsAny<IStorageContainer>(), It.IsAny<ILogger>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new Fdw.Messages.GenericMessage("the stand-in call failed")));

        var command = new Mock<IDataCommand>();
        command.Setup(c => c.CommandType).Returns("Query");

        // Act
        var result = await _sut.Execute<object>(command.Object, _mockContainer.Object, TestContext.Current.CancellationToken);

        // Assert
        result.HasSucceeded(out _).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public void ServiceTypeReturnsConcreteTypeName()
    {
        _sut.ServiceType.ShouldBe("TestConnection");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public void NameReturnsConfigurationName()
    {
        _sut.Name.ShouldBe("TestConn");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public void IdIsNotEmpty()
    {
        _sut.Id.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public void IsAvailableIsTrueByDefault()
    {
        _sut.IsAvailable.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public void DisposeDoesNotThrow()
    {
        var connection = new TestConnection(NullLogger<TestConnection>.Instance, _config, _mockTranslator.Object);
        Should.NotThrow(() => connection.Dispose());
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public void DoubleDisposeDoesNotThrow()
    {
        var connection = new TestConnection(NullLogger<TestConnection>.Instance, _config, _mockTranslator.Object);
        connection.Dispose();
        Should.NotThrow(() => connection.Dispose());
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task ExecuteGenericViaServiceInterfaceReturnsFailureWhenCommandTypeMismatch()
    {
        // Arrange - Pass a non-IDataCommand IGenericCommand
        var nonDataCommand = new Mock<IGenericCommand>();
        nonDataCommand.Setup(c => c.CommandType).Returns("SomeCommand");

        // Act
        var result = await _sut.Execute<object>(nonDataCommand.Object, TestContext.Current.CancellationToken);

        // Assert
        result.HasSucceeded(out _).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task ExecuteNonGenericViaServiceInterfaceReturnsFailureWhenCommandTypeMismatch()
    {
        // Arrange - Pass a non-IDataCommand IGenericCommand
        var nonDataCommand = new Mock<IGenericCommand>();
        nonDataCommand.Setup(c => c.CommandType).Returns("SomeCommand");

        // Act
        var result = await _sut.Execute(nonDataCommand.Object, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeFalse();
    }

    #region Test Doubles

    public class TestNativeCommand
    {
        public string Sql { get; set; } = string.Empty;
    }

    public class TestConnectionConfiguration : IConnectionImplementationConfiguration
    {
    /// <inheritdoc/>
    public string? Description { get; set; }

    /// <inheritdoc/>
    public DateTimeOffset CreateDate { get; set; }

    /// <inheritdoc/>
    public DateTimeOffset ModifyDate { get; set; }

    /// <inheritdoc/>
    public string? Environment { get; set; }

    /// <inheritdoc/>
    public Guid? SecretReferenceStatedBy { get; set; }

    /// <inheritdoc/>
    public Guid? OrganizationId { get; set; }

    /// <inheritdoc/>
    public bool HealthCheckEnabled { get; set; }

    /// <inheritdoc/>
    public bool HealthCheckOnStartup { get; set; }

    /// <inheritdoc/>
    public int? HealthCheckIntervalSeconds { get; set; }

    /// <inheritdoc/>
    public string SchemaDiscovery { get; set; } = string.Empty;

        public Guid Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public string Domain { get; set; } = string.Empty;

        public string Implementation { get; set; } = string.Empty;

        public Guid ConnectionId { get; set; }
    }

    public class TestConnection : ConnectionBase<TestNativeCommand, TestConnectionConfiguration, TestConnection>
    {
        private readonly IDataCommandTranslator<TestNativeCommand> _translator;

        public TestConnection(
            ILogger<TestConnection> logger,
            TestConnectionConfiguration configuration,
            IDataCommandTranslator<TestNativeCommand> translator)
            : base(logger, configuration)
        {
            _translator = translator;
        }

        protected override IDataCommandTranslator<TestNativeCommand> GetTranslator(string commandType)
            => _translator;

        protected override Task<Result<T>> Execute<T>(
            TestNativeCommand command,
            IStorageContainer container,
            CancellationToken cancellationToken)
        {
            // Simulate successful execution
            if (typeof(T) == typeof(string))
            {
                return Task.FromResult(Result<T>.Succeeded((T)(object)"executed"));
            }
            return Task.FromResult(Result<T>.NoValue());
        }

        protected override Task<Result<IEnumerable<object>>> ExecuteRowsByType(
            TestNativeCommand command,
            IStorageContainer container,
            Type elementType,
            CancellationToken cancellationToken)
            => Task.FromResult(Result<IEnumerable<object>>.NoValue());

        protected override Task<Result> Execute(
            TestNativeCommand command,
            IStorageContainer container,
            CancellationToken cancellationToken)
        {
            return Task.FromResult(Result.Succeeded());
        }
    }

    public class TestConnectionThatFails : ConnectionBase<TestNativeCommand, TestConnectionConfiguration, TestConnectionThatFails>
    {
        private readonly IDataCommandTranslator<TestNativeCommand> _translator;

        public TestConnectionThatFails(
            ILogger<TestConnectionThatFails> logger,
            TestConnectionConfiguration configuration,
            IDataCommandTranslator<TestNativeCommand> translator)
            : base(logger, configuration)
        {
            _translator = translator;
        }

        protected override IDataCommandTranslator<TestNativeCommand> GetTranslator(string commandType)
            => _translator;

        protected override Task<Result<T>> Execute<T>(
            TestNativeCommand command,
            IStorageContainer container,
            CancellationToken cancellationToken)
        {
            return Task.FromResult<Result<T>>(Failure.From(new Fdw.Messages.GenericMessage("the stand-in call failed")));
        }

        protected override Task<Result> Execute(
            TestNativeCommand command,
            IStorageContainer container,
            CancellationToken cancellationToken)
        {
            return Task.FromResult<Result>(Failure.From(new Fdw.Messages.GenericMessage("the stand-in call failed")));
        }
    }

    public class TestConnectionThatFailsWithMessages : ConnectionBase<TestNativeCommand, TestConnectionConfiguration, TestConnectionThatFailsWithMessages>
    {
        private readonly IDataCommandTranslator<TestNativeCommand> _translator;

        public TestConnectionThatFailsWithMessages(
            ILogger<TestConnectionThatFailsWithMessages> logger,
            TestConnectionConfiguration configuration,
            IDataCommandTranslator<TestNativeCommand> translator)
            : base(logger, configuration)
        {
            _translator = translator;
        }

        protected override IDataCommandTranslator<TestNativeCommand> GetTranslator(string commandType)
            => _translator;

        protected override Task<Result<T>> Execute<T>(
            TestNativeCommand command,
            IStorageContainer container,
            CancellationToken cancellationToken)
        {
            return Task.FromResult<Result<T>>(Failure.From(new GenericMessage("Execution failed with message")));
        }

        protected override Task<Result> Execute(
            TestNativeCommand command,
            IStorageContainer container,
            CancellationToken cancellationToken)
        {
            return Task.FromResult<Result>(Failure.From(new GenericMessage("Execution failed with message")));
        }
    }

    #endregion

    /// <summary>Disposes the connection under test.</summary>
    private static void ShouldBeTheCancel(Result result)
    {
        result.IsFailure.ShouldBeFalse();
        result.IsSuccess.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    private Mock<IDataCommand> CancelledTranslation()
    {
        _mockTranslator.Setup(t => t.Name).Returns("Query");
        _mockTranslator
            .Setup(t => t.Translate(It.IsAny<IDataCommand>(), It.IsAny<IStorageContainer>(), It.IsAny<ILogger>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<TestNativeCommand>());
        var command = new Mock<IDataCommand>();
        command.Setup(c => c.CommandType).Returns("Query");
        return command;
    }

    // FDW-7070: a cancel the translator answers comes back from every Execute overload as that cancel, not as a translation failure.
    [Fact]
    public async Task ExecuteGenericPassesUpACancelledTranslation() =>
        ShouldBeTheCancel((await _sut.Execute<object>(CancelledTranslation().Object, _mockContainer.Object, TestContext.Current.CancellationToken)).WithoutValue());

    [Fact]
    public async Task ExecuteNonGenericPassesUpACancelledTranslation() =>
        ShouldBeTheCancel(await _sut.Execute(CancelledTranslation().Object, _mockContainer.Object, TestContext.Current.CancellationToken));

    [Fact]
    public async Task ExecuteByElementTypePassesUpACancelledTranslation() =>
        ShouldBeTheCancel((await _sut.Execute(CancelledTranslation().Object, _mockContainer.Object, typeof(object), TestContext.Current.CancellationToken)).WithoutValue());

    public void Dispose() => _sut?.Dispose();
}
