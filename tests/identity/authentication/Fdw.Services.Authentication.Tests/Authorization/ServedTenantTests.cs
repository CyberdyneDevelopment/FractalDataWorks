using System;
using System.Linq;
using System.Security.Claims;
using Fdw.Claims.Abstractions;
using Fdw.Services.Authentication.Authorization;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Authentication.Tests.Authorization;

/// <summary>
/// FDW-9652: the tenant a user's credentials serve is an RFC 9396 tenant detail, never the retired custom audience claim. A credential issued
/// before the upgrade carries only that claim, and is read as serving no tenant until it is re-issued.
/// </summary>
public sealed class ServedTenantTests
{
    private static readonly Guid Larosai = Guid.Parse("6f1c2d4e-0b7a-4c5e-9d3f-2a8b1c0e7f64");
    private static readonly Guid Cyberdyne = Guid.Parse("0d6e2f1a-5b4c-4e3d-8a9f-7c6b5a4e3d2c");

    [Fact]
    [Trait("Priority", "P0")]
    public void TheTenantDetailStatesTheTenantAsItsOneIdentifier()
    {
        AuthorizationDetailsJson.WriteDetail(ServedTenant.Detail(Larosai))
            .ShouldBe($$"""{"type":"tenant","identifiers":["{{Larosai}}"]}""");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void APrincipalServesTheTenantOfItsTenantDetail()
    {
        var served = ServedTenant.Of(Principal(AuthorizationDetailClaims.Claims([ServedTenant.Detail(Larosai)]).ToArray()), NullLogger<ServedTenantTests>.Instance);

        served.IsSuccess.ShouldBeTrue(served.CurrentMessage);
        served.ShouldHaveSucceeded().ShouldBe(Larosai);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void APrincipalWithNoTenantDetailServesNone()
    {
        var served = ServedTenant.Of(Principal(), NullLogger<ServedTenantTests>.Instance);

        served.IsNone.ShouldBeTrue(served.CurrentMessage);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void ACredentialIssuedBeforeTheUpgradeIsReadAsServingNoTenant()
    {
        var served = ServedTenant.Of(Principal(new Claim("audience", Larosai.ToString())), NullLogger<ServedTenantTests>.Instance);

        served.IsNone.ShouldBeTrue(served.CurrentMessage);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void TenantDetailsThatStateTwoTenantsAreRefused()
    {
        var served = ServedTenant.Of(
            Principal(AuthorizationDetailClaims.Claims([ServedTenant.Detail(Larosai), ServedTenant.Detail(Cyberdyne)]).ToArray()), NullLogger<ServedTenantTests>.Instance);

        served.IsFailure.ShouldBeTrue();
        served.Messages.Single().Message.ShouldContain("invalid_authorization_details");
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void TheClaimFdw9652RetiredIsNotDeclared()
    {
        ReferenceEquals(ClaimDefinitions.ByName("audience"), ClaimDefinitions.NotFound).ShouldBeTrue();
    }

    private static ClaimsPrincipal Principal(params Claim[] claims) => new(new ClaimsIdentity(claims, "test"));
}
