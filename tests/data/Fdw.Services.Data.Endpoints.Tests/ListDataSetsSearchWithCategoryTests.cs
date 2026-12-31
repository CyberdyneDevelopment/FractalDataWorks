using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Web.RestEndpoints.Models;
using Fdw.Web.RestEndpoints.Pagination;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Endpoints.Tests;

/// <summary>
/// FDW-6119: on <c>GET /datasets</c>, <c>?q=</c> narrows the list the <c>?category=</c> selection makes, so a data set is kept only when its name, display name or
/// abbreviation was found and it sits under the category (or one below it). The record provider answers the query on the domain table (every data set in name
/// order, or those the search finds), and the data set provider the set read of their categories and the page (FDW-8332), all stand-ins, so what is asserted is
/// what the list keeps and in which order.
/// </summary>
[Trait("Priority", "P1")]
[Trait("Category", "Api")]
public sealed class ListDataSetsSearchWithCategoryTests
{
    private static readonly Guid Finance = Guid.Parse("00000000-0000-0000-0000-0000000000c1");
    private static readonly Guid Loans = Guid.Parse("00000000-0000-0000-0000-0000000000c2");
    private static readonly Guid Sports = Guid.Parse("00000000-0000-0000-0000-0000000000c3");

    private static readonly SimpleDataSetConfiguration InFinance = Simple("GasInFinance", Finance);
    private static readonly SimpleDataSetConfiguration InLoans = Simple("GasInLoans", Loans);
    private static readonly SimpleDataSetConfiguration InFinanceNotFound = Simple("OilInFinance", Finance);
    private static readonly SimpleDataSetConfiguration InSports = Simple("GasInSports", Sports);

    private static SimpleDataSetConfiguration Simple(string name, Guid category) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        Implementation = SimpleDataSetConfiguration.ImplementationName,
        CategoryId = category,
    };

    private static CategoryDomainConfiguration Node(Guid id, Guid? parent, string name, string display) => new()
    {
        Id = id,
        Name = name,
        DisplayName = display,
        ParentCategoryId = parent,
        Implementation = DataSetCategoryConfiguration.ImplementationName,
    };

    private static async IAsyncEnumerable<T> Stream<T>(IEnumerable<T> rows)
    {
        foreach (var row in rows)
        {
            yield return row;
        }

        await Task.CompletedTask.ConfigureAwait(false);
    }

    private static Mock<ICategoryConfigurationProvider> Categories()
    {
        CategoryDomainConfiguration[] rows = [Node(Finance, null, "finance", "Finance"), Node(Loans, Finance, "loans", "Loans"), Node(Sports, null, "sports", "Sports")];
        var categories = new Mock<ICategoryConfigurationProvider>();
        categories
            .Setup(c => c.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DomainQuery query, CancellationToken _) => Result<ConfigurationPage<CategoryDomainConfiguration>>.Succeeded(new ConfigurationPage<CategoryDomainConfiguration>(query.Skip, query.Take, false, _ => Stream(rows))));
        return categories;
    }

    private static Mock<IDataSetStatuses> Statuses()
    {
        var view = new Mock<IDataSetStatusView>();
        view
            .Setup(v => v.StatusOfNested(It.IsAny<IDataSetImplementationConfiguration>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataSetStatus?>.NoValue());
        var statuses = new Mock<IDataSetStatuses>();
        statuses.Setup(s => s.Read(It.IsAny<CancellationToken>())).ReturnsAsync(Result<IDataSetStatusView>.Succeeded(view.Object));
        return statuses;
    }

    private static readonly SimpleDataSetConfiguration[] All = [InFinance, InLoans, InSports, InFinanceNotFound];

    // The query on the domain table: with no search every data set, in name order; with one, the three that mention gas, and not the one about oil.
    private static Mock<IDataSetRecordProvider> Records()
    {
        var records = new Mock<IDataSetRecordProvider>();
        records
            .Setup(r => r.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DomainQuery query, CancellationToken _) => Result<ConfigurationPage<DataSetDomainConfiguration>>.Succeeded(new ConfigurationPage<DataSetDomainConfiguration>(query.Skip, query.Take, false, _ => Stream(All
                    .Where(dataSet => query.Search is null || dataSet.Name.StartsWith("Gas", StringComparison.Ordinal))
                    .Select(dataSet => new DataSetDomainConfiguration { Id = dataSet.Id, Name = dataSet.Name })))));
        return records;
    }

    // The set read of the selected data sets' categories, and the page, each the data sets whose ids it is asked for, in the order asked.
    private static Mock<IDataSetConfigurationProvider> DataSets()
    {
        var dataSets = new Mock<IDataSetConfigurationProvider>();
        dataSets
            .Setup(p => p.Get(It.IsAny<IReadOnlyCollection<Guid>>(), ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<Guid> ids, int _, ConfigurationReadOptions _, CancellationToken _) =>
                Result<IReadOnlyList<IDataSetImplementationConfiguration>>.Succeeded([.. Having(ids)]));
        dataSets
            .Setup(p => p.Get(It.IsAny<DomainQuery>(), ConfigurationLevels.RecordOnly, It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DomainQuery query, int _, ConfigurationReadOptions _, CancellationToken _) => Result<ConfigurationPage<IDataSetImplementationConfiguration>>.Succeeded(new ConfigurationPage<IDataSetImplementationConfiguration>(query.Skip, query.Take, false, _ => Stream(Having(Asked(query))))));
        return dataSets;
    }

    private static IEnumerable<IDataSetImplementationConfiguration> Having(IEnumerable<Guid> ids) =>
        ids.Select(id => All.Single(dataSet => dataSet.Id == id));

    // The ids of the page's Id In condition.
    private static IEnumerable<Guid> Asked(DomainQuery query) =>
        query.Filter?.Root is FilterCondition { Value: IEnumerable<object?> values } ? values.OfType<Guid>() : [];

    private static Probe Endpoint(string query) => Endpoint(query, Records());

    private static Probe Endpoint(string query, Mock<IDataSetRecordProvider> records)
        => Factory.Create<Probe>(
            (DefaultHttpContext context) => context.Request.QueryString = new QueryString(query),
            DataSets().Object, records.Object, Categories().Object, Statuses().Object);

    private static async Task<List<string>> Listed(string query)
    {
        var page = await Endpoint(query).Page();
        page.HasSucceeded(out var pageValue).ShouldBeTrue(page.CurrentMessage);
        var names = new List<string>();
        await foreach (var item in pageValue!.Items.WithCancellation(TestContext.Current.CancellationToken))
        {
            names.Add(item.Name);
        }

        return names;
    }

    [Fact]
    public async Task ASearchWithACategoryKeepsTheFoundDataSetsUnderItAndUnderTheCategoriesBelowIt()
    {
        var names = await Listed("?q=gas&category=finance");

        names.ShouldBe(["GasInFinance", "GasInLoans"]);
    }

    [Fact]
    public async Task ASearchWithACategoryLeavesOutADataSetUnderItThatWasNotFound()
    {
        var names = await Listed("?q=gas&category=finance");

        names.ShouldNotContain("OilInFinance");
        names.ShouldNotContain("GasInSports");
    }

    [Fact]
    public async Task ACategoryWithNoSearchKeepsEveryDataSetUnderIt()
    {
        var names = await Listed("?category=finance");

        names.ShouldBe(["GasInFinance", "GasInLoans", "OilInFinance"]);
    }

    [Fact]
    public async Task ASearchWithNoCategoryKeepsTheFoundDataSetsOfEveryCategory()
    {
        var names = await Listed("?q=gas");

        names.ShouldBe(["GasInFinance", "GasInLoans", "GasInSports"]);
    }

    [Fact]
    public async Task AnOrganizationIsAskedOfTheQueryThatSelectsTheList()
    {
        var records = Records();

        var page = await Endpoint($"?organizationId={Finance}", records).Page();

        page.IsSuccess.ShouldBeTrue(page.CurrentMessage);
        records.Verify(
            r => r.Get(
                It.Is<DomainQuery>(query => query.Filter!.Root is FilterCondition && ((FilterCondition)query.Filter.Root).PropertyName == "OrganizationId"), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task AnAppIsRefusedOnAHostWithoutAppsAndTheListIsNotAnsweredWhole()
        => (await Endpoint("?app=portal", Records()).Page()).IsFailure.ShouldBeTrue();

    private sealed class Probe : ListDataSetsEndpointBase
    {
        public Probe(IDataSetConfigurationProvider dataSets, IDataSetRecordProvider records, ICategoryConfigurationProvider categories, IDataSetStatuses statuses)
            : base(NullLogger<ListDataSetsEndpointBase>.Instance, dataSets, records, categories, statuses)
        {
        }

        public Task<Result<ConfigurationPage<IDataSetImplementationConfiguration>>> Page()
        {
            Search = ListSearch.Parse(HttpContext, NullLogger<Probe>.Instance).ShouldHaveSucceeded()!;
            Scope = ScopeQuery.Parse(HttpContext, NullLogger<ListDataSetsSearchWithCategoryTests>.Instance).ShouldHaveSucceeded();
            return LoadPage(new PaginatedListRequest { Skip = 0, Take = 25 }, CancellationToken.None);
        }
    }
}
