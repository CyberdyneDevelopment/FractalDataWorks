using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Reqnroll;

namespace Fdw.Services.Scheduling.Clients.Tests.Scenarios;

/// <summary>The steps of ClientListEveryPage.feature (FDW-8961): the real schedule client over a handler that answers each page the scenario states.</summary>
[Binding]
internal sealed class ClientListEveryPageSteps(ClientListEveryPageState state)
{
    private const string Route = "schedules";

    [Given("the scheduler answers the schedules {string} and {string}, and says another page follows")]
    public void FirstPage(string first, string second) => state.Answers[Route] = Page([first, second], true, 0);

    [Given("the scheduler answers the schedules {string} and {string} when asked from {int}, and says another page follows")]
    public void MiddlePage(string first, string second, int skip) => state.Answers[$"{Route}?skip={skip}"] = Page([first, second], true, skip);

    [Given("the scheduler answers the schedule {string} when asked from {int}, and says no page follows")]
    public void LastPage(string name, int skip) => state.Answers[$"{Route}?skip={skip}"] = Page([name], false, skip);

    [Given("the scheduler answers the first page again when asked from {int}")]
    public void FirstPageAgain(int skip) => state.Answers[$"{Route}?skip={skip}"] = state.Answers[Route];

    [When("the schedule client lists every schedule")]
    public async Task TheClientLists()
    {
        using var handler = new MockHttpMessageHandler((request, _) =>
        {
            var asked = request.RequestUri!.PathAndQuery.TrimStart('/');
            state.Asked.Add(asked);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(state.Answers[asked], Encoding.UTF8, "application/json") });
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://test.example.com/") };

        state.Listed = await new ScheduleHttpClient(http, Mock.Of<ILogger<ScheduleHttpClient>>()).List(TestContext.Current.CancellationToken);
    }

    [Then("the schedule list holds {string}")]
    public void TheListHolds(string names)
    {
        var listed = state.Listed.ShouldNotBeNull();
        listed.HasSucceeded(out var items).ShouldBeTrue(listed.CurrentMessage);
        string.Join(", ", items.ShouldNotBeNull().Select(schedule => schedule.Name)).ShouldBe(names);
    }

    [Then("the schedule list is refused")]
    public void TheListIsRefused() => state.Listed.ShouldNotBeNull().IsSuccess.ShouldBeFalse();

    [Then("the scheduler was asked for {string} and {string}")]
    public void TheSchedulerWasAskedTwice(string first, string second) => state.Asked.ShouldBe([first, second]);

    [Then("the scheduler was asked for {string}, {string} and {string}")]
    public void TheSchedulerWasAsked(string first, string second, string third) => state.Asked.ShouldBe([first, second, third]);

    private static string Page(string[] names, bool hasMore, int skip) => JsonSerializer.Serialize(new
    {
        items = names.Select(name => new { id = Guid.NewGuid(), name }),
        skip,
        take = 2,
        hasMore,
    });
}
