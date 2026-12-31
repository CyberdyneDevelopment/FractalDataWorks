using System;
using System.Threading.Tasks;
using System.Security.Claims;
using System.Threading;
using Fdw.Results;
using Fdw.Services.Settings;
using Fdw.Web.RestEndpoints.Pagination;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Web.RestEndpoints.Tests.Pagination;

/// <summary>
/// Every list endpoint reads its page through <see cref="PaginationQuery"/>, so what it parses, how it
/// sizes the page from settings and what it refuses is what every list endpoint does.
/// </summary>
[Trait("Priority", "P1")]
[Trait("Category", "Api")]
public sealed class PaginationQueryTests
{
    private static Mock<IEffectiveSettingsProvider> Settings(int defaultSize, int maxSize)
    {
        var settings = new Mock<IEffectiveSettingsProvider> { DefaultValueProvider = global::Fdw.Tests.UnstatedSettingsProvider.Instance };
        settings
            .Setup(s => s.Read<int>(SettingDefinitions.DefaultPaginationSize, It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(defaultSize)));
        settings
            .Setup(s => s.Read<int>(SettingDefinitions.MaxPaginationSize, It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(maxSize)));
        return settings;
    }

    private static DefaultHttpContext Context(string query, IEffectiveSettingsProvider? settings)
    {
        var services = new Mock<IServiceProvider>();
        services.Setup(p => p.GetService(typeof(IEffectiveSettingsProvider))).Returns(settings!);
        var context = new DefaultHttpContext { RequestServices = services.Object };
        context.Request.QueryString = new QueryString(query);
        return context;
    }

    private static DefaultHttpContext Context(string query, int defaultSize = 25, int maxSize = 1000)
        => Context(query, Settings(defaultSize, maxSize).Object);

    [Fact]
    public async Task NoQueryMeansTheFirstPageOfTheDefaultPaginationSize()
    {
        var paging = await PaginationQuery.Parse(Context("", defaultSize: 25), NullLogger<PaginationQueryTests>.Instance, TestContext.Current.CancellationToken);

        paging.HasSucceeded(out var pagingValue).ShouldBeTrue();
        pagingValue!.Skip.ShouldBe(0);
        pagingValue.Take.ShouldBe(25);
    }

    [Fact]
    public async Task SkipAndTakeAreRead()
    {
        var paging = await PaginationQuery.Parse(Context("?skip=20&take=10"), NullLogger<PaginationQueryTests>.Instance, TestContext.Current.CancellationToken);

        paging.ShouldHaveSucceeded()!.Skip.ShouldBe(20);
        paging.ShouldHaveSucceeded().Take.ShouldBe(10);
    }

    // Why these are refused rather than replaced: they used to be swapped for the default page, so a
    // caller's mistake came back as a page it never asked for.
    [Theory]
    [InlineData("?skip=-5")]
    [InlineData("?skip=abc")]
    [InlineData("?take=0")]
    [InlineData("?take=xyz")]
    public async Task InvalidValuesAreRefused(string query)
    {
        var paging = await PaginationQuery.Parse(Context(query), NullLogger<PaginationQueryTests>.Instance, TestContext.Current.CancellationToken);

        paging.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task TheMaxPaginationSizeSettingCapsTheTake()
    {
        var paging = await PaginationQuery.Parse(Context("?take=500", maxSize: 50), NullLogger<PaginationQueryTests>.Instance, TestContext.Current.CancellationToken);

        paging.ShouldHaveSucceeded()!.Take.ShouldBe(50);
    }

    [Fact]
    public async Task TheMaxPaginationSizeSettingCapsTheDefaultToo()
    {
        var paging = await PaginationQuery.Parse(Context("", defaultSize: 100, maxSize: 20), NullLogger<PaginationQueryTests>.Instance, TestContext.Current.CancellationToken);

        paging.ShouldHaveSucceeded()!.Take.ShouldBe(20);
    }

    [Fact]
    public async Task AMaxAboveTheOldBuiltInCeilingIsHonoured()
    {
        var paging = await PaginationQuery.Parse(Context("?take=5000", maxSize: 5000), NullLogger<PaginationQueryTests>.Instance, TestContext.Current.CancellationToken);

        paging.ShouldHaveSucceeded()!.Take.ShouldBe(5000);
    }

    // Why a missing setting fails instead of falling back: the fallbacks were constants nothing could
    // override, and they hid that the settings were never read at all.
    [Theory]
    [InlineData(0, 1000)]
    [InlineData(25, 0)]
    public async Task AMissingPaginationSettingFailsTheRequest(int defaultSize, int maxSize)
    {
        var paging = await PaginationQuery.Parse(Context("", defaultSize, maxSize), NullLogger<PaginationQueryTests>.Instance, TestContext.Current.CancellationToken);

        paging.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task NoSettingsProviderFailsTheRequest()
    {
        var paging = await PaginationQuery.Parse(Context("", settings: null), NullLogger<PaginationQueryTests>.Instance, TestContext.Current.CancellationToken);

        paging.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task TheSettingsAreResolvedForTheCallersTenantAndRole()
    {
        var tenantId = Guid.NewGuid();
        var settings = Settings(25, 1000);
        var context = Context("?take=500", settings.Object);
        context.User = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("tenantId", tenantId.ToString()),
            new Claim(ClaimTypes.Role, "Admin"),
        ], "test"));

        await PaginationQuery.Parse(context, NullLogger<PaginationQueryTests>.Instance, TestContext.Current.CancellationToken);

        settings.Verify(s => s.Read<int>(SettingDefinitions.MaxPaginationSize, tenantId, "Admin", It.IsAny<CancellationToken>()), Times.Once);
        settings.Verify(s => s.Read<int>(SettingDefinitions.DefaultPaginationSize, tenantId, "Admin", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task APageNumberBecomesASkipOfWholePages()
    {
        var paging = await PaginationQuery.ResolvePage(Context(""), NullLogger<PaginationQueryTests>.Instance, page: 3, requestedPageSize: 10, TestContext.Current.CancellationToken);

        paging.ShouldHaveSucceeded()!.Skip.ShouldBe(20);
        paging.ShouldHaveSucceeded().Take.ShouldBe(10);
    }

    [Fact]
    public async Task NoPageSizeMeansTheDefaultPaginationSize()
    {
        var paging = await PaginationQuery.ResolvePage(Context("", defaultSize: 40), NullLogger<PaginationQueryTests>.Instance, page: 2, requestedPageSize: null, TestContext.Current.CancellationToken);

        paging.ShouldHaveSucceeded()!.Skip.ShouldBe(40);
        paging.ShouldHaveSucceeded().Take.ShouldBe(40);
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(1, 0)]
    public async Task APageOrPageSizeBelowOneIsRefused(int page, int pageSize)
    {
        var paging = await PaginationQuery.ResolvePage(Context(""), NullLogger<PaginationQueryTests>.Instance, page, pageSize, TestContext.Current.CancellationToken);

        paging.IsFailure.ShouldBeTrue();
    }

    // --- The most rows a data query may read to filter or sort on a calculated field (FDW-1045) ---

    private static Mock<IEffectiveSettingsProvider> RowCapSettings(int cap)
    {
        var settings = new Mock<IEffectiveSettingsProvider> { DefaultValueProvider = global::Fdw.Tests.UnstatedSettingsProvider.Instance };
        settings
            .Setup(s => s.Read<int>(SettingDefinitions.MaxCalculatedFilterRows, It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(cap)));
        return settings;
    }

    [Fact]
    public async Task TheCalculatedRowCapIsReadFromTheSettings()
    {
        var cap = await PaginationQuery.ResolveCalculatedRowCap(Context("", RowCapSettings(250).Object), NullLogger<PaginationQueryTests>.Instance, TestContext.Current.CancellationToken);

        cap.HasSucceeded(out var capValue).ShouldBeTrue();
        capValue.ShouldBe(250);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public async Task ACalculatedRowCapThatResolvesToNothingPositiveIsRefused(int resolved)
        => (await PaginationQuery.ResolveCalculatedRowCap(Context("", RowCapSettings(resolved).Object), NullLogger<PaginationQueryTests>.Instance, TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();

    [Fact]
    public async Task WithNoSettingsProviderTheCalculatedRowCapIsRefused()
        => (await PaginationQuery.ResolveCalculatedRowCap(Context("", (IEffectiveSettingsProvider?)null), NullLogger<PaginationQueryTests>.Instance, TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
}
