using System;
using System.Linq;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Claims.Abstractions;
using Fdw.Results;
using Fdw.Services.Authentication.Authorization;
using Fdw.Services.TokenManagers;
using Fdw.Services.TokenManagers.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Shouldly;
using Xunit;

namespace Fdw.Services.Authentication.Tests.Tokens;

/// <summary>
/// FDW-9648: a token carries its RFC 9396 details as the RFC's <c>authorization_details</c> claim, one JSON array of objects, and a principal
/// read from the token carries them in the shape <see cref="AuthorizationDetailClaims"/> reads.
/// </summary>
public sealed class IssuedAuthorizationDetailsTests
{
    private const string Larosai = """{"type":"tenant","identifiers":["6f1c2d4e-0b7a-4c5e-9d3f-2a8b1c0e7f64"]}""";
    private const string Cyberdyne = """{"type":"tenant","identifiers":["0d6e2f1a-5b4c-4e3d-8a9f-7c6b5a4e3d2c"]}""";

    [Fact]
    [Trait("Priority", "P0")]
    public async Task TheTokenCarriesTheDetailsAsOneJsonArrayOfObjects()
    {
        var issued = await Issue([Larosai, Cyberdyne]);

        issued.HasSucceeded(out var issuedValue).ShouldBeTrue(issued.CurrentMessage);
        using var payload = JsonDocument.Parse(Base64UrlEncoder.Decode(issuedValue!.AccessToken.Split('.')[1]));
        var details = payload.RootElement.GetProperty(ClaimDefinitions.authorization_details.Name);
        details.ValueKind.ShouldBe(JsonValueKind.Array);
        details.EnumerateArray().Select(detail => detail.GetRawText()).ShouldBe([Larosai, Cyberdyne]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task OneDetailIsStillAnArray()
    {
        var issued = await Issue([Larosai]);

        using var payload = JsonDocument.Parse(Base64UrlEncoder.Decode(issued.ShouldHaveSucceeded().AccessToken.Split('.')[1]));
        payload.RootElement.GetProperty(ClaimDefinitions.authorization_details.Name).ValueKind.ShouldBe(JsonValueKind.Array);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task APrincipalReadFromTheTokenReadsTheDetailsBack()
    {
        var issued = await Issue([Larosai, Cyberdyne]);

        var principal = new ClaimsPrincipal(new ClaimsIdentity(new JsonWebToken(issued.ShouldHaveSucceeded().AccessToken).Claims, "test"));
        var read = AuthorizationDetailClaims.Read(principal, NullLogger<IssuedAuthorizationDetailsTests>.Instance);

        read.HasSucceeded(out var readValue).ShouldBeTrue(read.CurrentMessage);
        readValue!.Select(detail => AuthorizationDetailsJson.WriteDetail(detail)).ShouldBe([Larosai, Cyberdyne]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ATokenWithNoDetailsCarriesNoClaim()
    {
        var issued = await Issue([]);

        using var payload = JsonDocument.Parse(Base64UrlEncoder.Decode(issued.ShouldHaveSucceeded().AccessToken.Split('.')[1]));
        payload.RootElement.TryGetProperty(ClaimDefinitions.authorization_details.Name, out _).ShouldBeFalse();
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("not json")]
    [InlineData("\"tenant\"")]
    [InlineData("""{"type":"tenant","identifiers":["a"]},{"type":"tenant","identifiers":["b"]}""")]
    public async Task AValueThatIsNotExactlyOneJsonObjectIsRefused(string value)
    {
        var issued = await Issue([value]);

        issued.IsFailure.ShouldBeTrue();
        issued.CurrentMessage.ShouldNotBeNull().ShouldContain("authorization_details");
    }

    private static Task<Result<IssuedToken>> Issue(string[] details)
        => new JwtTokenIssuer(new JwtTokenIssuerConfiguration { Issuer = "https://fdw.test", Lifetime = TimeSpan.FromMinutes(15) }, new FixedKey())
            .Issue(new IssuanceRequest
            {
                PrincipalId = Guid.CreateVersion7(),
                TenantId = Guid.CreateVersion7(),
                Audience = "reference-api",
                Scopes = [],
                AuthenticationMethods = ["pwd"],
                AuthorizationDetails = details,
            }, TestContext.Current.CancellationToken);

    private sealed class FixedKey : ISigningCredentialProvider
    {
        private readonly SigningCredentials _credentials = new(
            new RsaSecurityKey(RSA.Create(2048)) { KeyId = "test-key" },
            SecurityAlgorithms.RsaSha256);

        public Task<Result<SigningCredentials>> Current(CancellationToken cancellationToken = default)
            => Task.FromResult(Result<SigningCredentials>.Succeeded(_credentials));
    }
}
