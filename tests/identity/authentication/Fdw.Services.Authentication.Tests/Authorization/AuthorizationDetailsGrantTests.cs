using System.Linq;
using System.Security.Claims;
using Fdw.Claims.Abstractions;
using Fdw.Services.Authentication.Authorization;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Authentication.Tests.Authorization;

/// <summary>
/// FDW-9648: what a credential carries of what its holder is granted. Nothing asked carries every grant; asked-for details each covered by a
/// grant are carried as asked; anything else is refused with invalid_authorization_details, never trimmed to fit.
/// </summary>
public sealed class AuthorizationDetailsGrantTests
{
    private const string Larosai = "6f1c2d4e-0b7a-4c5e-9d3f-2a8b1c0e7f64";
    private const string Cyberdyne = "0d6e2f1a-5b4c-4e3d-8a9f-7c6b5a4e3d2c";

    [Fact]
    [Trait("Priority", "P0")]
    public void NothingAskedCarriesEveryGrant()
    {
        var carried = AuthorizationDetailsGrant.Narrow([Tenant(Larosai), Tenant(Cyberdyne)], [], NullLogger<AuthorizationDetailsGrantTests>.Instance);

        carried.IsSuccess.ShouldBeTrue();
        carried.ShouldHaveSucceeded().SelectMany(detail => detail.Identifiers).ShouldBe([Larosai, Cyberdyne]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void AnAskedForDetailAGrantCoversIsCarriedAsAsked()
    {
        var carried = AuthorizationDetailsGrant.Narrow([Tenant(Larosai), Tenant(Cyberdyne)], [Tenant(Cyberdyne)], NullLogger<AuthorizationDetailsGrantTests>.Instance);

        carried.IsSuccess.ShouldBeTrue();
        carried.ShouldHaveSucceeded().ShouldHaveSingleItem().Identifiers.ShouldBe([Cyberdyne]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void AnAskedForDetailMayNarrowTheValuesOfOneGrant()
    {
        var carried = AuthorizationDetailsGrant.Narrow([Tenant(Larosai, Cyberdyne)], [Tenant(Larosai)], NullLogger<AuthorizationDetailsGrantTests>.Instance);

        carried.IsSuccess.ShouldBeTrue();
        carried.ShouldHaveSucceeded().ShouldHaveSingleItem().Identifiers.ShouldBe([Larosai]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void AnAskedForDetailNoGrantCoversIsRefused()
    {
        var carried = AuthorizationDetailsGrant.Narrow([Tenant(Larosai)], [Tenant(Larosai), Tenant(Cyberdyne)], NullLogger<AuthorizationDetailsGrantTests>.Instance);

        carried.IsFailure.ShouldBeTrue();
        var message = carried.Messages.Single().Message;
        message.ShouldContain("invalid_authorization_details");
        message.ShouldContain("detail 1 of type 'tenant'");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void AskingForAnythingWithNoGrantIsRefused()
    {
        AuthorizationDetailsGrant.Narrow([], [Tenant(Larosai)], NullLogger<AuthorizationDetailsGrantTests>.Instance).IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void AGrantIsNotWidenedByCase()
    {
        AuthorizationDetailsGrant.Narrow([Tenant(Larosai)], [Tenant(Larosai.ToUpperInvariant())], NullLogger<AuthorizationDetailsGrantTests>.Instance).IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void APrincipalCarriesOneJsonClaimPerDetailAndReadsThemBack()
    {
        var claims = AuthorizationDetailClaims.Claims([Tenant(Larosai), Tenant(Cyberdyne)]);
        var read = AuthorizationDetailClaims.Read(new ClaimsPrincipal(new ClaimsIdentity(claims, "test")), NullLogger<AuthorizationDetailsGrantTests>.Instance);

        claims.Select(claim => claim.Type).ShouldBe([ClaimDefinitions.authorization_details.Name, ClaimDefinitions.authorization_details.Name]);
        claims.ShouldAllBe(claim => claim.ValueType == "JSON");
        claims[0].Value.ShouldBe($$"""{"type":"tenant","identifiers":["{{Larosai}}"]}""");
        read.IsSuccess.ShouldBeTrue();
        read.ShouldHaveSucceeded().SelectMany(detail => detail.Identifiers).ShouldBe([Larosai, Cyberdyne]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void AClaimValueHoldingTwoDetailsIsRefused()
    {
        var read = AuthorizationDetailClaims.Read([$$"""[{"type":"tenant","identifiers":["{{Larosai}}"]}]"""], NullLogger<AuthorizationDetailsGrantTests>.Instance);

        read.IsFailure.ShouldBeTrue();
        read.Messages.Single().Message.ShouldContain("invalid_authorization_details");
    }

    private static AuthorizationDetail Tenant(params string[] identifiers)
        => new("tenant", [], [], [], identifiers, []);
}
