using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Pipelines.Endpoints;
using Fdw.Services.Settings;
using Fdw.Web.RestEndpoints.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Reqnroll;

namespace Fdw.Services.Pipelines.Tests.Scenarios;

/// <summary>The steps of PipelineTemplatesList.feature (FDW-8810, FDW-8847): the real list over a store the scenario states.</summary>
[Binding]
internal sealed class PipelineTemplatesListSteps(PipelineTemplatesListState state)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private TemplateListStore Store => state.Store.ShouldNotBeNull("the scenario states its store before it asks for the list");

    [Given("the paging settings give {int} pipelines at a time")]
    public void PagingGives(int batch) => state.Batch = batch;

    [Given("the paging settings state no size")]
    public void PagingStatesNone() => state.Batch = null;

    [Given("a store of {int} pipelines p1 onward, of which {string} are templates")]
    public void AStore(int count, string templates) => state.Store = new TemplateListStore(
        [.. Enumerable.Range(1, count).Select(n => new DomainConfiguration { Id = Guid.NewGuid(), Name = $"p{n}" })],
        [.. templates.Split(',', StringSplitOptions.TrimEntries).Select(n => $"p{n}")]);

    [Given("the record of {string} cannot be read")]
    public void RecordCannotBeRead(string name) => Store.Unreadable = name;

    [Given("the store cannot answer the batch at {int}")]
    public void BatchCannotBeAnswered(int skip) => Store.FailBatchAt = skip;

    [Given("the pipeline at place {int} has no name")]
    public void NoName(int place) => Store.Rows[place] = new DomainConfiguration { Id = Guid.NewGuid(), Name = "  " };

    [Given("the request asks for the tag {string}")]
    public void AsksForTag(string tag) => state.Tags = [tag];

    [When("the list is asked for {int} templates from {int}")]
    public Task Asked(int take, int skip) => Ask(take, skip);

    [When("the list is asked for {int} templates from {int} by the base list's own read")]
    public Task AskedByBase(int take, int skip)
    {
        Store.BaseReadsThePipelines = true;
        return Ask(take, skip);
    }

    [Then("the list succeeds")]
    public void Succeeds() => Answered().IsSuccess.ShouldBeTrue(Answered().CurrentMessage);

    [Then("the list fails")]
    public void Fails() => Answered().IsFailure.ShouldBeTrue("the list was answered although a read could not be made");

    [Then("the failure says {string}")]
    public void FailureSays(string message) => Answered().CurrentMessage.ShouldBe(message);

    [Then("the failure carries the code {string}")]
    public void FailureCarries(string code) => Answered().Messages[^1].Code.ShouldBe(code);

    [Then("the page from {int} lists {string}")]
    public async Task PageLists(int skip, string names) => string.Join(", ", await Names(Page(skip)).ConfigureAwait(false)).ShouldBe(names);

    [Then("the page from {int} says there is more")]
    public void PageSaysMore(int skip) => Page(skip).ShouldHaveSucceeded().HasMore.ShouldBeTrue();

    [Then("the page from {int} says there is no more")]
    public void PageSaysNoMore(int skip) => Page(skip).ShouldHaveSucceeded().HasMore.ShouldBeFalse();

    [Then("the page total is {int}")]
    public void PageTotal(int total) => Answered().ShouldHaveSucceeded().Total.ShouldBe(total);

    [Then("the store was read in batches of {int} starting at {string}")]
    public void ReadInBatches(int size, string starts) => Store.Batches.ShouldBe(
        [.. starts.Split(',', StringSplitOptions.TrimEntries).Select(start => (int.Parse(start, CultureInfo.InvariantCulture), size))]);

    [Then("nothing was read")]
    public void NothingWasRead()
    {
        Store.Batches.ShouldBeEmpty();
        Store.Records.ShouldBeEmpty();
    }

    [Then("no record was asked for a pipeline with no name")]
    public void NoRecordForNoName() => Store.Records.ShouldNotContain("  ");

    private async Task Ask(int take, int skip)
    {
        var list = Factory.Create<TemplateListEndpoint>(
            context => context.AddTestServices(services => services.AddSingleton<IEffectiveSettingsProvider>(new TemplateListPaging(state.Batch))),
            NullLogger<ListPipelineTemplatesEndpointBase>.Instance);
        list.Store = Store;
        state.Last = state.Pages[skip] = await list.Load(new PaginatedListRequest { Skip = skip, Take = take }, state.Tags, Cancel).ConfigureAwait(false);
    }

    private Result<ConfigurationPage<DomainConfiguration>> Answered() => state.Last.ShouldNotBeNull("the scenario asks for the list before it checks the answer");

    private Result<ConfigurationPage<DomainConfiguration>> Page(int skip) =>
        state.Pages.TryGetValue(skip, out var page) ? page : throw new InvalidOperationException($"The scenario did not ask for the page from {skip}.");

    private static async Task<List<string>> Names(Result<ConfigurationPage<DomainConfiguration>> page)
    {
        var names = new List<string>();
        await foreach (var item in page.ShouldHaveSucceeded().Items)
        {
            names.Add(item.Name);
        }

        return names;
    }
}
