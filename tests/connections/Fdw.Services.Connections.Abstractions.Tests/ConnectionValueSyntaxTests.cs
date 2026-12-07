using Fdw.Services.Connections.Abstractions.Authentication;

namespace Fdw.Services.Connections.Abstractions.Tests;

/// <summary>A value a connection states as a name is plain text, or it is refused when the connection is saved.</summary>
public sealed class ConnectionValueSyntaxTests
{
    [Theory]
    [InlineData("testuser")]
    [InlineData("domain\\user")]
    [InlineData("user@example.test")]
    [InlineData("client-id-0001")]
    [InlineData("")]
    [InlineData(null)]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void APlainNameIsAccepted(string? value) => ConnectionValueSyntax.IsPlainName(value).ShouldBeTrue();

    [Theory]
    [InlineData("a;b")]
    [InlineData("a=b")]
    [InlineData("a\"b")]
    [InlineData("a'b")]
    [InlineData("a\nb")]
    [InlineData("a\tb")]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void ANameThatCarriesASeparatorAQuoteOrAControlCharacterIsRefused(string value) => ConnectionValueSyntax.IsPlainName(value).ShouldBeFalse();
}
