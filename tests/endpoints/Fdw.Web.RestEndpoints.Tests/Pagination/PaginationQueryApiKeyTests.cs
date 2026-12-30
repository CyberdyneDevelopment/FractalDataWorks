using System;
using System.Threading.Tasks;
using System.Security.Claims;
using System.Threading;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Settings;
using Fdw.Web.RestEndpoints.Models;
using Fdw.Web.RestEndpoints.Pagination;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Web.RestEndpoints.Tests.Pagination;

/// <summary>
/// A caller an API key authenticated is a service running unattended, so the limits that protect an interactive caller do
/// not apply to it unless the ApiKey paging settings set one (FDW-1209). 0 means no limit, and an absent setting is refused,
/// never read as 0.
/// </summary>
[Trait("Priority", "P0")]
[Trait("Category", "Api")]
public sealed class PaginationQueryApiKeyTests
{
    private static readonly Guid TenantId = Guid.NewGuid();

    // Declared for every caller, or for exactly one tenant and role: a later setup wins, so an override is declared after the server value.
    private static void Declare(Mock<IEffectiveSettingsProvider> settings, string name, int value, Guid? tenantId = null, string? roleName = null)
    {
        if (tenantId is null && roleName is null)
        {
            settings
                .Setup(s => s.Read<int>(name, It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(value)));
            return;
        }

        settings
            .Setup(s => s.Read<int>(name, tenantId, roleName, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(value)));
    }

    // The interactive settings are declared for every test: the caller either never reads the ApiKey ones, or never reads these.
    private static Mock<IEffectiveSettingsProvider> Settings(int? apiKeyDefault, int? apiKeyMax)
    {
        var settings = new Mock<IEffectiveSettingsProvider> { DefaultValueProvider = global::Fdw.Tests.UnstatedSettingsProvider.Instance };
        settings
            .Setup(s => s.Read<int>(SettingDefinitions.DefaultPaginationSize, It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(100)));
        settings
            .Setup(s => s.Read<int>(SettingDefinitions.MaxPaginationSize, It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(1000)));
        if (apiKeyDefault is { } defaultSize)
            Declare(settings, SettingDefinitions.ApiKeyDefaultPaginationSize, defaultSize);
        if (apiKeyMax is { } maxSize)
            Declare(settings, SettingDefinitions.ApiKeyMaxPaginationSize, maxSize);
        return settings;
    }

    // The principal the ApiKey handler builds: identity named after the scheme, the tenant, and each role under both claim types.
    private static ClaimsPrincipal ApiKey(string? role = null)
    {
        var claims = new System.Collections.Generic.List<Claim> { new("tenantId", TenantId.ToString()) };
        if (role is not null)
        {
            claims.Add(new Claim("roles", role));
            claims.Add(new Claim(ClaimTypes.Role, role));
        }

        return new ClaimsPrincipal(new ClaimsIdentity(claims, ApiKeyAuthenticationSchemes.Prefix + "Keys"));
    }

    private static ClaimsPrincipal SignedIn()
        => new(new ClaimsIdentity([new Claim("tenantId", TenantId.ToString()), new Claim("agent", "true")], "Bearer"));

    private static DefaultHttpContext Context(string query, IEffectiveSettingsProvider settings, ClaimsPrincipal user)
    {
        var services = new Mock<IServiceProvider>();
        services.Setup(p => p.GetService(typeof(IEffectiveSettingsProvider))).Returns(settings);
        var context = new DefaultHttpContext { RequestServices = services.Object, User = user };
        context.Request.QueryString = new QueryString(query);
        return context;
    }

    [Fact]
    public async Task AnApiKeyWithNoTakeAndNoLimitIsUnlimited()
    {
        var paging = await PaginationQuery.Parse(Context("", Settings(0, 0).Object, ApiKey()), NullLogger<PaginationQueryApiKeyTests>.Instance, TestContext.Current.CancellationToken);

        paging.HasSucceeded(out var pagingValue).ShouldBeTrue();
        pagingValue!.IsUnlimited.ShouldBeTrue();
        pagingValue.Take.ShouldBe(PaginatedListRequest.NoLimitTake);
        pagingValue.Take.ShouldBeGreaterThan(100);
    }

    [Fact]
    public async Task AnApiKeyWithATakeOf5000AndNoLimitGetsExactlyThat()
    {
        var paging = await PaginationQuery.Parse(Context("?take=5000", Settings(0, 0).Object, ApiKey()), NullLogger<PaginationQueryApiKeyTests>.Instance, TestContext.Current.CancellationToken);

        paging.ShouldHaveSucceeded()!.Take.ShouldBe(5000);
        paging.ShouldHaveSucceeded().IsUnlimited.ShouldBeFalse();
    }

    [Fact]
    public async Task ASignedInUserKeepsTheDefaultPageAndTheCap()
    {
        var settings = Settings(0, 0).Object;

        var byDefault = await PaginationQuery.Parse(Context("", settings, SignedIn()), NullLogger<PaginationQueryApiKeyTests>.Instance, TestContext.Current.CancellationToken);
        var capped = await PaginationQuery.Parse(Context("?take=5000", settings, SignedIn()), NullLogger<PaginationQueryApiKeyTests>.Instance, TestContext.Current.CancellationToken);

        byDefault.ShouldHaveSucceeded()!.Take.ShouldBe(100);
        byDefault.ShouldHaveSucceeded().IsUnlimited.ShouldBeFalse();
        capped.ShouldHaveSucceeded()!.Take.ShouldBe(1000);
    }

    // Why the agent claim is not the marker: it is on agent keys only, and a person signed in can carry any claim a token holds.
    [Fact]
    public void OnlyTheSchemeThatAuthenticatedTheCallerMakesItAnApiKey()
    {
        ApiKeyAuthenticationSchemes.Authenticated(SignedIn()).ShouldBeFalse();
        ApiKeyAuthenticationSchemes.Authenticated(ApiKey()).ShouldBeTrue();
        ApiKeyAuthenticationSchemes.Authenticated(new ClaimsPrincipal(new ClaimsIdentity())).ShouldBeFalse();
    }

    [Fact]
    public async Task ANonZeroApiKeyDefaultAndMaxStillBoundTheRequest()
    {
        var settings = Settings(50, 200).Object;

        var byDefault = await PaginationQuery.Parse(Context("", settings, ApiKey()), NullLogger<PaginationQueryApiKeyTests>.Instance, TestContext.Current.CancellationToken);
        var capped = await PaginationQuery.Parse(Context("?take=900", settings, ApiKey()), NullLogger<PaginationQueryApiKeyTests>.Instance, TestContext.Current.CancellationToken);

        byDefault.ShouldHaveSucceeded()!.Take.ShouldBe(50);
        byDefault.ShouldHaveSucceeded().IsUnlimited.ShouldBeFalse();
        capped.ShouldHaveSucceeded()!.Take.ShouldBe(200);
    }

    [Fact]
    public async Task ANoLimitDefaultUnderANonZeroMaxIsCutAtTheMax()
    {
        var paging = await PaginationQuery.Parse(Context("", Settings(0, 200).Object, ApiKey()), NullLogger<PaginationQueryApiKeyTests>.Instance, TestContext.Current.CancellationToken);

        paging.ShouldHaveSucceeded()!.Take.ShouldBe(200);
        paging.ShouldHaveSucceeded().IsUnlimited.ShouldBeFalse();
    }

    [Fact]
    public async Task ATenantOverrideOfTheApiKeySettingsIsHonoured()
    {
        var settings = Settings(0, 0);
        Declare(settings, SettingDefinitions.ApiKeyMaxPaginationSize, 50, TenantId);

        var paging = await PaginationQuery.Parse(Context("?take=500", settings.Object, ApiKey()), NullLogger<PaginationQueryApiKeyTests>.Instance, TestContext.Current.CancellationToken);

        paging.ShouldHaveSucceeded()!.Take.ShouldBe(50);
    }

    [Fact]
    public async Task ARoleOverrideOfTheApiKeySettingsIsHonoured()
    {
        var settings = Settings(0, 0);
        Declare(settings, SettingDefinitions.ApiKeyMaxPaginationSize, 20, TenantId, "Auditor");

        var paging = await PaginationQuery.Parse(Context("?take=500", settings.Object, ApiKey("Auditor")), NullLogger<PaginationQueryApiKeyTests>.Instance, TestContext.Current.CancellationToken);

        paging.ShouldHaveSucceeded()!.Take.ShouldBe(20);
    }

    [Fact]
    public async Task TheApiKeySettingsAreResolvedForTheCallersTenantAndRole()
    {
        var settings = Settings(0, 0);

        await PaginationQuery.Parse(Context("", settings.Object, ApiKey("Auditor")), NullLogger<PaginationQueryApiKeyTests>.Instance, TestContext.Current.CancellationToken);

        settings.Verify(s => s.Read<int>(SettingDefinitions.ApiKeyMaxPaginationSize, TenantId, "Auditor", It.IsAny<CancellationToken>()), Times.Once);
        settings.Verify(s => s.Read<int>(SettingDefinitions.ApiKeyDefaultPaginationSize, TenantId, "Auditor", It.IsAny<CancellationToken>()), Times.Once);
    }

    // Why an absent setting fails instead of reading as 0: 0 is how an operator says no limit, so a setting nobody declared
    // must not be able to say it for them.
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task AnAbsentApiKeySettingFailsTheRequestInsteadOfBeingUnlimited(bool maxDeclared, bool defaultDeclared)
    {
        var settings = Settings(defaultDeclared ? 0 : null, maxDeclared ? 0 : null);

        var paging = await PaginationQuery.Parse(Context("", settings.Object, ApiKey()), NullLogger<PaginationQueryApiKeyTests>.Instance, TestContext.Current.CancellationToken);

        paging.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task ANegativeApiKeySettingFailsTheRequest()
    {
        var paging = await PaginationQuery.Parse(Context("", Settings(0, -1).Object, ApiKey()), NullLogger<PaginationQueryApiKeyTests>.Instance, TestContext.Current.CancellationToken);

        paging.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task TheApiKeySettingsAreNotNeededByASignedInUser()
    {
        var paging = await PaginationQuery.Parse(Context("", Settings(null, null).Object, SignedIn()), NullLogger<PaginationQueryApiKeyTests>.Instance, TestContext.Current.CancellationToken);

        paging.HasSucceeded(out var pagingValue).ShouldBeTrue();
        pagingValue!.Take.ShouldBe(100);
    }

    [Fact]
    public async Task AnUnlimitedApiKeyIsTheWholeListAsPageOne()
    {
        var context = Context("", Settings(0, 0).Object, ApiKey());

        var first = await PaginationQuery.ResolvePage(context, NullLogger<PaginationQueryApiKeyTests>.Instance, page: 1, requestedPageSize: null, TestContext.Current.CancellationToken);
        var second = await PaginationQuery.ResolvePage(context, NullLogger<PaginationQueryApiKeyTests>.Instance, page: 2, requestedPageSize: null, TestContext.Current.CancellationToken);

        first.ShouldHaveSucceeded()!.IsUnlimited.ShouldBeTrue();
        first.ShouldHaveSucceeded().Skip.ShouldBe(0);
        second.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task TheBatchSizeOfAnUnlimitedReadIsTheDefaultPaginationSize()
    {
        var batch = await PaginationQuery.ResolveBatchSize(Context("", Settings(0, 0).Object, ApiKey()), NullLogger<PaginationQueryApiKeyTests>.Instance, TestContext.Current.CancellationToken);

        batch.ShouldHaveSucceeded().ShouldBe(100);
    }
}
