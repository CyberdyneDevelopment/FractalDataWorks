using System;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Data;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Reqnroll;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Steps;

/// <summary>The steps of UnattachedRow.feature (FDW-8360).</summary>
[Binding]
internal sealed class UnattachedRowSteps
{
    private const int EveryRow = 1000;

    private readonly UnattachedRowScenario _scenario;

    public UnattachedRowSteps(UnattachedRowScenario scenario)
    {
        _scenario = scenario;
    }

    [Given("a domain that leaves out unattached members, holding {string}, {string} and {string}")]
    public void Tolerant(string first, string second, string third) => Hold(new MemberPageStore(leavesOutUnattached: true), first, second, third);

    [Given("a domain that refuses a list holding an unattached member, holding {string}, {string} and {string}")]
    public void Strict(string first, string second, string third) => Hold(new MemberPageStore(), first, second, third);

    [Given("{string} has an implementation nothing is attached under")]
    public void Unattached(string name) => Store().LeaveUnattached(name);

    [When("the members are read as a whole list")]
    public async Task WholeList()
    {
        var read = await Store().Provider.Get(ConfigurationLevels.RecordOnly, ConfigurationReadOptions.Whole, TestContext.Current.CancellationToken);
        _scenario.Answer = read.WithoutValue();
        if (read.HasSucceeded(out var readValue)) _scenario.Names.AddRange(readValue!.Select(member => member.Name));
    }

    [When("the members are read as a page")]
    public async Task Page()
    {
        var page = await Store().Provider.Get(
            new DomainQuery(null, null, 0, EveryRow, false, null), ConfigurationLevels.RecordOnly, ConfigurationReadOptions.Whole, TestContext.Current.CancellationToken);
        _scenario.Answer = page.WithoutValue();
        if (!page.HasSucceeded(out var pageValue) || pageValue is not { } read) return;

        await foreach (var member in read.Items.WithCancellation(TestContext.Current.CancellationToken))
            _scenario.Names.Add(member.Name);
    }

    [When("the members are read as every member")]
    public async Task Every()
    {
        var read = await Store().Provider.ReadEvery(
            new System.Collections.Generic.List<Guid>(), null, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.Whole, TestContext.Current.CancellationToken);
        _scenario.Answer = read.WithoutValue();
        if (read.HasSucceeded(out var readValue)) _scenario.Names.AddRange(readValue!.Select(member => member.Name));
    }

    [When("the members are read by skip and take")]
    public async Task SkipAndTake()
    {
        var page = await Store().Provider.Get(0, EveryRow, ConfigurationLevels.RecordOnly, TestContext.Current.CancellationToken);
        _scenario.Answer = page.WithoutValue();
        if (!page.HasSucceeded(out var pageValue) || pageValue is not { } read) return;

        await foreach (var member in read.Items.WithCancellation(TestContext.Current.CancellationToken))
            _scenario.Names.Add(member.Name);

        // A page by skip and take composes its members as they are read, so a refusal of the page is on its outcome.
        if (read.Outcome.IsFailure) _scenario.Answer = read.Outcome;
    }

    [When("the members are read by their ids")]
    public async Task ByIds()
    {
        var read = await Store().Provider.Get(Store().Ids, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.Whole, TestContext.Current.CancellationToken);
        _scenario.Answer = read.WithoutValue();
        if (read.HasSucceeded(out var readValue)) _scenario.Names.AddRange(readValue!.Select(member => member.Name).OrderBy(name => name, StringComparer.Ordinal));
    }

    [When("the members are read as a find")]
    public async Task Found()
    {
        var read = await Store().Provider.Find<IPagedMemberConfiguration>(_ => true, TestContext.Current.CancellationToken);
        _scenario.Answer = read.WithoutValue();
        if (read.HasSucceeded(out var readValue)) _scenario.Names.AddRange(readValue!.Select(member => member.Name));
    }

    [When("{string} is read by its name")]
    public async Task ByName(string name) => _scenario.Answer = (await Store().Provider.Get(name, TestContext.Current.CancellationToken)).WithoutValue();

    [Then("the read holds {string}")]
    public void Holds(string names)
    {
        var answer = _scenario.Answer.ShouldNotBeNull();
        answer.IsSuccess.ShouldBeTrue(answer.CurrentMessage);
        string.Join(", ", _scenario.Names).ShouldBe(names);
    }

    [Then("the read reports the refusal of {string} with the code {string}")]
    public void Reports(string name, string code)
    {
        var leftOut = _scenario.Answer.ShouldNotBeNull().Messages.Single().ShouldBeOfType<LeftOutListMemberMessage>();
        leftOut.Code.ShouldBe(code);
        leftOut.Member.Name.ShouldBe(name);
        leftOut.Member.Implementation.ShouldNotBeEmpty();
    }

    [Then("the read reports no refusal")]
    public void ReportsNone() => _scenario.Answer.ShouldNotBeNull().Messages.ShouldBeEmpty();

    [Then("the read is refused with the code {string}")]
    public void Refused(string code)
    {
        var answer = _scenario.Answer.ShouldNotBeNull();
        answer.IsFailure.ShouldBeTrue("The read was expected to be refused.");
        answer.FailureReason().Code.ShouldBe(code);
    }

    private void Hold(MemberPageStore store, string first, string second, string third)
    {
        _scenario.Store = store;
        store.Hold(first, null);
        store.Hold(second, null);
        store.Hold(third, null);
    }

    private MemberPageStore Store() => _scenario.Store ?? throw new InvalidOperationException("No domain was set up.");
}
