using Fdw.MessageLogging;
using Microsoft.Extensions.Logging;
using Fdw.Services.Authorization.Abstractions.Logging;

namespace Fdw.Services.Authorization.Abstractions.Tests.Logging;

/// <summary>
/// Tests for AuthorizationLogger MessageLogging methods.
/// </summary>
public class AuthorizationLoggerTests
{
    private readonly Mock<ILogger> _mockLogger;

    public AuthorizationLoggerTests()
    {
        _mockLogger = new Mock<ILogger>();
        // Setup IsEnabled to return true for all levels by default
        _mockLogger.Setup(x => x.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void AuthorizationDeniedLogsCorrectly()
    {
        // Act
        var result = AuthorizationLogger<AuthorizationLoggerTests>.AuthorizationDenied(
            _mockLogger.Object.ForOwner<AuthorizationLoggerTests>(),
            "user123",
            "orders",
            "create");

        // Assert
        result.ShouldNotBeNull();
        _mockLogger.Verify(
            x => x.Log(
                LogLevel.Warning,
                new EventId(101000),
                It.IsAny<It.IsAnyType>(),
                null,
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void AuthorizationGrantedLogsCorrectly()
    {
        // Act
        var result = AuthorizationLogger<AuthorizationLoggerTests>.AuthorizationGranted(
            _mockLogger.Object.ForOwner<AuthorizationLoggerTests>(),
            "user456",
            "products",
            "read");

        // Assert
        result.ShouldNotBeNull();
        _mockLogger.Verify(
            x => x.Log(
                LogLevel.Debug,
                new EventId(11000),
                It.IsAny<It.IsAnyType>(),
                null,
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void InsufficientPermissionsLogsCorrectly()
    {
        // Act
        var result = AuthorizationLogger<AuthorizationLoggerTests>.InsufficientPermissions(
            _mockLogger.Object.ForOwner<AuthorizationLoggerTests>(),
            "user789",
            "orders:delete");

        // Assert
        result.ShouldNotBeNull();
        _mockLogger.Verify(
            x => x.Log(
                LogLevel.Warning,
                new EventId(101001),
                It.IsAny<It.IsAnyType>(),
                null,
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void RoleRequiredLogsCorrectly()
    {
        // Act
        var result = AuthorizationLogger<AuthorizationLoggerTests>.RoleRequired(
            _mockLogger.Object.ForOwner<AuthorizationLoggerTests>(),
            "user101",
            "Admin");

        // Assert
        result.ShouldNotBeNull();
        _mockLogger.Verify(
            x => x.Log(
                LogLevel.Warning,
                new EventId(101002),
                It.IsAny<It.IsAnyType>(),
                null,
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void TenantAccessDeniedLogsCorrectly()
    {
        // Arrange
        var tenantId = Guid.NewGuid();

        // Act
        var result = AuthorizationLogger<AuthorizationLoggerTests>.TenantAccessDenied(
            _mockLogger.Object.ForOwner<AuthorizationLoggerTests>(),
            "user202",
            tenantId);

        // Assert
        result.ShouldNotBeNull();
        _mockLogger.Verify(
            x => x.Log(
                LogLevel.Warning,
                new EventId(101003),
                It.IsAny<It.IsAnyType>(),
                null,
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void TenantContextSetLogsCorrectly()
    {
        // Arrange
        var tenantId = Guid.NewGuid();

        // Act
        var result = AuthorizationLogger<AuthorizationLoggerTests>.TenantContextSet(
            _mockLogger.Object.ForOwner<AuthorizationLoggerTests>(),
            tenantId,
            "acme-corp");

        // Assert
        result.ShouldNotBeNull();
        _mockLogger.Verify(
            x => x.Log(
                LogLevel.Debug,
                new EventId(11001),
                It.IsAny<It.IsAnyType>(),
                null,
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void SecurityAuditLogsCorrectly()
    {
        // Act
        var result = AuthorizationLogger<AuthorizationLoggerTests>.SecurityAudit(
            _mockLogger.Object.ForOwner<AuthorizationLoggerTests>(),
            "LoginAttempt",
            "user303",
            "authentication");

        // Assert
        result.ShouldNotBeNull();
        _mockLogger.Verify(
            x => x.Log(
                LogLevel.Information,
                new EventId(11002),
                It.IsAny<It.IsAnyType>(),
                null,
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void SecurityAuditWithTenantLogsCorrectly()
    {
        // Arrange
        var tenantId = Guid.NewGuid();

        // Act
        var result = AuthorizationLogger<AuthorizationLoggerTests>.SecurityAuditWithTenant(
            _mockLogger.Object.ForOwner<AuthorizationLoggerTests>(),
            "DataAccess",
            "user404",
            "database",
            tenantId);

        // Assert
        result.ShouldNotBeNull();
        _mockLogger.Verify(
            x => x.Log(
                LogLevel.Information,
                new EventId(11003),
                It.IsAny<It.IsAnyType>(),
                null,
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void CheckingPermissionLogsCorrectly()
    {
        // Act
        var result = AuthorizationLogger<AuthorizationLoggerTests>.CheckingPermission(
            _mockLogger.Object.ForOwner<AuthorizationLoggerTests>(),
            "orders:create",
            "user505");

        // Assert
        result.ShouldNotBeNull();
        _mockLogger.Verify(
            x => x.Log(
                LogLevel.Trace,
                new EventId(11004),
                It.IsAny<It.IsAnyType>(),
                null,
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void CheckingRoleLogsCorrectly()
    {
        // Act
        var result = AuthorizationLogger<AuthorizationLoggerTests>.CheckingRole(
            _mockLogger.Object.ForOwner<AuthorizationLoggerTests>(),
            "Manager",
            "user606");

        // Assert
        result.ShouldNotBeNull();
        _mockLogger.Verify(
            x => x.Log(
                LogLevel.Trace,
                new EventId(11005),
                It.IsAny<It.IsAnyType>(),
                null,
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }
}
