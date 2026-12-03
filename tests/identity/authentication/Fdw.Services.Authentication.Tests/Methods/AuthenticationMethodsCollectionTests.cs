using System.Linq;
using Fdw.Services.Authentication.Abstractions.Methods;

namespace Fdw.Services.Authentication.Tests.Methods;

/// <summary>
/// The authentication methods declared in <c>Fdw.Services.Authentication</c> join <see cref="AuthenticationMethods"/>, which is declared in
/// <c>Fdw.Services.Authentication.Abstractions</c> (FDW-6324). The collection cannot see them when it is compiled, so they join through the
/// registration generator's module initializer of the host that references them, here this test assembly. They were declared
/// RestrictToCurrentCompilation, which that initializer skips, so ByName and ById answered NotFound and All() was empty.
/// </summary>
public sealed class AuthenticationMethodsCollectionTests
{
    private static readonly string[] Declared =
        ["ApiKey", "BearerToken", "Certificate", "FormBased", "JWT", "ManagedIdentity", "OAuth2", "OpenIDConnect"];

    public static TheoryData<string> DeclaredNames => new(Declared);

    [Theory]
    [MemberData(nameof(DeclaredNames))]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void EachDeclaredMethodIsFoundByItsName(string name)
    {
        var method = AuthenticationMethods.ByName(name);

        ReferenceEquals(method, AuthenticationMethods.NotFound).ShouldBeFalse($"AuthenticationMethods.ByName(\"{name}\") answered NotFound");
        method.Name.ShouldBe(name);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void AMethodIsFoundByItsIdAsTheSameOption()
    {
        var apiKey = AuthenticationMethods.ByName("ApiKey");

        AuthenticationMethods.ById(apiKey.Id).ShouldBeSameAs(apiKey);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void TheListHoldsEveryDeclaredMethod()
    {
        Declared.ShouldBeSubsetOf(AuthenticationMethods.All().Select(method => method.Name));
    }
}
