using System.Linq;
using Fdw.Claims.Abstractions;
using Fdw.Services.Authentication.Authorization;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Authentication.Tests.Authorization;

/// <summary>
/// FDW-9647: RFC 9396 authorization_details are read and written as the RFC states, each detail of a declared type with the fields that type
/// takes; anything else is refused with invalid_authorization_details, never dropped.
/// </summary>
public sealed class AuthorizationDetailsJsonTests
{
    private const string TenantId = "6f1c2d4e-0b7a-4c5e-9d3f-2a8b1c0e7f64";

    [Fact]
    [Trait("Priority", "P0")]
    public void ATenantDetailIsReadWithItsIdentifier()
    {
        var read = AuthorizationDetailsJson.Read($$"""[{"type":"tenant","identifiers":["{{TenantId}}"]}]""", NullLogger<AuthorizationDetailsJsonTests>.Instance);

        read.IsSuccess.ShouldBeTrue();
        var detail = read.ShouldHaveSucceeded().ShouldHaveSingleItem();
        detail.Type.ShouldBe("tenant");
        detail.Identifiers.ShouldBe([TenantId]);
        detail.Actions.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void WhatIsWrittenReadsBackTheSame()
    {
        var detail = new AuthorizationDetail("tenant", [], [], [], [TenantId], []);

        var json = AuthorizationDetailsJson.Write([detail]);
        var read = AuthorizationDetailsJson.Read(json, NullLogger<AuthorizationDetailsJsonTests>.Instance);

        json.ShouldBe($$"""[{"type":"tenant","identifiers":["{{TenantId}}"]}]""");
        read.ShouldHaveSucceeded().Single().Identifiers.ShouldBe([TenantId]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void NoDetailsIsAnEmptyArray()
    {
        AuthorizationDetailsJson.Write([]).ShouldBe("[]");
        AuthorizationDetailsJson.Read("[]", NullLogger<AuthorizationDetailsJsonTests>.Instance).ShouldHaveSucceeded().ShouldBeEmpty();
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("{\"type\":\"tenant\"}", "JSON array")]
    [InlineData("not json", "JSON array")]
    [InlineData("[\"tenant\"]", "JSON array")]
    [InlineData("[{\"identifiers\":[\"x\"]}]", "states no type")]
    [InlineData("[{\"type\":\"payment_initiation\"}]", "not one of the declared types")]
    [InlineData("[{\"type\":\"tenant\",\"identifiers\":[\"x\"],\"actions\":[\"read\"]}]", "'actions'")]
    [InlineData("[{\"type\":\"tenant\",\"identifiers\":\"x\"}]", "'identifiers'")]
    [InlineData("[{\"type\":\"tenant\"}]", "carries no 'identifiers'")]
    public void WhatCannotBeReadIsRefusedAsInvalidAuthorizationDetails(string json, string says)
    {
        var read = AuthorizationDetailsJson.Read(json, NullLogger<AuthorizationDetailsJsonTests>.Instance);

        read.IsFailure.ShouldBeTrue();
        var message = read.Messages.Single().Message;
        message.ShouldContain("invalid_authorization_details");
        message.ShouldContain(says);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void ATenantDetailReachesItsOwnTenantOnly()
    {
        var tenant = AuthorizationDetailTypes.ByName("tenant");
        var detail = new AuthorizationDetail("tenant", [], [], [], [TenantId], []);

        tenant.Reaches(detail, TenantId).ShouldBeTrue();
        tenant.Reaches(detail, TenantId.ToUpperInvariant()).ShouldBeTrue();
        tenant.Reaches(detail, "0d6e2f1a-5b4c-4e3d-8a9f-7c6b5a4e3d2c").ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void EveryTypeDeclaresOnlyMembersTheCollectionHolds()
    {
        var members = AuthorizationDetailMembers.All().Select(member => member.Name).ToList();

        members.ShouldBe(["locations", "actions", "datatypes", "identifiers", "privileges"], ignoreOrder: true);
        foreach (var type in AuthorizationDetailTypes.All())
        {
            type.Uses.ShouldAllBe(name => members.Contains(name));
            type.Requires.ShouldAllBe(name => type.Uses.Contains(name));
        }
    }
}
