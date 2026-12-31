using System;
using Fdw.MessageLogging;
using Fdw.Services.Authentication.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Authentication.Tests.Logging;

/// <summary>
/// Unit tests for the <see cref="AuthenticationProviderLogger{T}"/> MessageLogging methods.
/// </summary>
public sealed class AuthenticationProviderLoggerTests
{
    private readonly Mock<ILogger> _logger = new();

    public AuthenticationProviderLoggerTests()
    {
        _logger.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
    }

    private void VerifyLogged(LogLevel level, int eventId) =>
        _logger.Verify(
            l => l.Log(
                level,
                new EventId(eventId),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public void GettingAuthenticationProducesDebugMessageWithCorrectCode()
    {
        var result = AuthenticationProviderLogger<AuthenticationProviderLoggerTests>.GettingAuthentication(_logger.Object.ForOwner<AuthenticationProviderLoggerTests>(), "Jwt");

        result.Code.ShouldBe("AUTHENTICATION-11006");
        VerifyLogged(LogLevel.Debug, 11006);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public void NoFactoryRegisteredProducesErrorMessageWithCorrectCode()
    {
        var result = AuthenticationProviderLogger<AuthenticationProviderLoggerTests>.NoFactoryRegistered(_logger.Object.ForOwner<AuthenticationProviderLoggerTests>(), "Jwt");

        result.Code.ShouldBe("AUTHENTICATION-61006");
        VerifyLogged(LogLevel.Error, 61006);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public void GettingAuthenticationByConfigurationNameProducesDebugMessageWithCorrectCode()
    {
        var result = AuthenticationProviderLogger<AuthenticationProviderLoggerTests>.GettingAuthenticationByConfigurationName(_logger.Object.ForOwner<AuthenticationProviderLoggerTests>(), "Primary");

        result.Code.ShouldBe("AUTHENTICATION-11007");
        VerifyLogged(LogLevel.Debug, 11007);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public void AuthenticationConfigurationNotFoundProducesWarningMessageWithCorrectCode()
    {
        var result = AuthenticationProviderLogger<AuthenticationProviderLoggerTests>.AuthenticationConfigurationNotFound(_logger.Object.ForOwner<AuthenticationProviderLoggerTests>(), "Primary");

        result.Code.ShouldBe("AUTHENTICATION-31000");
        VerifyLogged(LogLevel.Warning, 31000);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public void ConfigurationLoadFailedProducesErrorMessageWithCorrectCode()
    {
        var result = AuthenticationProviderLogger<AuthenticationProviderLoggerTests>.ConfigurationLoadFailed(_logger.Object.ForOwner<AuthenticationProviderLoggerTests>(), "Primary", "JwtAuthenticationConfiguration");

        result.Code.ShouldBe("AUTHENTICATION-91005");
        VerifyLogged(LogLevel.Error, 91005);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public void AuthenticationConfigurationLoadedProducesInformationMessageWithCorrectCode()
    {
        var result = AuthenticationProviderLogger<AuthenticationProviderLoggerTests>.AuthenticationConfigurationLoaded(_logger.Object.ForOwner<AuthenticationProviderLoggerTests>(), "Primary", "Jwt");

        result.Code.ShouldBe("AUTHENTICATION-11008");
        VerifyLogged(LogLevel.Information, 11008);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public void FactoryNotRegisteredInDiProducesErrorMessageWithCorrectCode()
    {
        var result = AuthenticationProviderLogger<AuthenticationProviderLoggerTests>.FactoryNotRegisteredInDi(_logger.Object.ForOwner<AuthenticationProviderLoggerTests>(), "Primary", "JwtAuthenticationServiceFactory");

        result.Code.ShouldBe("AUTHENTICATION-61007");
        VerifyLogged(LogLevel.Error, 61007);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public void CreatingAuthenticationWithFactoryProducesDebugMessageWithCorrectCode()
    {
        var result = AuthenticationProviderLogger<AuthenticationProviderLoggerTests>.CreatingAuthenticationWithFactory(_logger.Object.ForOwner<AuthenticationProviderLoggerTests>(), "Primary", "JwtAuthenticationServiceFactory");

        result.Code.ShouldBe("AUTHENTICATION-11009");
        VerifyLogged(LogLevel.Debug, 11009);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public void GetAuthenticationByNameExceptionProducesErrorMessageWithCorrectCode()
    {
        var result = AuthenticationProviderLogger<AuthenticationProviderLoggerTests>.GetAuthenticationByNameException(
            _logger.Object.ForOwner<AuthenticationProviderLoggerTests>(), new InvalidOperationException("nope"), "Primary");

        result.Code.ShouldBe("AUTHENTICATION-91006");
        VerifyLogged(LogLevel.Error, 91006);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public void AttemptingTypedAuthenticationProducesDebugMessageWithCorrectCode()
    {
        var result = AuthenticationProviderLogger<AuthenticationProviderLoggerTests>.AttemptingTypedAuthentication(_logger.Object.ForOwner<AuthenticationProviderLoggerTests>(), "IJwtAuthenticationService");

        result.Code.ShouldBe("AUTHENTICATION-11010");
        VerifyLogged(LogLevel.Debug, 11010);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public void AuthenticationCastSucceededProducesDebugMessageWithCorrectCode()
    {
        var result = AuthenticationProviderLogger<AuthenticationProviderLoggerTests>.AuthenticationCastSucceeded(_logger.Object.ForOwner<AuthenticationProviderLoggerTests>(), "IJwtAuthenticationService");

        result.Code.ShouldBe("AUTHENTICATION-11011");
        VerifyLogged(LogLevel.Debug, 11011);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public void AuthenticationCastFailedProducesWarningMessageWithCorrectCode()
    {
        var result = AuthenticationProviderLogger<AuthenticationProviderLoggerTests>.AuthenticationCastFailed(_logger.Object.ForOwner<AuthenticationProviderLoggerTests>(), "IJwtAuthenticationService", "OpenIddictAuthenticationService");

        result.Code.ShouldBe("AUTHENTICATION-91007");
        VerifyLogged(LogLevel.Warning, 91007);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public void ParentProviderRegistrationFailedProducesErrorMessageWithCorrectCode()
    {
        var result = AuthenticationProviderLogger<AuthenticationProviderLoggerTests>.DomainConfigurationProviderRegistrationFailed(_logger.Object.ForOwner<AuthenticationProviderLoggerTests>(), "gateway unreachable");

        result.Code.ShouldBe("AUTHENTICATION-61008");
        VerifyLogged(LogLevel.Error, 61008);
    }

    [Fact]
    [Trait("Priority", "P2")]
    [Trait("Category", "Security")]
    public void CacheClearedProducesDebugMessageWithTheCount()
    {
        var result = AuthenticationProviderLogger<AuthenticationProviderLoggerTests>.CacheCleared(_logger.Object.ForOwner<AuthenticationProviderLoggerTests>(), 7);

        result.Code.ShouldBe("AUTHENTICATION-11015");
        result.Message.ShouldBe("Cleared 7 cached authentication configuration(s)");
        VerifyLogged(LogLevel.Debug, 11015);
    }
}
