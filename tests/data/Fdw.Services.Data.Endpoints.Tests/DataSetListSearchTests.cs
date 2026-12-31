using System;
using System.Linq;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Web.RestEndpoints.Pagination;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Endpoints.Tests;

/// <summary>
/// FDW-6119: <c>GET /datasets?q=</c> is one query on the data set domain, whose search is the text and the way <c>?match=</c> says it matches; the domain looks
/// for it in the data sets' names and descriptions (FDW-8143). The list narrows the same query to the kinds and tags asked for, and the category narrows what it
/// selects (FDW-8332, DataSetListSelectionTests).
/// </summary>
[Trait("Priority", "P1")]
[Trait("Category", "DataIntegrity")]
public sealed class DataSetListSearchTests
{
    private static ListSearch Search(string query)
    {
        // An id search reads the most identifiers one call may state from the host's gateway provider (FDW-7106), so the request carries one.
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.SetupGet(g => g.KeyChunkSize).Returns(1000);
        var context = new DefaultHttpContext { RequestServices = new ServiceCollection().AddSingleton(gateways.Object).BuildServiceProvider() };
        context.Request.QueryString = new QueryString(query);
        return ListSearch.Parse(context, NullLogger<DataSetListSearchTests>.Instance).ShouldHaveSucceeded()!;
    }

    [Fact]
    public void ARequestWithNoSearchAndNoIdsAsksForNothingAndItsQuerySelectsEveryDataSet()
    {
        var search = Search(string.Empty);

        DataSetListSearch.Asks(search).ShouldBeFalse();
        var query = DataSetListSearch.Query(search);
        query.Filter.ShouldBeNull();
        query.Search.ShouldBeNull();
    }

    [Theory]
    [InlineData("?q=gas")]
    [InlineData("?id=00000000-0000-0000-0000-0000000000a1")]
    public void ASearchOrAnIdIsAskedFor(string request)
    {
        DataSetListSearch.Asks(Search(request)).ShouldBeTrue();
    }

    [Theory]
    [InlineData("?q=gas", "Contains")]
    [InlineData("?q=gas&match=startsWith", "StartsWith")]
    [InlineData("?q=gas&match=exact", "Equal")]
    public void TheTextAndItsMatchAreTheQuerysSearch(string request, string operatorName)
    {
        var query = DataSetListSearch.Query(Search(request));

        query.Filter.ShouldBeNull();
        query.Search!.Text.ShouldBe("gas");
        query.Search.Match.Name.ShouldBe(operatorName);
    }

    [Fact]
    public void TheQueryReadsEveryMatchInNameOrderWithNoTotal()
    {
        var query = DataSetListSearch.Query(Search("?q=gas"));

        query.Skip.ShouldBe(0);
        query.Take.ShouldBe(int.MaxValue - 1);
        query.IncludeTotal.ShouldBeFalse();
        query.Ordering!.OrderedFields.Single().PropertyName.ShouldBe("Name");
    }

    [Fact]
    public void AnIdSearchIsAConditionOnTheIdOfTheRecord()
    {
        var id = Guid.NewGuid();

        var query = DataSetListSearch.Query(Search($"?id={id:D}"));

        var condition = query.Filter!.Root.ShouldBeOfType<FilterCondition>();
        condition.PropertyName.ShouldBe("Id");
    }
}
