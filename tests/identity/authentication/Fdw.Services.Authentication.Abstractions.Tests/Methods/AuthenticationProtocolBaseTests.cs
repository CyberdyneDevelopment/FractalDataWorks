using Fdw.Services.Authentication.Abstractions;
using Fdw.Services.Authentication.Abstractions.Methods;

namespace Fdw.Services.Authentication.Abstractions.Tests.Methods;

/// <summary>
/// Tests for AuthenticationProtocolBase class.
/// </summary>
public class AuthenticationProtocolBaseTests
{

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void PropertiesAreReadOnly()
    {
        // Arrange
        var protocol = new TestAuthenticationProtocol("Test", "1.0", true, true);

        // Assert - Properties should only have getters
        var type = typeof(IAuthenticationProtocol);
        type.GetProperty(nameof(IAuthenticationProtocol.Version))!.CanWrite.ShouldBeFalse();
        type.GetProperty(nameof(IAuthenticationProtocol.RequiresSecureTransport))!.CanWrite.ShouldBeFalse();
        type.GetProperty(nameof(IAuthenticationProtocol.SupportsTokens))!.CanWrite.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void ProtocolImplementsIAuthenticationProtocol()
    {
        // Arrange
        var protocol = new TestAuthenticationProtocol("Test", "1.0", true, true);

        // Assert
        protocol.ShouldBeAssignableTo<IAuthenticationProtocol>();
    }

    /// <summary>
    /// Testable implementation of AuthenticationProtocolBase.
    /// </summary>
    [ExcludeFromCodeCoverage]
    private sealed class TestAuthenticationProtocol : AuthenticationProtocolBase
    {
        public TestAuthenticationProtocol(
            string name,
            string version,
            bool requiresSecureTransport,
            bool supportsTokens)
            : base(name, version, requiresSecureTransport, supportsTokens)
        {
        }
    }
}
