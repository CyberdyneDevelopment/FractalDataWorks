using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Web.RestEndpoints.Pagination;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Web.RestEndpoints.Tests.Pagination;

/// <summary>FDW-10001: a list reads the organization and the app it is asked for from <c>?organizationId=</c> and <c>?app=</c>, and the workspace from <c>?workspace=</c> (FDW-10412), and adds each to its own query.</summary>
[Trait("Priority", "P0")]
[Trait("Category", "Api")]
public sealed class ScopeQueryTests
{
    private static readonly Guid Finance = Guid.Parse("00000000-0000-0000-0000-0000000000c1");
    private static readonly FilterCondition InPortal = new() { PropertyName = "InPortal", Operator = FilterOperators.ByName("Equal"), Value = true };

    private static Result<ScopeQuery> Parse(string query)
    {
        var context = new DefaultHttpContext();
        context.Request.QueryString = new QueryString(query);
        return ScopeQuery.Parse(context, NullLogger<ScopeQueryTests>.Instance);
    }

    // A host without the apps package: nothing answers for the links.
    private static ServiceProvider Services() => new ServiceCollection().BuildServiceProvider();

    private static ServiceProvider Services(Result<IFilterNode> inApp)
    {
        var links = new Mock<IConfigurationAppLinks>(MockBehavior.Strict);
        links.Setup(l => l.InApp("DataSet", "portal", It.IsAny<CancellationToken>())).ReturnsAsync(inApp);
        return new ServiceCollection().AddSingleton(links.Object).BuildServiceProvider();
    }

    [Theory]
    [InlineData("")]
    [InlineData("?organizationId=&app=%20&workspace=%20")]
    public void ARequestThatStatesNoneAsksForNothing(string query)
    {
        var scope = Parse(query);

        scope.IsSuccess.ShouldBeTrue(scope.CurrentMessage);
        scope.ShouldHaveSucceeded().Applies.ShouldBeFalse();
    }

    [Fact]
    public void EachIsRead()
    {
        var scope = Parse($"?organizationId={Finance}&app=portal&workspace=Quakes").ShouldHaveSucceeded();

        scope.OrganizationId.ShouldBe(Finance);
        scope.App.ShouldBe("portal");
        scope.Workspace.ShouldBe("Quakes");
        scope.Applies.ShouldBeTrue();
    }

    [Fact]
    public void AnOrganizationThatIsNotAGuidIsRefused() => Parse("?organizationId=finance").IsFailure.ShouldBeTrue();

    [Fact]
    public async Task AListThatIsAskedForNeitherKeepsItsOwnFilter()
    {
        using var services = Services();
        var own = new FilterExpression { Root = InPortal };

        var kept = await ScopeQuery.None.Narrow(own, "DataSet", services, TestContext.Current.CancellationToken);

        kept.IsSuccess.ShouldBeTrue(kept.CurrentMessage);
        kept.ShouldHaveSucceeded().ShouldBeSameAs(own);
    }

    [Fact]
    public async Task AnOrganizationIsAConditionOnTheMembersOwnColumn()
    {
        using var services = Services();

        var kept = await new ScopeQuery(Finance, null, null).Narrow(null, "DataSet", services, TestContext.Current.CancellationToken);

        var condition = kept.ShouldHaveSucceeded().ShouldNotBeNull().Root.ShouldBeOfType<FilterCondition>();
        condition.PropertyName.ShouldBe("OrganizationId");
        condition.Value.ShouldBe(Finance);
    }

    [Fact]
    public async Task AnAppIsAskedForBesideTheOrganization()
    {
        using var services = Services(Result<IFilterNode>.Succeeded(InPortal));

        var kept = await new ScopeQuery(Finance, "portal", null).Narrow(null, "DataSet", services, TestContext.Current.CancellationToken);

        var both = kept.ShouldHaveSucceeded().ShouldNotBeNull().Root.ShouldBeOfType<FilterGroup>();
        both.Operator.ShouldBe(LogicalOperator.And);
        both.Nodes.Count.ShouldBe(2);
        both.Nodes[1].ShouldBeSameAs(InPortal);
    }

    [Fact]
    public async Task AnAppThatIsNotThereIsRefusedAndNeverAnsweredWithTheWholeList()
    {
        using var services = Services(Failure.From(new GenericMessage("no such app")));

        var kept = await new ScopeQuery(null, "portal", null).Narrow(null, "DataSet", services, TestContext.Current.CancellationToken);

        kept.IsFailure.ShouldBeTrue();
        kept.CurrentMessage.ShouldBe("no such app");
    }

    [Fact]
    public async Task AHostWithoutAppsRefusesARequestForOne()
    {
        using var services = Services();

        (await new ScopeQuery(null, "portal", null).Narrow(null, "DataSet", services, TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
    }

    private static ServiceProvider Placing(Result<IFilterNode> inWorkspace, params string[] kinds)
    {
        var placement = new Mock<IConfigurationPlacement>(MockBehavior.Strict);
        placement.Setup(p => p.InWorkspace(It.Is<IReadOnlyList<string>>(asked => asked.SequenceEqual(kinds)), "Quakes", It.IsAny<CancellationToken>())).ReturnsAsync(inWorkspace);
        return new ServiceCollection().AddSingleton(placement.Object).BuildServiceProvider();
    }

    [Fact]
    public async Task AWorkspaceIsAskedForBesideTheOrganizationUnderTheKindOfTheList()
    {
        using var services = Placing(Result<IFilterNode>.Succeeded(InPortal), "Pipeline");

        var kept = await new ScopeQuery(Finance, null, "Quakes").Narrow(null, "Pipeline", services, TestContext.Current.CancellationToken);

        var both = kept.ShouldHaveSucceeded().ShouldNotBeNull().Root.ShouldBeOfType<FilterGroup>();
        both.Operator.ShouldBe(LogicalOperator.And);
        both.Nodes[1].ShouldBeSameAs(InPortal);
    }

    [Fact]
    public async Task AListWhoseMembersAreLinkedAsSeveralKindsAsksForAllOfThem()
    {
        using var services = Placing(Result<IFilterNode>.Succeeded(InPortal), "DataSet", "DataView");

        var kept = await new ScopeQuery(null, null, "Quakes").Narrow(null, "DataSet", ["DataSet", "DataView"], services, TestContext.Current.CancellationToken);

        kept.ShouldHaveSucceeded().ShouldNotBeNull().Root.ShouldBeSameAs(InPortal);
    }

    [Fact]
    public async Task AWorkspaceTheCallerMayNotViewIsRefusedAndNeverAnsweredWithTheWholeList()
    {
        using var services = Placing(Failure.From(new GenericMessage("not visible")), "DataSet");

        var kept = await new ScopeQuery(null, null, "Quakes").Narrow(null, "DataSet", services, TestContext.Current.CancellationToken);

        kept.IsFailure.ShouldBeTrue();
        kept.CurrentMessage.ShouldBe("not visible");
    }

    [Fact]
    public async Task AHostWithoutWorkspacesRefusesARequestForOne()
    {
        using var services = Services();

        (await new ScopeQuery(null, null, "Quakes").Narrow(null, "DataSet", services, TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
    }
}
