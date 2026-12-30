using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Logging;
using Fdw.Services.Workspaces;
using Fdw.Web.RestEndpoints.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Endpoints.Tests;

/// <summary>
/// FDW-8015: every read of a path or a container answers its owner and what the caller may do about it, as the ownership service states them, and
/// fails when the service cannot decide.
/// </summary>
public sealed class ItemOwnerAnswerReadsTests
{
    private const string StoreName = "SharedFeeds";
    private const string PathName = "vendor";
    private const string FeedName = "AcmeFeed";
    private static readonly Guid StoreId = Guid.Parse("0193f000-0000-7000-8000-000000000001");
    private static readonly Guid PathId = Guid.Parse("0193f000-0000-7000-8000-000000000010");
    private static readonly Guid FeedId = Guid.Parse("0193f000-0000-7000-8000-000000000020");

    private static readonly DataStoreItemOwner VendorTeam = new(
        Guid.Parse("0193f000-0000-7000-8000-0000000000f1"), "VendorTeam", Guid.Parse("0193f000-0000-7000-8000-0000000000c1"), "Acme",
        Guid.Parse("0193f000-0000-7000-8000-0000000000a1"), ThroughPath: false);

    [Fact]
    [Trait("Priority", "P0")]
    public async Task TheReadByContainerNameShowsTheOwnerAndWhatTheCallerMayDo()
    {
        var endpoint = Factory.Create<ByName>(Services(Ownership().Object), NullLogger<GetContainerEndpointBase>.Instance, Stores().Object, Connections());

        var read = await endpoint.Read(new GetContainerRequest { Name = StoreName, PathName = PathName, ContainerName = FeedName }, TestContext.Current.CancellationToken);

        Shows(read.ShouldHaveSucceeded()!);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task TheReadByContainerIdShowsTheOwnerAndWhatTheCallerMayDo()
    {
        var endpoint = Factory.Create<ById>(Services(Ownership().Object), NullLogger<GetContainerByIdEndpointBase>.Instance, Stores().Object, Connections());

        var read = await endpoint.Read(new ContainerIdRequest { Id = FeedId }, TestContext.Current.CancellationToken);

        Shows(read.ShouldHaveSucceeded()!);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ThePathsReadShowsEachPathAndContainer()
    {
        var endpoint = Factory.Create<Paths>(Services(Ownership().Object), NullLogger<GetDataStorePathsEndpointBase>.Instance, Stores().Object);

        var read = await endpoint.Read(new DataStoreNameRequest { Name = StoreName }, TestContext.Current.CancellationToken);

        var path = read.ShouldHaveSucceeded()!.ShouldHaveSingleItem();
        Shows(path);
        Shows(path.Containers.ShouldHaveSingleItem());
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ThePathsReadWithoutContainersShowsTheOwnerOfEachPath()
    {
        var body = new MemoryStream();
        var endpoint = Factory.Create<Paths>(
            context =>
            {
                Services(Ownership().Object)(context);
                context.Request.QueryString = new QueryString("?containers=false");
                context.Response.Body = body;
            },
            NullLogger<GetDataStorePathsEndpointBase>.Instance, Stores().Object);

        var read = await endpoint.Read(new DataStoreNameRequest { Name = StoreName }, TestContext.Current.CancellationToken);
        await endpoint.Answer(read.ShouldHaveSucceeded()!, TestContext.Current.CancellationToken);

        using var sent = JsonDocument.Parse(body.ToArray());
        var path = sent.RootElement[0];
        path.GetProperty("owner").GetProperty("workspaceName").GetString().ShouldBe("VendorTeam");
        path.GetProperty("owner").GetProperty("organizationName").GetString().ShouldBe("Acme");
        path.GetProperty("mayReleaseOwner").GetBoolean().ShouldBeTrue();
        path.GetProperty("maySetOwner").GetBoolean().ShouldBeFalse();
        path.GetProperty("ownerChangeByOverride").GetBoolean().ShouldBeTrue();
        path.TryGetProperty("containers", out _).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task TheContainersOfAStoreShowTheirOwnersAskedForThePageAtOnce()
    {
        var ownership = Ownership();
        var endpoint = Factory.Create<StoreContainers>(
            context =>
            {
                Services(ownership.Object)(context);
                context.Request.RouteValues["Name"] = StoreName;
            },
            NullLogger<SearchDataStoreContainersEndpointBase>.Instance, Stores().Object, StorePages(null).Object);

        var page = await endpoint.Read(new PaginatedListRequest { Skip = 0, Take = 10 }, TestContext.Current.CancellationToken);

        var item = (await page.ShouldHaveSucceeded()!.Items.ToListAsync(TestContext.Current.CancellationToken)).ShouldHaveSingleItem();
        Shows(item);
        item.Description.ShouldBe("The vendor's ledger feed");
        ownership.Verify(o => o.Standings(It.IsAny<IReadOnlyList<DataStoreItemReference>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task AContainerOfAStoreIsFoundByADescriptionThatSaysTheTextWhenItsNameDoesNot(bool described, int found)
    {
        var pages = StorePages(described ? [FeedId] : []);
        var endpoint = Factory.Create<StoreContainers>(
            context =>
            {
                Services(Ownership().Object)(context);
                context.Request.RouteValues["Name"] = StoreName;
                context.Request.QueryString = new QueryString("?q=ledger");
            },
            NullLogger<SearchDataStoreContainersEndpointBase>.Instance, Stores().Object, pages.Object);
        endpoint.ReadSearch();

        var page = await endpoint.Read(new PaginatedListRequest { Skip = 0, Take = 10 }, TestContext.Current.CancellationToken);

        (await page.ShouldHaveSucceeded()!.Items.ToListAsync(TestContext.Current.CancellationToken)).Count.ShouldBe(found);
        pages.Verify(p => p.Described(It.Is<IReadOnlyCollection<Guid>>(ids => ids.Contains(FeedId)), It.Is<DomainSearch>(search => search.Text == "ledger"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheListOfAllContainersReadsDescriptionsOnlyForACallerWhoMayReadDataStoresAndSaysWhenItLeftThemOut(bool mayRead)
    {
        var pages = new Mock<IDataStoreContainerPages>(MockBehavior.Strict);
        pages.Setup(p => p.Page(null, null, mayRead, 0, 10, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataStoreContainerPage>.Succeeded(new DataStoreContainerPage([], false, null)));
        var endpoint = Factory.Create<AllContainers>(Services(Ownership().Object), NullLogger<ListDataStoreContainersEndpointBase>.Instance, pages.Object, Authorization(mayRead));

        var page = await endpoint.Read(new PaginatedListRequest { Skip = 0, Take = 10 }, TestContext.Current.CancellationToken);

        page.HasSucceeded(out _).ShouldBeTrue(page.CurrentMessage);
        (endpoint.Left is null).ShouldBe(mayRead);
        if (!mayRead)
            endpoint.Left.ShouldBe(["description"]);
        pages.VerifyAll();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task TheListOfAllContainersShowsTheirOwnersAskedForThePageAtOnce()
    {
        var ownership = Ownership();
        var endpoint = Factory.Create<AllContainers>(Services(ownership.Object), NullLogger<ListDataStoreContainersEndpointBase>.Instance, Pages(2), Authorization(true));

        var page = await endpoint.Read(new PaginatedListRequest { Skip = 0, Take = 10 }, TestContext.Current.CancellationToken);

        var items = await page.ShouldHaveSucceeded()!.Items.ToListAsync(TestContext.Current.CancellationToken);
        items.Count.ShouldBe(2);
        foreach (var item in items)
            Shows(item);
        ownership.Verify(o => o.Standings(It.IsAny<IReadOnlyList<DataStoreItemReference>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AReadFailsWhenTheCallersRightsCannotBeDecided()
    {
        var ownership = new Mock<IDataStoreItemOwnership>(MockBehavior.Strict);
        ownership.Setup(o => o.Standings(It.IsAny<IReadOnlyList<DataStoreItemReference>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(DataStoreItemOwnershipLog<ItemOwnerAnswerReadsTests>.StoreNotFound(NullLogger<ItemOwnerAnswerReadsTests>.Instance, StoreName)));
        var endpoint = Factory.Create<ById>(Services(ownership.Object), NullLogger<GetContainerByIdEndpointBase>.Instance, Stores().Object, Connections());

        var read = await endpoint.Read(new ContainerIdRequest { Id = FeedId }, TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
    }

    private static void Shows(IDataStoreItemOwnerAnswer answer)
    {
        answer.Owner!.WorkspaceName.ShouldBe("VendorTeam");
        answer.Owner.OrganizationName.ShouldBe("Acme");
        (answer.MaySetOwner, answer.MayReleaseOwner, answer.OwnerChangeByOverride, answer.OwnerChangeRecorded).ShouldBe((false, true, true, true));
    }

    private static Action<DefaultHttpContext> Services(IDataStoreItemOwnership ownership) =>
        context => context.AddTestServices(services => services.AddLogging().AddSingleton(ownership).AddSingleton(NeverPromoted()));

    // FDW-8984: a container read asks where the thing came from; nothing here was promoted.
    private static IPromotionSources NeverPromoted()
    {
        var sources = new Mock<IPromotionSources>(MockBehavior.Strict);
        sources.Setup(s => s.PromotedFrom(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<WorkspacePromotedFrom?>.NoValue());
        return sources.Object;
    }

    private static Mock<IDataStoreItemOwnership> Ownership()
    {
        var ownership = new Mock<IDataStoreItemOwnership>(MockBehavior.Strict);
        ownership.Setup(o => o.Standings(It.IsAny<IReadOnlyList<DataStoreItemReference>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<DataStoreItemReference> items, CancellationToken _) => Result<IReadOnlyList<DataStoreItemStanding>>.Succeeded([.. items.Select(_ => new DataStoreItemStanding(VendorTeam, false, true, true, true))]));
        return ownership;
    }

    private static Mock<IDataStoreConfigurationProvider> Stores()
    {
        var container = new DataContainerConfiguration { Id = FeedId, Name = FeedName };
        var path = new DataPathConfiguration { Id = PathId, Name = PathName, PathValue = PathName, Containers = [container] };
        IDataStoreImplementationConfiguration store = new DataStoreImplementationConfiguration
        {
            Id = StoreId, Name = StoreName, Domain = "DataStore", Implementation = "NoSuchStoreType", Paths = [path],
        };

        var stores = new Mock<IDataStoreConfigurationProvider>();
        stores.Setup(s => s.Get<DataPathConfiguration>(StoreName, It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<DataPathConfiguration>>.Succeeded([path]));
        stores.Setup(s => s.Get<DataPathConfiguration, DataContainerConfiguration>(StoreName, PathId, It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<DataContainerConfiguration>>.Succeeded([container]));
        stores.Setup(s => s.Get<DataContainerConfiguration, DataContainerFieldConfiguration>(StoreName, FeedId, It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<DataContainerFieldConfiguration>>.Succeeded([]));
        stores.Setup(s => s.Get<DataContainerConfiguration, DataContainerKeyConfiguration>(StoreName, FeedId, It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<DataContainerKeyConfiguration>>.Succeeded([]));
        stores.Setup(s => s.Get(StoreName, It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataStoreImplementationConfiguration>.Succeeded(store));
        stores.Setup(s => s.Get(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<IDataStoreImplementationConfiguration>>.Succeeded([store]));
        stores.Setup(s => s.Get(StoreName, It.IsAny<int>(), ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataStoreImplementationConfiguration>.Succeeded(store));
        return stores;
    }

    // The container reads of one store: the containers a description finds, as stated, and the description of the feed.
    private static Mock<IDataStoreContainerPages> StorePages(IReadOnlyCollection<Guid>? found)
    {
        var pages = new Mock<IDataStoreContainerPages>(MockBehavior.Strict);
        if (found is not null)
        {
            pages.Setup(p => p.Described(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<DomainSearch>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<IReadOnlyCollection<Guid>>.Succeeded(found));
        }

        pages.Setup(p => p.Descriptions(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyDictionary<Guid, string>>.Succeeded(new Dictionary<Guid, string> { [FeedId] = "The vendor's ledger feed" }));
        return pages;
    }

    private static IAuthorizationService Authorization(bool allowed)
    {
        var authorization = new Mock<IAuthorizationService>(MockBehavior.Strict);
        authorization.Setup(a => a.AuthorizeAsync(It.IsAny<System.Security.Claims.ClaimsPrincipal>(), null, "datastores:read"))
            .ReturnsAsync(allowed ? AuthorizationResult.Success() : AuthorizationResult.Failed());
        return authorization.Object;
    }

    private static IConnectionConfigurationProvider Connections() => new Mock<IConnectionConfigurationProvider>(MockBehavior.Strict).Object;

    private static IDataStoreContainerPages Pages(int count)
    {
        List<DataStoreContainerEntry> entries =
            [.. Enumerable.Range(0, count).Select(_ => new DataStoreContainerEntry(Guid.CreateVersion7(), StoreId, StoreName, PathId, PathName, FeedName, "Table", 0))];
        var pages = new Mock<IDataStoreContainerPages>();
        pages.Setup(p => p.Page(null, null, true, 0, 10, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataStoreContainerPage>.Succeeded(new DataStoreContainerPage(entries, false, null)));
        return pages.Object;
    }

    private sealed class ByName(
        Microsoft.Extensions.Logging.ILogger<GetContainerEndpointBase> logger, IDataStoreConfigurationProvider stores, IConnectionConfigurationProvider connections)
        : GetContainerEndpointBase(logger, stores, connections)
    {
        public Task<Result<DataStoreContainerDetailDto?>> Read(GetContainerRequest request, CancellationToken ct) => FindByIdentifier(request, ct);
    }

    private sealed class ById(
        Microsoft.Extensions.Logging.ILogger<GetContainerByIdEndpointBase> logger, IDataStoreConfigurationProvider stores, IConnectionConfigurationProvider connections)
        : GetContainerByIdEndpointBase(logger, stores, connections)
    {
        public Task<Result<DataStoreContainerDetailDto?>> Read(ContainerIdRequest request, CancellationToken ct) => FindByIdentifier(request, ct);
    }

    private sealed class Paths(Microsoft.Extensions.Logging.ILogger<GetDataStorePathsEndpointBase> logger, IDataStoreConfigurationProvider stores)
        : GetDataStorePathsEndpointBase(logger, stores)
    {
        public Task<Result<List<DataStorePathResponse>?>> Read(DataStoreNameRequest request, CancellationToken ct) => FindByIdentifier(request, ct);

        public Task Answer(List<DataStorePathResponse> found, CancellationToken ct) => SendFound(found, ct);
    }

    private sealed class StoreContainers(
        Microsoft.Extensions.Logging.ILogger<SearchDataStoreContainersEndpointBase> logger, IDataStoreConfigurationProvider stores, IDataStoreContainerPages pages)
        : SearchDataStoreContainersEndpointBase(logger, stores, pages)
    {
        public void ReadSearch() => Search = Fdw.Web.RestEndpoints.Pagination.ListSearch.Parse(HttpContext, NullLogger<StoreContainers>.Instance).ShouldHaveSucceeded()!;

        public Task<Result<ConfigurationPage<DataStoreContainerListItem>>> Read(PaginatedListRequest paging, CancellationToken ct) => LoadPage(paging, ct);
    }

    private sealed class AllContainers(
        Microsoft.Extensions.Logging.ILogger<ListDataStoreContainersEndpointBase> logger, IDataStoreContainerPages pages, IAuthorizationService authorization)
        : ListDataStoreContainersEndpointBase(logger, pages, authorization)
    {
        public IReadOnlyList<string>? Left => LeftOut;

        public Task<Result<ConfigurationPage<DataStoreContainerWithPathDto>>> Read(PaginatedListRequest paging, CancellationToken ct) => LoadPage(paging, ct);
    }
}
