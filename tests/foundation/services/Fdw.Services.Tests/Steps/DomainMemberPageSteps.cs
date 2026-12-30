using System;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Data;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Reqnroll;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Steps;

/// <summary>The steps of the composed page of a domain query.</summary>
[Binding]
internal sealed class DomainMemberPageSteps
{
    private const int FirstPage = 0;

    private readonly DomainMemberPageScenario _scenario;

    public DomainMemberPageSteps(DomainMemberPageScenario scenario)
    {
        _scenario = scenario;
    }

    [Given("a domain holding the members {string} described as {string}, {string} described as {string} and {string} with no description")]
    public void Holding(string first, string firstText, string second, string secondText, string third)
    {
        _scenario.Store.Hold(first, firstText);
        _scenario.Store.Hold(second, secondText);
        _scenario.Store.Hold(third, null);
    }

    [Given("the description of {string} is broken")]
    public void Broken(string name) => _scenario.Store.BreakDescription(name);

    [Given("{string} is deleted after the page's rows are read")]
    public void Deleted(string name) => _scenario.Store.DeleteAfterRowsAreRead(name);

    [Given("{string} has no implementation row")]
    public void WithoutImplementation(string name) => _scenario.Store.LoseImplementation(name);

    [When("a page of {int} is read with the total")]
    public Task ReadWithTotal(int take) => Read(new DomainQuery(null, null, FirstPage, take, true, null), ConfigurationReadOptions.Whole);

    [When("a page of {int} is read with the total, searching for {string}")]
    public Task Search(int take, string text)
        => Read(new DomainQuery(null, null, FirstPage, take, true, new DomainSearch(text, FilterOperators.ByName("Contains"))), ConfigurationReadOptions.Whole);

    [When("a page of {int} is read by a query")]
    public Task ReadByQuery(int take) => Read(new DomainQuery(null, null, FirstPage, take, false, null), ConfigurationReadOptions.Whole);

    [When("a page of {int} is read leaving out the descriptions")]
    public Task ReadWithoutDescriptions(int take)
        => Read(new DomainQuery(null, null, FirstPage, take, false, null), ConfigurationReadOptions.WithoutFilledMembers);

    [When("a page of {int} is read by skip and take")]
    public async Task ReadBySkipAndTake(int take)
        => await HandOut(await _scenario.Store.Provider.Get(FirstPage, take, ConfigurationLevels.RecordOnly, TestContext.Current.CancellationToken));

    [Then("the page holds {string}")]
    public void Holds(string names)
    {
        Succeeded();
        string.Join(", ", _scenario.Members.Select(member => member.Name)).ShouldBe(names);
    }

    [Then("{string} shows the description {string}")]
    public void Shows(string name, string text) => Member(name).Description.ShouldBe(text);

    [Then("{string} shows no description")]
    public void ShowsNone(string name) => Member(name).Description.ShouldBeNull();

    [Then("another page follows")]
    public void MoreFollow() => Succeeded().HasMore.ShouldBeTrue();

    [Then("no other page follows")]
    public void NoMore() => Succeeded().HasMore.ShouldBeFalse();

    [Then("the total is {int}")]
    public void Total(int total) => Succeeded().Total.ShouldBe(total);

    [Then("the page is refused for the broken description of {string}")]
    public void RefusedAsBroken(string name) => Refusal().CurrentMessage.ShouldBe($"broken parts of {name}");

    [Then("the page is refused because {string} has no implementation row")]
    public void RefusedWithoutImplementation(string name)
    {
        var refused = Refusal();
        refused.Messages[^1].Code.ShouldBe("SERVICES-91006");
        refused.CurrentMessage.ShouldNotBeNull().ShouldContain(name);
    }

    private async Task Read(DomainQuery query, ConfigurationReadOptions options)
        => await HandOut(await _scenario.Store.Provider.Get(query, ConfigurationLevels.RecordOnly, options, TestContext.Current.CancellationToken));

    private async Task HandOut(Result<ConfigurationPage<IPagedMemberConfiguration>> page)
    {
        _scenario.Page = page;
        if (page.IsFailure || !page.HasSucceeded(out var read) || read is null)
            return;

        await foreach (var member in read.Items.WithCancellation(TestContext.Current.CancellationToken))
            _scenario.Members.Add(member);
    }

    private ConfigurationPage<IPagedMemberConfiguration> Succeeded()
    {
        var page = _scenario.Page ?? throw new InvalidOperationException("No page was read.");
        page.HasSucceeded(out var pageValue).ShouldBeTrue(page.CurrentMessage);
        var read = pageValue.ShouldNotBeNull();
        read.Outcome.IsSuccess.ShouldBeTrue(read.Outcome.CurrentMessage);
        return read;
    }

    private Result Refusal()
    {
        var page = _scenario.Page ?? throw new InvalidOperationException("No page was read.");
        page.IsFailure.ShouldBeTrue("The page was expected to be refused.");
        return page.WithoutValue();
    }

    private IPagedMemberConfiguration Member(string name)
    {
        Succeeded();
        return _scenario.Members.Single(member => string.Equals(member.Name, name, StringComparison.Ordinal));
    }
}
