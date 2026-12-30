using Fdw.MessageLogging;
using Fdw.Web.RestEndpoints.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Web.RestEndpoints.Tests.Security;

/// <summary>
/// Tests for SecurityEndpointLog MessageLogging methods.
/// </summary>
public sealed class SecurityEndpointLogTests
{
    private readonly ILogger<SecurityEndpointLogTests> _logger = NullLogger<SecurityEndpointLogTests>.Instance;

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public void EndpointConfiguredReturnsMessage()
    {
        // Arrange
        var endpointName = "TestEndpoint";
        var securityTier = "Public";
        var route = "/test";

        // Act
        var result = SecurityEndpointLog<SecurityEndpointLogTests>.EndpointConfigured(_logger, endpointName, securityTier, route);

        // Assert
        result.ShouldNotBeNull();
        result.Code.ShouldBe("RESTENDPOINTS-11015");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public void RateLimitPolicyAppliedReturnsMessage()
    {
        // Arrange
        var endpointName = "TestEndpoint";
        var policyName = "Standard";

        // Act
        var result = SecurityEndpointLog<SecurityEndpointLogTests>.RateLimitPolicyApplied(_logger, endpointName, policyName);

        // Assert
        result.ShouldNotBeNull();
        result.Code.ShouldBe("RESTENDPOINTS-11016");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public void AuthorizationPolicyAppliedReturnsMessage()
    {
        // Arrange
        var endpointName = "TestEndpoint";
        var policyName = "fdw:connections:read";

        // Act
        var result = SecurityEndpointLog<SecurityEndpointLogTests>.AuthorizationPolicyApplied(_logger, endpointName, policyName);

        // Assert
        result.ShouldNotBeNull();
        result.Code.ShouldBe("RESTENDPOINTS-11017");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public void AnonymousAccessConfiguredReturnsMessage()
    {
        // Arrange
        var endpointName = "TestEndpoint";
        var route = "/test";

        // Act
        var result = SecurityEndpointLog<SecurityEndpointLogTests>.AnonymousAccessConfigured(_logger, endpointName, route);

        // Assert
        result.ShouldNotBeNull();
        result.Code.ShouldBe("RESTENDPOINTS-11018");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public void DevelopmentModeBypassActiveReturnsMessage()
    {
        // Arrange
        var endpointName = "TestEndpoint";

        // Act
        var result = SecurityEndpointLog<SecurityEndpointLogTests>.DevelopmentModeBypassActive(_logger, endpointName);

        // Assert
        result.ShouldNotBeNull();
        result.Code.ShouldBe("RESTENDPOINTS-11019");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public void AllLogMethodsAcceptNullLogger()
    {
        // Arrange
        var logger = NullLogger.Instance;

        // Act & Assert - should not throw
        SecurityEndpointLog<SecurityEndpointLogTests>.EndpointConfigured(logger.ForOwner<SecurityEndpointLogTests>(), "Test", "Public", "/test");
        SecurityEndpointLog<SecurityEndpointLogTests>.RateLimitPolicyApplied(logger.ForOwner<SecurityEndpointLogTests>(), "Test", "Standard");
        SecurityEndpointLog<SecurityEndpointLogTests>.AuthorizationPolicyApplied(logger.ForOwner<SecurityEndpointLogTests>(), "Test", "policy");
        SecurityEndpointLog<SecurityEndpointLogTests>.AnonymousAccessConfigured(logger.ForOwner<SecurityEndpointLogTests>(), "Test", "/test");
        SecurityEndpointLog<SecurityEndpointLogTests>.DevelopmentModeBypassActive(logger.ForOwner<SecurityEndpointLogTests>(), "Test");
    }
}
