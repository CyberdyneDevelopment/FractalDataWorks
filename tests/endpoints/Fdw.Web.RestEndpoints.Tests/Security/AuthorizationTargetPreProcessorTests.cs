using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Claims.Abstractions;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.Authorization;
using Fdw.Services.Authentication.Validation;
using Fdw.Web.RestEndpoints.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Web.RestEndpoints.Tests.Security;

/// <summary>
/// FDW-9650: a request that declares its targets with [AuthorizationTarget] is answered 403 unless a detail of the declared type in the token's
/// authorization_details reaches each one; a request that declares nothing is not checked.
/// </summary>
[Trait("Category", "Security")]
public sealed class AuthorizationTargetPreProcessorTests
{
    private const string Reached = "6f1c2d4e-0b7a-4c5e-9d3f-2a8b1c0e7f64";
    private const string Other = "0d9e8f7a-6b5c-4d3e-8f2a-1b0c9d8e7f6a";

    private static readonly string ClaimName = new AuthorizationDetailsClaim().Name;

    /// <summary>A request that declares nothing.</summary>
    public sealed class PlainRequest
    {
        public string TenantId { get; set; } = string.Empty;
    }

    /// <summary>A request whose property holds a tenant.</summary>
    public sealed class TenantRequest
    {
        [AuthorizationTarget("tenant")]
        public Guid TenantId { get; set; }
    }

    /// <summary>A request whose property holds several tenants, every one of which must be reached.</summary>
    public sealed class TenantsRequest
    {
        [AuthorizationTarget("tenant")]
        public IReadOnlyList<string> TenantIds { get; set; } = [];
    }

    /// <summary>A request base class that declares its tenant; every request built on it inherits the declaration.</summary>
    public abstract class TenantScopedRequestBase
    {
        [AuthorizationTarget("tenant")]
        public string? TenantId { get; set; }
    }

    /// <summary>A request built on the base, declaring nothing of its own.</summary>
    public sealed class InheritedTenantRequest : TenantScopedRequestBase
    {
        public string Name { get; set; } = string.Empty;
    }

    /// <summary>A test kind that resolves an item key to the tenants holding it: "two" to both tenants, "none" to nothing, "fail" to a failure.</summary>
    [TypeOption(typeof(AuthorizationTargetKinds), "holders")]
    public sealed class HoldersKind : AuthorizationTargetKindBase
    {
        public HoldersKind() : base("holders") { }

        public override Task<Result<IReadOnlyList<string>>> Resolve(string value, IServiceProvider services, CancellationToken cancellationToken = default)
            => Task.FromResult(value switch
            {
                "one" => Result<IReadOnlyList<string>>.Succeeded([Reached]),
                "two" => Result<IReadOnlyList<string>>.Succeeded([Reached, Other]),
                "none" => Result<IReadOnlyList<string>>.Succeeded([]),
                _ => Failure.From(AuthorizationTargetLog<HoldersKind>.DetailsUnreadable(NullLogger<HoldersKind>.Instance, "test", $"the item '{value}' cannot be read", "test")),
            });
    }

    /// <summary>A request whose item key is resolved to its holding tenants by the test kind.</summary>
    public sealed class ItemRequest
    {
        [AuthorizationTarget("tenant", Kind = "holders")]
        public string ItemKey { get; set; } = string.Empty;
    }

    /// <summary>A request that states a kind no assembly registered.</summary>
    public sealed class UnregisteredKindRequest
    {
        [AuthorizationTarget("tenant", Kind = "nobody-registered-this")]
        public string ItemKey { get; set; } = string.Empty;
    }

    /// <summary>A request that states the "value" kind.</summary>
    public sealed class ValueKindRequest
    {
        [AuthorizationTarget("tenant", Kind = "value")]
        public string TenantId { get; set; } = string.Empty;
    }

    /// <summary>A request whose tenant may be left out (FDW-9716).</summary>
    public sealed class OptionalTenantRequest
    {
        [AuthorizationTarget("tenant", Optional = true)]
        public string? TenantId { get; set; }
    }

    /// <summary>A request whose tenants may be left out, as a collection.</summary>
    public sealed class OptionalTenantsRequest
    {
        [AuthorizationTarget("tenant", Optional = true)]
        public IReadOnlyList<string> TenantIds { get; set; } = [];
    }

    /// <summary>A request whose item key may be left out, and is resolved by a kind when stated.</summary>
    public sealed class OptionalItemRequest
    {
        [AuthorizationTarget("tenant", Kind = "holders", Optional = true)]
        public string? ItemKey { get; set; }
    }

    // An API key, the kind whose requests are judged by their details (FDW-9787); the tests of the details use it.
    private static IPreProcessorContext Context(object request, params string[] details)
        => Context(ApiKeyAuthenticationSchemes.Prefix + "Tests", request, details);

    private static IPreProcessorContext Context(string authenticationType, object request, params string[] details)
    {
        var http = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider(),
            User = new ClaimsPrincipal(new ClaimsIdentity(
                details.Select(value => new Claim(ClaimName, value)).Prepend(new Claim("sub", "42")), authenticationType)),
        };
        http.Response.Body = new MemoryStream();

        var context = new Mock<IPreProcessorContext>();
        context.Setup(c => c.HttpContext).Returns(http);
        context.Setup(c => c.Request).Returns(request);
        return context.Object;
    }

    private static string Tenants(params string[] ids)
        => AuthorizationDetailsJson.Write([new AuthorizationDetail("tenant", [], [], [], ids, [])]);

    private static async Task<string> Detail(IPreProcessorContext context)
    {
        context.HttpContext.Response.Body.Position = 0;
        using var body = await JsonDocument.ParseAsync(context.HttpContext.Response.Body, cancellationToken: TestContext.Current.CancellationToken);
        return body.RootElement.GetProperty("detail").GetString().ShouldNotBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ARouteThatDeclaresNothingIsNotChecked()
    {
        var context = Context(new PlainRequest { TenantId = Other });

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        context.HttpContext.Response.StatusCode.ShouldNotBe(403);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ATargetADetailOfItsTypeReachesIsLetThrough()
    {
        var context = Context(new TenantRequest { TenantId = Guid.Parse(Reached) }, Tenants(Reached));

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        context.HttpContext.Response.StatusCode.ShouldNotBe(403);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ATargetNoDetailReachesIsAnswered403StatingTheTargetAndItsType()
    {
        var context = Context(new TenantRequest { TenantId = Guid.Parse(Other) }, Tenants(Reached));

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        context.HttpContext.Response.StatusCode.ShouldBe(403);
        var detail = await Detail(context);
        detail.ShouldContain(Other);
        detail.ShouldContain("tenant");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ACollectionWithOneElementNotReachedIsAnswered403StatingThatElement()
    {
        var context = Context(new TenantsRequest { TenantIds = [Reached, Other] }, Tenants(Reached));

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        context.HttpContext.Response.StatusCode.ShouldBe(403);
        (await Detail(context)).ShouldContain(Other);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task ACollectionWhoseEveryElementIsReachedIsLetThrough()
    {
        var context = Context(new TenantsRequest { TenantIds = [Reached, Other] }, Tenants(Reached, Other));

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        context.HttpContext.Response.StatusCode.ShouldNotBe(403);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ATokenWithNoAuthorizationDetailsIsRefusedOnARouteThatDeclaresATarget()
    {
        var context = Context(new TenantRequest { TenantId = Guid.Parse(Reached) });

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        context.HttpContext.Response.StatusCode.ShouldBe(403);
        (await Detail(context)).ShouldContain("authorization_details");
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task ADeclarationOnARequestBaseClassIsInheritedByTheRequestBuiltOnIt()
    {
        var context = Context(new InheritedTenantRequest { TenantId = Other }, Tenants(Reached));

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        context.HttpContext.Response.StatusCode.ShouldBe(403);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task ADeclaredTargetTheRequestLeavesEmptyIsRefused()
    {
        var context = Context(new InheritedTenantRequest(), Tenants(Reached));

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        context.HttpContext.Response.StatusCode.ShouldBe(403);
        (await Detail(context)).ShouldContain(nameof(TenantScopedRequestBase.TenantId));
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task ADetailCarriedAsOneClaimPerElementIsRead()
    {
        // A JWT's array claim reaches the principal as one claim per element, each that element's object.
        var context = Context(new TenantRequest { TenantId = Guid.Parse(Reached) }, $$"""{"type":"tenant","identifiers":["{{Reached}}"]}""");

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        context.HttpContext.Response.StatusCode.ShouldNotBe(403);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AKindThatResolvesToOneReachedValueIsLetThrough()
    {
        var context = Context(new ItemRequest { ItemKey = "one" }, Tenants(Reached));

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        context.HttpContext.Response.StatusCode.ShouldNotBe(403);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AKindThatResolvesToSeveralValuesIsLetThroughWhenEveryOneIsReached()
    {
        var context = Context(new ItemRequest { ItemKey = "two" }, Tenants(Reached, Other));

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        context.HttpContext.Response.StatusCode.ShouldNotBe(403);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AKindThatResolvesToSeveralValuesIsRefusedWhenOneIsNotReached()
    {
        var context = Context(new ItemRequest { ItemKey = "two" }, Tenants(Reached));

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        context.HttpContext.Response.StatusCode.ShouldBe(403);
        (await Detail(context)).ShouldContain(Other);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AKindThatResolvesToNoValueIsRefused()
    {
        var context = Context(new ItemRequest { ItemKey = "none" }, Tenants(Reached));

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        context.HttpContext.Response.StatusCode.ShouldBe(403);
        var detail = await Detail(context);
        detail.ShouldContain("holders");
        detail.ShouldContain("none");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AKindWhoseResolverFailsRefusesTheCall()
    {
        var context = Context(new ItemRequest { ItemKey = "broken" }, Tenants(Reached));

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        context.HttpContext.Response.StatusCode.ShouldBe(403);
        var detail = await Detail(context);
        detail.ShouldContain("holders");
        detail.ShouldContain("broken");
        detail.ShouldContain("cannot be read");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AKindNoAssemblyRegisteredRefusesTheCallAndIsNeverCalled()
    {
        var context = Context(new UnregisteredKindRequest { ItemKey = "one" }, Tenants(Reached));

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        context.HttpContext.Response.StatusCode.ShouldBe(403);
        var detail = await Detail(context);
        detail.ShouldContain("nobody-registered-this");
        detail.ShouldContain("no kind of that name is registered");
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task TheValueKindMatchesTheValueItself()
    {
        var reached = Context(new ValueKindRequest { TenantId = Reached }, Tenants(Reached));
        var refused = Context(new ValueKindRequest { TenantId = Other }, Tenants(Reached));

        await new AuthorizationTargetPreProcessor().PreProcessAsync(reached, CancellationToken.None);
        await new AuthorizationTargetPreProcessor().PreProcessAsync(refused, CancellationToken.None);

        reached.HttpContext.Response.StatusCode.ShouldNotBe(403);
        refused.HttpContext.Response.StatusCode.ShouldBe(403);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task TheValueKindResolvesAValueToItselfAsASingleItem()
    {
        var resolved = await new ValueAuthorizationTargetKind().Resolve("abc", new ServiceCollection().BuildServiceProvider(), CancellationToken.None);

        resolved.IsSuccess.ShouldBeTrue();
        resolved.ShouldHaveSucceeded().ShouldBe(["abc"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AnOptionalTargetTheRequestLeavesEmptyIsSkipped()
    {
        var context = Context(new OptionalTenantRequest(), Tenants(Reached));

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        context.HttpContext.Response.StatusCode.ShouldNotBe(403);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AnOptionalTargetTheRequestLeavesEmptyIsSkippedEvenForATokenWithNoDetails()
    {
        var context = Context(new OptionalTenantRequest());

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        context.HttpContext.Response.StatusCode.ShouldNotBe(403);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AnOptionalTargetWithAValueADetailReachesIsLetThrough()
    {
        var context = Context(new OptionalTenantRequest { TenantId = Reached }, Tenants(Reached));

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        context.HttpContext.Response.StatusCode.ShouldNotBe(403);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AnOptionalTargetWithAValueNoDetailReachesIsRefused()
    {
        var context = Context(new OptionalTenantRequest { TenantId = Other }, Tenants(Reached));

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        context.HttpContext.Response.StatusCode.ShouldBe(403);
        (await Detail(context)).ShouldContain(Other);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ATargetThatIsNotOptionalAndEmptyIsStillRefused()
    {
        var context = Context(new TenantsRequest(), Tenants(Reached));

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        context.HttpContext.Response.StatusCode.ShouldBe(403);
        (await Detail(context)).ShouldContain(nameof(TenantsRequest.TenantIds));
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task AnOptionalCollectionWithNoElementsIsSkipped()
    {
        var context = Context(new OptionalTenantsRequest { TenantIds = [] }, Tenants(Reached));

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        context.HttpContext.Response.StatusCode.ShouldNotBe(403);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task AnOptionalCollectionWithAnElementNotReachedIsRefused()
    {
        var context = Context(new OptionalTenantsRequest { TenantIds = [Reached, Other] }, Tenants(Reached));

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        context.HttpContext.Response.StatusCode.ShouldBe(403);
        (await Detail(context)).ShouldContain(Other);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task AnOptionalTargetWithAKindIsSkippedWhenEmptyAndResolvedWhenStated()
    {
        var skipped = Context(new OptionalItemRequest(), Tenants(Reached));
        var reached = Context(new OptionalItemRequest { ItemKey = "one" }, Tenants(Reached));
        var refused = Context(new OptionalItemRequest { ItemKey = "two" }, Tenants(Reached));

        await new AuthorizationTargetPreProcessor().PreProcessAsync(skipped, CancellationToken.None);
        await new AuthorizationTargetPreProcessor().PreProcessAsync(reached, CancellationToken.None);
        await new AuthorizationTargetPreProcessor().PreProcessAsync(refused, CancellationToken.None);

        skipped.HttpContext.Response.StatusCode.ShouldNotBe(403);
        reached.HttpContext.Response.StatusCode.ShouldNotBe(403);
        refused.HttpContext.Response.StatusCode.ShouldBe(403);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void ReadCarriesOptionalWithEachTarget()
    {
        var targets = AuthorizationTargets.Read(new OptionalTenantRequest());

        targets.ShouldHaveSingleItem().Optional.ShouldBeTrue();
        AuthorizationTargets.Read(new TenantRequest { TenantId = Guid.Parse(Reached) }).ShouldHaveSingleItem().Optional.ShouldBeFalse();
    }

    // FDW-9787: each kind of credential states how its requests are judged.

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData(SessionAuthenticationType.SchemePrefix, "Session")]
    [InlineData(LocalKeyAuthenticationType.SchemePrefix, "LocalKey")]
    [InlineData(JwtBearerAuthenticationType.SchemePrefix, "JwtBearer")]
    [InlineData(ApiKeyAuthenticationSchemes.Prefix, "ApiKey")]
    public void ACredentialKindIsReadFromTheSchemeNameItsIdentityCarries(string prefix, string kind)
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "42")], prefix + "Tests"));

        CredentialKinds.Of(principal).Name.ShouldBe(kind);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData(SessionAuthenticationType.SchemePrefix)]
    [InlineData(LocalKeyAuthenticationType.SchemePrefix)]
    [InlineData(JwtBearerAuthenticationType.SchemePrefix)]
    public async Task APersonWithNoDetailsIsJudgedByThePermissionCheckAlone(string prefix)
    {
        var context = Context(prefix + "Tests", new TenantRequest { TenantId = Guid.Parse(Reached) });

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        context.HttpContext.Response.StatusCode.ShouldNotBe(403);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task APersonWhoseTokenCarriesDetailsThatDoNotReachTheTargetIsRefused()
    {
        var context = Context(SessionAuthenticationType.SchemePrefix + "Tests", new TenantRequest { TenantId = Guid.Parse(Reached) }, Tenants(Other));

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        context.HttpContext.Response.StatusCode.ShouldBe(403);
        (await Detail(context)).ShouldContain(Reached);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task APersonWhoseTokenCarriesDetailsThatReachTheTargetIsLetThrough()
    {
        var context = Context(SessionAuthenticationType.SchemePrefix + "Tests", new TenantRequest { TenantId = Guid.Parse(Reached) }, Tenants(Reached));

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        context.HttpContext.Response.StatusCode.ShouldNotBe(403);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("AuthenticationTypes.Federation")]
    [InlineData("Bearer")]
    [InlineData("")]
    public async Task ACredentialOfAnUnknownKindIsRefusedAndTheMessageSaysSo(string authenticationType)
    {
        var context = Context(authenticationType, new TenantRequest { TenantId = Guid.Parse(Reached) });

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        context.HttpContext.Response.StatusCode.ShouldBe(403);
        (await Detail(context)).ShouldContain("kind of credential");
    }

    // FDW-9788: a detail grants the actions it states, and only on what it reaches.

    /// <summary>A request whose property holds a project, a target of the type these tests declare that uses actions.</summary>
    public sealed class ProjectRequest
    {
        [AuthorizationTarget("project")]
        public string ProjectId { get; set; } = string.Empty;
    }

    private static string Project(string[] actions, params string[] ids)
        => AuthorizationDetailsJson.Write([new AuthorizationDetail("project", [], actions, [], ids, [])]);

    // A call by an API key to a route that asks for the permission policy, so the check reads what the route requires as it does at run time.
    private static IPreProcessorContext Route(string policy, string[] details, string target = Reached)
    {
        var context = Context(new ProjectRequest { ProjectId = target }, details);
        context.HttpContext.SetEndpoint(new Endpoint(
            requestDelegate: null, new EndpointMetadataCollection(new AuthorizeAttribute { Policy = policy }), displayName: "route"));
        return context;
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ADetailThatStatesTheRoutesPermissionLetsTheCallThrough()
    {
        var context = Route("items:read", [Project(["items:read"], Reached)]);

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        context.HttpContext.Response.StatusCode.ShouldNotBe(403);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ADetailThatDoesNotStateTheRoutesPermissionRefusesTheCallNamingThePermissionAndTheTarget()
    {
        var context = Route("items:write", [Project(["items:read"], Reached)]);

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        context.HttpContext.Response.StatusCode.ShouldBe(403);
        var detail = await Detail(context);
        detail.ShouldContain("items:write");
        detail.ShouldContain(Reached);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AWildcardActionCoversWhatThePermissionRuleSaysItCovers()
    {
        PermissionCoverage.Covers(["items:*"], "items:write").ShouldBeTrue();
        var context = Route("items:write", [Project(["items:*"], Reached)]);

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        context.HttpContext.Response.StatusCode.ShouldNotBe(403);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ADetailThatStatesNoActionsLimitsNothing()
    {
        var context = Route("items:write", [Project([], Reached)]);

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        context.HttpContext.Response.StatusCode.ShouldNotBe(403);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task OneOfTwoDetailsThatReachTheTargetStatingTheActionIsEnough()
    {
        var context = Route("items:write", [Project(["items:read"], Reached), Project(["items:write"], Reached)]);

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        context.HttpContext.Response.StatusCode.ShouldNotBe(403);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ADetailOfAnotherTypeLendsNoActions()
    {
        var context = Route("items:write", [Tenants(Reached), Project(["items:read"], Reached)]);

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        context.HttpContext.Response.StatusCode.ShouldBe(403);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ADetailThatDoesNotReachTheTargetGrantsNoActionOnIt()
    {
        var context = Route("items:write", [Project(["items:write"], Other)]);

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        context.HttpContext.Response.StatusCode.ShouldBe(403);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task ARouteThatAsksForSeveralPermissionsIsMetByAnyOne()
    {
        var context = Route($"items:read{PermissionPolicyName.Alternative}items:write", [Project(["items:read"], Reached)]);

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        context.HttpContext.Response.StatusCode.ShouldNotBe(403);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task ARouteThatAsksForNoPermissionLeavesNothingToCompare()
    {
        var context = Context(new ProjectRequest { ProjectId = Reached }, Project(["items:read"], Reached));

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        context.HttpContext.Response.StatusCode.ShouldNotBe(403);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void ACredentialKindNoOptionStatesIsNotFound()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "42")], "AuthenticationTypes.Federation"));

        CredentialKinds.Of(principal).ShouldBeSameAs(CredentialKinds.NotFound);
    }

    // FDW-9790: what the check reached is kept for the handler.
    [Fact]
    [Trait("Priority", "P0")]
    public async Task ATargetTheCheckLetThroughIsAvailableToTheHandlerWithTheDetailThatReachedIt()
    {
        var context = Context(new TenantRequest { TenantId = Guid.Parse(Reached) }, Tenants(Reached));

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        var target = ReachedTargets.Of(context.HttpContext).ShouldHaveSingleItem();
        target.Type.ShouldBe("tenant");
        target.Value.ShouldBe(Reached);
        target.Resolved.ShouldBe([Reached]);
        target.Details.ShouldHaveSingleItem().Type.ShouldBe("tenant");
        ReachedTargets.Consulted(context.HttpContext).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task EveryDeclaredTargetIsListedInTheOrderTheRequestDeclaresThem()
    {
        var context = Context(new TenantsRequest { TenantIds = [Other, Reached] }, Tenants(Reached, Other));

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        ReachedTargets.Of(context.HttpContext).Select(target => target.Value).ShouldBe([Other, Reached]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ATargetAKindResolvedListsTheValueAsStatedAndWhatItResolvedTo()
    {
        var context = Context(new ItemRequest { ItemKey = "two" }, Tenants(Reached, Other));

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        var target = ReachedTargets.Of(context.HttpContext).ShouldHaveSingleItem();
        target.Value.ShouldBe("two");
        target.Resolved.ShouldBe([Reached, Other]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ADetailThatReachesSeveralResolvedValuesIsListedOnce()
    {
        var context = Context(new ItemRequest { ItemKey = "two" }, Tenants(Reached, Other));

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        ReachedTargets.Of(context.HttpContext).ShouldHaveSingleItem().Details.Count.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AnOptionalTargetTheRequestLeavesEmptyIsNotListed()
    {
        var context = Context(new OptionalTenantRequest(), Tenants(Reached));

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        ReachedTargets.Of(context.HttpContext).ShouldBeEmpty();
        ReachedTargets.Consulted(context.HttpContext).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ARouteThatDeclaresNoTargetListsNothing()
    {
        var context = Context(new PlainRequest { TenantId = Other }, Tenants(Reached));

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        ReachedTargets.Of(context.HttpContext).ShouldBeEmpty();
        ReachedTargets.Consulted(context.HttpContext).ShouldBeFalse();
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData(SessionAuthenticationType.SchemePrefix)]
    [InlineData(JwtBearerAuthenticationType.SchemePrefix)]
    public async Task APersonJudgedByThePermissionCheckAloneListsNothingAndTheHandlerCanTell(string prefix)
    {
        var context = Context(prefix + "Tests", new TenantRequest { TenantId = Guid.Parse(Reached) });

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        context.HttpContext.Response.StatusCode.ShouldNotBe(403);
        ReachedTargets.Of(context.HttpContext).ShouldBeEmpty();
        ReachedTargets.Consulted(context.HttpContext).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ARefusedCallKeepsNothingForTheHandler()
    {
        var context = Context(new TenantsRequest { TenantIds = [Reached, Other] }, Tenants(Reached));

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        context.HttpContext.Response.StatusCode.ShouldBe(403);
        ReachedTargets.Of(context.HttpContext).ShouldBeEmpty();
        ReachedTargets.Consulted(context.HttpContext).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task EveryReadOfWhatTheCheckReachedIsTheAnswerItJudged()
    {
        var context = Context(new TenantRequest { TenantId = Guid.Parse(Reached) }, Tenants(Reached));

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context, CancellationToken.None);

        ReachedTargets.Of(context.HttpContext).ShouldBeSameAs(ReachedTargets.Of(context.HttpContext));
    }
}
