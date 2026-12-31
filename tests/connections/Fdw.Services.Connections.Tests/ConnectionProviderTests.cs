using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;
using Fdw.Abstractions;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.SecretManagers.Abstractions;
using Fdw.ServiceTypes;

namespace Fdw.Services.Connections.Tests;

#pragma warning disable xUnit1051 // Sync Get overloads don't accept CancellationToken; async sibling triggers false positive

public class ConnectionProviderTests
{
    private readonly Mock<ILogger<ConnectionProvider>> _mockLogger;
    private readonly ConnectionProvider _provider;
    private readonly List<IConnectionImplementationConfiguration> _configurations;
    private readonly TestConnectionConfigurationProvider _configProvider;

    public ConnectionProviderTests()
    {
        _mockLogger = new Mock<ILogger<ConnectionProvider>>();
        _configurations = [];
        _configProvider = new TestConnectionConfigurationProvider(_configurations);

        _provider = new ConnectionProvider(new DisabledStatesDouble(), new PurposeGateDouble(), _mockLogger.Object);
        _provider.Register(_configProvider);
    }

    /// <summary>
    /// Builds an implementation-provider mock of the shape the domain provider now dispatches to.
    /// The provider is what resolves a secret; the factory below it is synchronous and is not part
    /// of this test's shape at all.
    /// </summary>
    private static Mock<IImplementationServiceProvider<IGenericConnection, IConnectionImplementationConfiguration>> ProviderReturning(
        IGenericConnection connection)
    {
        var provider = new Mock<IImplementationServiceProvider<IGenericConnection, IConnectionImplementationConfiguration>>();

        provider
            .Setup(x => x.Create(
                It.IsAny<IConnectionImplementationConfiguration>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IGenericConnection>.Succeeded(connection));
        return provider;
    }

    private static Mock<IImplementationServiceProvider<IGenericConnection, IConnectionImplementationConfiguration>> ProviderFailing()
    {
        var provider = new Mock<IImplementationServiceProvider<IGenericConnection, IConnectionImplementationConfiguration>>();
        provider
            .Setup(x => x.Create(
                It.IsAny<IConnectionImplementationConfiguration>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new Fdw.Messages.GenericMessage("the stand-in call failed")));
        return provider;
    }

    /// <summary>
    /// Minimal connection implementation configuration: what a domain read hands back, and what the
    /// factory is given.
    /// </summary>
    private sealed class StubConnectionConfiguration : IConnectionImplementationConfiguration
    {
        public Guid Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public string Domain { get; set; } = string.Empty;

        public string Implementation { get; set; } = string.Empty;

        public Guid ConnectionId { get; set; }

        public string? Description { get; set; }

        public DateTimeOffset CreateDate { get; set; }

        public DateTimeOffset ModifyDate { get; set; }

        public string? Environment { get; set; }

        /// <inheritdoc/>
        public Guid? SecretReferenceStatedBy { get; set; }

        /// <inheritdoc/>
        public Guid? OrganizationId { get; set; }

        public bool HealthCheckEnabled { get; set; }

        public bool HealthCheckOnStartup { get; set; }

        public int? HealthCheckIntervalSeconds { get; set; }

        public string SchemaDiscovery { get; set; } = string.Empty;
    }

    /// <summary>The connection catalogue this provider reads, held in memory.</summary>
    private sealed class TestConnectionConfigurationProvider : IConnectionConfigurationProvider
    {
        private readonly List<IConnectionImplementationConfiguration> _configs;

        public TestConnectionConfigurationProvider(List<IConnectionImplementationConfiguration> configs)
        {
            _configs = configs ?? [];
        }

        public Task<Result<IConnectionImplementationConfiguration>> Get(string name, CancellationToken ct = default)
            => Task.FromResult((_configs.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)) is { } held ? Result<IConnectionImplementationConfiguration>.Succeeded(held) : Result<IConnectionImplementationConfiguration>.NoValue()));

        public Task<Result<IConnectionImplementationConfiguration>> Get(Guid id, CancellationToken ct = default)
            => Task.FromResult((_configs.FirstOrDefault(c => c.Id == id) is { } held ? Result<IConnectionImplementationConfiguration>.Succeeded(held) : Result<IConnectionImplementationConfiguration>.NoValue()));

        public Task<Result<IConnectionImplementationConfiguration>> Get(Guid id, DateTimeOffset asOf, CancellationToken ct = default)
            => Get(id, ct);

        // The level-limited reads answer as the full reads do; the paged and child reads are not
        // what these tests exercise.
        public Task<Result<IConnectionImplementationConfiguration>> Get(string name, int levels, CancellationToken ct = default)
            => Get(name, ct);

        public Task<Result<IConnectionImplementationConfiguration>> Get(string name, int levels, ChildNarrowing narrowing, CancellationToken ct = default)
            => Get(name, ct);

        public Task<Result<IConnectionImplementationConfiguration>> Get(Guid id, int levels, CancellationToken ct = default)
            => Get(id, ct);

        public Task<Result<IReadOnlyList<IConnectionImplementationConfiguration>>> Get(int levels, CancellationToken ct = default)
            => Get(ct);

        public Task<Result<IReadOnlyList<IConnectionImplementationConfiguration>>> GetFlat(int levels, CancellationToken ct = default)
            => Get(ct);

        public Task<Result<ConfigurationPage<IConnectionImplementationConfiguration>>> Get(int skip, int take, int levels, CancellationToken ct = default)
            => throw new NotSupportedException("Test provider does not page.");

        public Task<Result<ConfigurationPage<IConnectionImplementationConfiguration>>> Get(int skip, int take, int levels, ConfigurationReadOptions options, CancellationToken ct = default)
            => throw new NotSupportedException("Test provider does not page.");

        public Task<Result<IConnectionImplementationConfiguration>> Get(string name, int levels, ConfigurationReadOptions options, CancellationToken ct = default)
            => Get(name, ct);

        public Task<Result<IConnectionImplementationConfiguration>> Get(string name, int levels, ChildNarrowing narrowing, ConfigurationReadOptions options, CancellationToken ct = default)
            => Get(name, ct);

        public Task<Result<IConnectionImplementationConfiguration>> Get(Guid id, int levels, ChildNarrowing narrowing, ConfigurationReadOptions options, CancellationToken ct = default)
            => Get(id, ct);

        public Task<Result<IConnectionImplementationConfiguration>> Get(Guid id, int levels, ConfigurationReadOptions options, CancellationToken ct = default)
            => Get(id, ct);

        public Task<Result<IReadOnlyList<IConnectionImplementationConfiguration>>> Get(int levels, ConfigurationReadOptions options, CancellationToken ct = default)
            => Get(ct);

        public Task<Result<IReadOnlyList<IConnectionImplementationConfiguration>>> GetFlat(int levels, ConfigurationReadOptions options, CancellationToken ct = default)
            => Get(ct);

        public Task<Result<IReadOnlyList<TChild>>> Get<TChild>(string name, int levels, CancellationToken ct = default)
            => throw new NotSupportedException("Test provider does not read child sets.");

        public Task<Result<IReadOnlyList<TChild>>> Get<TOwner, TChild>(string name, Guid ownerId, int levels, CancellationToken ct = default)
            => throw new NotSupportedException("Test provider does not read child sets.");

        public Task<Result<IReadOnlyList<IConnectionImplementationConfiguration>>> Get(CancellationToken ct = default)
            => Task.FromResult(Result<IReadOnlyList<IConnectionImplementationConfiguration>>.Succeeded(_configs));

        public Task<Result<IReadOnlyList<T>>> Find<T>(Func<T, bool> predicate, CancellationToken ct = default)
            where T : IConnectionImplementationConfiguration
            => Task.FromResult(Result<IReadOnlyList<T>>.Succeeded((IReadOnlyList<T>)_configs.OfType<T>().Where(predicate).ToList()));

        public Task<Result> Save<T>(
            T implementationConfiguration, string domain, string implementationName, string name, CancellationToken ct = default)
            where T : IConnectionImplementationConfiguration
            => throw new NotSupportedException("Test provider does not support Save.");

        public Task<Result> Update<T>(
            T implementationConfiguration, string domain, string implementationName, string name, CancellationToken ct = default)
            where T : IConnectionImplementationConfiguration
            => throw new NotSupportedException("Test provider does not support Update.");

        public Task<Result> Create<T>(
            T implementationConfiguration, string domain, string implementationName, string name, CancellationToken ct = default)
            where T : IConnectionImplementationConfiguration
            => throw new NotSupportedException("Test provider does not support Create.");

        public Task<Result> Delete(Guid id, CancellationToken ct = default)
            => throw new NotSupportedException("Test provider does not support Delete.");

        public Task<Result> Delete(string name, CancellationToken ct = default)
            => throw new NotSupportedException("Test provider does not support Delete.");

        public Result Register<T>(string name, T implementationConfigurationProvider)
            => Result.Succeeded();

        public Result<IImplementationConfigurationProvider<IConnectionImplementationConfiguration>> Implementation(string implementationName)
            => throw new NotSupportedException("Test provider does not support Implementation.");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public void ConstructorWithValidParametersCreatesInstance()
    {
        // Arrange & Act
        var provider = new ConnectionProvider(new DisabledStatesDouble(), new PurposeGateDouble(), NullLogger<ConnectionProvider>.Instance);

        // Assert
        provider.ShouldNotBeNull();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task GetByNameWithNonexistentConfigurationReturnsFailure()
    {
        // Arrange - configurations list is empty by default

        // Act
        var result = await _provider.Get("NonExistent");

        // Assert
        result.HasSucceeded(out _).ShouldBeFalse();
        result.Messages.ShouldNotBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task GetByIdWithNonexistentConfigurationReturnsFailure()
    {
        // Arrange - configurations list is empty by default

        // Act
        var result = await _provider.Get(Guid.NewGuid());

        // Assert
        result.HasSucceeded(out _).ShouldBeFalse();
        result.Messages.ShouldNotBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task GetByNameWithNoImplementationReturnsFailure()
    {
        // Arrange - add config with null Implementation
        var config = new StubConnectionConfiguration
        {
            Id = Guid.CreateVersion7(),
            Name = "TestConnection",
            Implementation = string.Empty
        };
        _configurations.Add(config);

        // Act - Look up by name; the config has null Implementation
        var result = await _provider.Get("TestConnection");

        // Assert - Should fail because no factory for null service type
        result.HasSucceeded(out _).ShouldBeFalse();
        result.Messages.ShouldNotBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task RegisterWithValidParametersSucceeds()
    {
        // Arrange
        _configurations.Add(new StubConnectionConfiguration
        {
            Id = Guid.CreateVersion7(),
            Name = "TestConnection",
            Implementation = "MsSql"
        });
        var mockProvider = ProviderReturning(new Mock<IGenericConnection>().Object);

        // Act
        var registerResult = _provider.Register("MsSql", () => mockProvider.Object);
        var result = await _provider.Get("TestConnection");

        // Assert
        registerResult.IsSuccess.ShouldBeTrue();
        result.HasSucceeded(out _).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public void RegisterWithNullNameThrowsArgumentNullException()
    {
        // The underlying dictionary uses StringComparer.OrdinalIgnoreCase
        // which throws ArgumentNullException for null keys
        var mockProvider = new Mock<IImplementationServiceProvider<IGenericConnection, IConnectionImplementationConfiguration>>();

        // Act & Assert
        Should.Throw<ArgumentNullException>(() => _provider.Register(null!, () => mockProvider.Object));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public void RegisterWithEmptyNameStillRegisters()
    {
        // Note: Current implementation allows empty string keys
        // This test documents current behavior
        var mockProvider = new Mock<IImplementationServiceProvider<IGenericConnection, IConnectionImplementationConfiguration>>();

        // Act - Register with empty name
        Should.NotThrow(() => _provider.Register("", () => mockProvider.Object));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public void RegisterWithNullFactoryStillRegisters()
    {
        // Note: Current implementation allows null values
        // This test documents current behavior
        Should.NotThrow(() => _provider.Register("MsSql", null!));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task GetWithRegisteredFactoryAndConfigurationCreatesConnection()
    {
        // Arrange
        var connectionId = Guid.NewGuid();
        var config = new StubConnectionConfiguration
        {
            Id = connectionId,
            Name = "TestConnection",
            Implementation = "MsSql"
        };

        _configurations.Add(config);

        var mockConnection = new Mock<IGenericConnection>();
        var mockProvider = ProviderReturning(mockConnection.Object);

        _provider.Register("MsSql", () => mockProvider.Object);

        // Act
        var result = await _provider.Get("TestConnection");

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldBe(mockConnection.Object);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task GetByIdWithRegisteredFactoryCreatesConnection()
    {
        // Arrange
        var connectionId = Guid.NewGuid();
        var config = new StubConnectionConfiguration
        {
            Id = connectionId,
            Name = "TestConnection",
            Implementation = "MsSql"
        };

        _configurations.Add(config);

        var mockConnection = new Mock<IGenericConnection>();
        var mockProvider = ProviderReturning(mockConnection.Object);

        _provider.Register("MsSql", () => mockProvider.Object);

        // Act
        var result = await _provider.Get(connectionId);

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldBe(mockConnection.Object);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task GetGenericWithTypeCastReturnsTypedConnection()
    {
        // Arrange
        var connectionId = Guid.NewGuid();
        var config = new StubConnectionConfiguration
        {
            Id = connectionId,
            Name = "TestConnection",
            Implementation = "MsSql"
        };

        _configurations.Add(config);

        var mockConnection = new Mock<IDataConnection>();
        mockConnection.As<IGenericConnection>();

        var mockProvider = ProviderReturning(mockConnection.Object);

        _provider.Register("MsSql", () => mockProvider.Object);

        // Act
        var result = await ((IDataConnectionProvider)_provider).Get<IDataConnection>("TestConnection", TestContext.Current.CancellationToken);

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldBe(mockConnection.Object);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task GetGenericWithIncompatibleTypeReturnsFailure()
    {
        // Arrange
        var config = new StubConnectionConfiguration
        {
            Id = Guid.CreateVersion7(),
            Name = "TestConnection",
            Implementation = "MsSql"
        };

        _configurations.Add(config);

        // Return a connection that does NOT implement IDataConnection
        var mockConnection = new Mock<IGenericConnection>();

        var mockProvider = ProviderReturning(mockConnection.Object);

        _provider.Register("MsSql", () => mockProvider.Object);

        // Act - Request IDataConnection but get IGenericConnection
        var result = await ((IDataConnectionProvider)_provider).Get<IDataConnection>("TestConnection", TestContext.Current.CancellationToken);

        // Assert
        result.HasSucceeded(out _).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task IConnectionProviderExplicitImplementationDelegatesToBaseGet()
    {
        // Arrange
        var config = new StubConnectionConfiguration
        {
            Id = Guid.CreateVersion7(),
            Name = "TestConnection",
            Implementation = "MsSql"
        };

        _configurations.Add(config);

        var mockConnection = new Mock<IGenericConnection>();
        var mockProvider = ProviderReturning(mockConnection.Object);

        _provider.Register("MsSql", () => mockProvider.Object);

        // Act - Use explicit IConnectionProvider interface
#pragma warning disable CA1859 // deliberately uses the explicit interface
        IConnectionProvider connectionProvider = _provider;
#pragma warning restore CA1859
        var result = await connectionProvider.Get("TestConnection");

        // Assert
        result.HasSucceeded(out _).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task IDataConnectionProviderExplicitImplementationDelegatesToBaseGet()
    {
        // Arrange
        var config = new StubConnectionConfiguration
        {
            Id = Guid.CreateVersion7(),
            Name = "TestConnection",
            Implementation = "MsSql"
        };

        _configurations.Add(config);

        var mockConnection = new Mock<IDataConnection>();
        mockConnection.As<IGenericConnection>();

        var mockProvider = ProviderReturning(mockConnection.Object);

        _provider.Register("MsSql", () => mockProvider.Object);

        // Act - Use explicit IDataConnectionProvider interface
        IDataConnectionProvider dataProvider = _provider;
        var result = await dataProvider.Get("TestConnection");

        // Assert
        result.HasSucceeded(out _).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task IDataConnectionProviderGetByIdDelegatesToBaseGet()
    {
        // Arrange
        var connectionId = Guid.NewGuid();
        var config = new StubConnectionConfiguration
        {
            Id = connectionId,
            Name = "TestConnection",
            Implementation = "MsSql"
        };

        _configurations.Add(config);

        var mockConnection = new Mock<IDataConnection>();
        mockConnection.As<IGenericConnection>();

        var mockProvider = ProviderReturning(mockConnection.Object);

        _provider.Register("MsSql", () => mockProvider.Object);

        // Act
        IDataConnectionProvider dataProvider = _provider;
        var result = await dataProvider.Get(connectionId);

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldBe(mockConnection.Object);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task IDataConnectionProviderGetGenericByNameReturnsTypedConnection()
    {
        // Arrange
        var config = new StubConnectionConfiguration
        {
            Id = Guid.CreateVersion7(),
            Name = "TestConnection",
            Implementation = "MsSql"
        };

        _configurations.Add(config);

        var mockConnection = new Mock<IDataConnection>();
        mockConnection.As<IGenericConnection>();

        var mockProvider = ProviderReturning(mockConnection.Object);

        _provider.Register("MsSql", () => mockProvider.Object);

        // Act
        IDataConnectionProvider dataProvider = _provider;
        var result = await dataProvider.Get<IDataConnection>("TestConnection");

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldBe(mockConnection.Object);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task IDataConnectionProviderGetGenericByIdReturnsTypedConnection()
    {
        // Arrange
        var connectionId = Guid.NewGuid();
        var config = new StubConnectionConfiguration
        {
            Id = connectionId,
            Name = "TestConnection",
            Implementation = "MsSql"
        };

        _configurations.Add(config);

        var mockConnection = new Mock<IDataConnection>();
        mockConnection.As<IGenericConnection>();

        var mockProvider = ProviderReturning(mockConnection.Object);

        _provider.Register("MsSql", () => mockProvider.Object);

        // Act - IDataConnectionProvider.Get(Guid) returns IDataConnection (non-generic)
        IDataConnectionProvider dataProvider = _provider;
        var result = await dataProvider.Get(connectionId);

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldBe(mockConnection.Object);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task GetByIdWithNoImplementationReturnsFailure()
    {
        // Arrange
        var connectionId = Guid.NewGuid();
        var config = new StubConnectionConfiguration
        {
            Id = connectionId,
            Name = "TestConnection",
            Implementation = string.Empty
        };
        _configurations.Add(config);

        // Act
        var result = await _provider.Get(connectionId);

        // Assert
        result.HasSucceeded(out _).ShouldBeFalse();
        result.Messages.ShouldNotBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task GetGenericByIdWithIncompatibleTypeReturnsFailure()
    {
        // Arrange
        var connectionId = Guid.NewGuid();
        var config = new StubConnectionConfiguration
        {
            Id = connectionId,
            Name = "TestConnection",
            Implementation = "MsSql"
        };
        _configurations.Add(config);

        // Return a connection that does NOT implement IDataConnection
        var mockConnection = new Mock<IGenericConnection>();
        var mockProvider = ProviderReturning(mockConnection.Object);

        _provider.Register("MsSql", () => mockProvider.Object);

        // Act - IDataConnectionProvider.Get(Guid) casts to IDataConnection; incompatible type → failure
        var result = await ((IDataConnectionProvider)_provider).Get(connectionId);

        // Assert
        result.HasSucceeded(out _).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task RegisterFactoryOverwritesPrevious()
    {
        // Arrange
        var config = new StubConnectionConfiguration
        {
            Id = Guid.CreateVersion7(),
            Name = "TestConnection",
            Implementation = "MsSql"
        };
        _configurations.Add(config);

        var mockConnection1 = new Mock<IGenericConnection>();
        var mockProvider1 = ProviderReturning(mockConnection1.Object);

        var mockConnection2 = new Mock<IGenericConnection>();
        var mockProvider2 = ProviderReturning(mockConnection2.Object);

        // Act
        _provider.Register("MsSql", () => mockProvider1.Object);
        _provider.Register("MsSql", () => mockProvider2.Object);

        var result = await _provider.Get("TestConnection");

        // Assert - Should use the second factory
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldBe(mockConnection2.Object);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task GetByNameWhenFactoryReturnsFailureReturnsFailure()
    {
        // Arrange
        var config = new StubConnectionConfiguration
        {
            Id = Guid.CreateVersion7(),
            Name = "TestConnection",
            Implementation = "MsSql"
        };
        _configurations.Add(config);

        var mockProvider = ProviderFailing();

        _provider.Register("MsSql", () => mockProvider.Object);

        // Act
        var result = await _provider.Get("TestConnection");

        // Assert
        result.HasSucceeded(out _).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task GetByIdWhenFactoryReturnsFailureReturnsFailure()
    {
        // Arrange
        var connectionId = Guid.NewGuid();
        var config = new StubConnectionConfiguration
        {
            Id = connectionId,
            Name = "TestConnection",
            Implementation = "MsSql"
        };
        _configurations.Add(config);

        var mockProvider = ProviderFailing();

        _provider.Register("MsSql", () => mockProvider.Object);

        // Act
        var result = await _provider.Get(connectionId);

        // Assert
        result.HasSucceeded(out _).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task GetByNameSelectsFactoryByHeaderImplementation()
    {
        // Arrange
        _configurations.Add(new StubConnectionConfiguration
        {
            Id = Guid.CreateVersion7(),
            Name = "PgConn",
            Implementation = "PostgreSql"
        });

        var msSqlConnection = new Mock<IGenericConnection>();
        var postgresConnection = new Mock<IGenericConnection>();
        _provider.Register("MsSql", () => ProviderReturning(msSqlConnection.Object).Object);
        _provider.Register("PostgreSql", () => ProviderReturning(postgresConnection.Object).Object);

        // Act
        var result = await _provider.Get("PgConn");

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldBe(postgresConnection.Object);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public async Task GetWithNamelessConfigurationReturnsFailure()
    {
        // Arrange - the cache is name-keyed, so a nameless configuration cannot be resolved
        _provider.Register("MsSql", () => ProviderReturning(new Mock<IGenericConnection>().Object).Object);

        // Act
        var result = await _provider.Get(new StubConnectionConfiguration
        {
            Id = Guid.CreateVersion7(),
            Name = string.Empty,
            Implementation = "MsSql"
        });

        // Assert
        result.HasSucceeded(out _).ShouldBeFalse();
        result.Messages.ShouldNotBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public async Task GetByNameWithNoParentProviderReturnsFailure()
    {
        // Arrange - a provider whose phase-3 wiring never ran has no configuration source
        var unwired = new ConnectionProvider(new DisabledStatesDouble(), new PurposeGateDouble(), NullLogger<ConnectionProvider>.Instance);

        // Act
        var result = await unwired.Get("TestConnection");

        // Assert
        result.HasSucceeded(out _).ShouldBeFalse();
        result.Messages.ShouldNotBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public async Task EachMissingCreationPrerequisiteReportsItsOwnMessage()
    {
        // Arrange
        _configurations.Add(new StubConnectionConfiguration
        {
            Id = Guid.CreateVersion7(),
            Name = "NoOptionType",
            Implementation = string.Empty,
        });
        _configurations.Add(new StubConnectionConfiguration
        {
            Id = Guid.CreateVersion7(),
            Name = "NoFactory",
            Implementation = "NoSuchConnectionKind",
        });
        _configurations.Add(new StubConnectionConfiguration
        {
            Id = Guid.CreateVersion7(),
            Name = "NotAConnectionFactory",
            Implementation = "MsSql",
        });
        // Why a stand-in that states its failure: a loose mock answers a default union, which holds no case (FDW-8212); 1.x's null read as one.
        _provider.Register("MsSql", () => ProviderFailing().Object);

        // Act
        var noOptionType = await _provider.Get("NoOptionType");
        var noFactory = await _provider.Get("NoFactory");
        var wrongFactoryShape = await _provider.Get("NotAConnectionFactory");

        // Assert
        noOptionType.HasSucceeded(out _).ShouldBeFalse();
        noFactory.HasSucceeded(out _).ShouldBeFalse();
        wrongFactoryShape.HasSucceeded(out _).ShouldBeFalse();
        new[] { noOptionType.CurrentMessage, noFactory.CurrentMessage, wrongFactoryShape.CurrentMessage }
            .Distinct(StringComparer.Ordinal)
            .Count()
            .ShouldBe(3);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public async Task EveryGetBuildsItsOwnConnection()
    {
        // Arrange
        var config = new StubConnectionConfiguration
        {
            Id = Guid.CreateVersion7(),
            Name = "TestConnection",
            Implementation = "MsSql"
        };
        _configurations.Add(config);
        var mockProvider = ProviderReturning(new Mock<IGenericConnection>().Object);
        _provider.Register("MsSql", () => mockProvider.Object);

        // Act - the name path and the already-resolved-configuration path. The configuration path
        // takes the IMPLEMENTATION configuration, which is what the domain provider hands back.
        var byName = await _provider.Get("TestConnection");
        var byConfiguration = await _provider.Get(
            new StubConnectionConfiguration { Id = config.Id, Name = config.Name, Implementation = config.Implementation });

        // Assert - the provider no longer caches connections, so each Get calls the factory. This
        // replaces an assertion that the two paths SHARED one cached connection.
        byName.HasSucceeded(out _).ShouldBeTrue();
        byConfiguration.HasSucceeded(out _).ShouldBeTrue();
        mockProvider.Verify(
            x => x.Create(
                It.IsAny<IConnectionImplementationConfiguration>(),
                It.IsAny<CancellationToken>()),
            Times.Exactly(2));
    }
}
