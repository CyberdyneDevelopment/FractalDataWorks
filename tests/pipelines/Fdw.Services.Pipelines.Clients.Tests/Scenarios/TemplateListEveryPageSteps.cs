using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Microsoft.Extensions.Logging;
using Reqnroll;

namespace Fdw.Services.Pipelines.Clients.Tests.Scenarios;

/// <summary>The steps of TemplateListEveryPage.feature (FDW-8831): the real client over a handler that answers each page the scenario states.</summary>
[Binding]
internal sealed class TemplateListEveryPageSteps(TemplateListEveryPageState state)
{
    private const string Route = "pipelines/templates";

    [Given("the host answers the templates {string} and {string}, and says another page follows")]
    public void FirstPageWithMore(string first, string second) => state.Answers[Route] = (200, Page([first, second], true, 0));

    [Given("the host answers the templates {string} and {string}, and says no page follows")]
    public void FirstPageWithoutMore(string first, string second) => state.Answers[Route] = (200, Page([first, second], false, 0));

    [Given("the host answers the templates {string} and {string} when asked from {int}, and says another page follows")]
    public void LaterPageWithMore(string first, string second, int skip) => state.Answers[From(skip)] = (200, Page([first, second], true, skip));

    [Given("the host answers the template {string} when asked from {int}, and says no page follows")]
    public void LaterPageWithoutMore(string name, int skip) => state.Answers[From(skip)] = (200, Page([name], false, skip));

    [Given("the host answers no template when asked from {int}, and says another page follows")]
    public void EmptyPageWithMore(int skip) => state.Answers[From(skip)] = (200, Page([], true, skip));

    [Given("the host answers {int} when asked from {int}")]
    public void LaterPageFails(int status, int skip) => state.Answers[From(skip)] = (status, string.Empty);

    [When("the client lists the templates")]
    public async Task TheClientLists()
    {
        using var handler = new MockHttpMessageHandler((request, _) =>
        {
            var asked = request.RequestUri!.PathAndQuery.TrimStart('/');
            state.Asked.Add(asked);
            var (status, body) = state.Answers[asked];
            return Task.FromResult(new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://test.example.com/") };

        state.Listed = await new PipelineHttpClient(http, Mock.Of<ILogger<PipelineHttpClient>>()).ListTemplates(TestContext.Current.CancellationToken);
    }

    [Then("the client lists {string}")]
    public void TheClientListsThese(string names)
    {
        var listed = state.Listed.ShouldNotBeNull();
        listed.HasSucceeded(out var items).ShouldBeTrue(listed.CurrentMessage);
        string.Join(", ", items.ShouldNotBeNull().Select(template => template.Name)).ShouldBe(names);
    }

    [Then("the host was asked for {string}, {string} and {string}")]
    public void TheHostWasAskedForThree(string first, string second, string third) => state.Asked.ShouldBe([first, second, third]);

    [Then("the host was asked for {string}")]
    public void TheHostWasAskedForOne(string request) => state.Asked.ShouldBe([request]);

    [Then("the client's list fails with the code {string}")]
    public void TheListFailsWithCode(string code)
    {
        var listed = state.Listed.ShouldNotBeNull();
        listed.IsFailure.ShouldBeTrue("the list was answered although a page could not be read");
        listed.Messages.Select(message => message.Code).ShouldContain(code);
    }

    [Then("the client's list fails")]
    public void TheListFails() => state.Listed.ShouldNotBeNull().IsFailure.ShouldBeTrue("the list was answered although a page could not be read");

    private static string From(int skip) => $"{Route}?skip={skip}";

    private static string Page(string[] names, bool hasMore, int skip) => JsonSerializer.Serialize(new
    {
        items = names.Select(name => new { id = Guid.NewGuid(), name, pipelineType = "Graph" }),
        skip,
        take = 2,
        hasMore,
    });
}
