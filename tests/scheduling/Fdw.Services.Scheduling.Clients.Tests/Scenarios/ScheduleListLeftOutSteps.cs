using System.Net;
using System.Net.Http;
using System.Text;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Scheduling.Clients.Abstractions;
using Microsoft.Extensions.Logging;
using Reqnroll;

namespace Fdw.Services.Scheduling.Clients.Tests.Scenarios;

/// <summary>The steps of ScheduleListLeftOut.feature (FDW-8360): the real client over a handler that answers the scenario's body.</summary>
[Binding]
internal sealed class ScheduleListLeftOutSteps
{
    private readonly ScheduleListLeftOutState _state;

    public ScheduleListLeftOutSteps(ScheduleListLeftOutState state) => _state = state;

    [Given("the host answers the schedules {string} and {string}, leaving out {string} with the code {string}")]
    public void TheHostAnswersLeavingOut(string first, string second, string leftOut, string code) => _state.Body =
        $$"""
        {"items":[{"name":"{{first}}"},{"name":"{{second}}"}],"skip":0,"take":25,"totalCount":2,"hasMore":false,
         "leftOut":[{"name":"{{leftOut}}","implementation":"Gone","code":"{{code}}","message":"No implementation is attached under 'Gone'"}]}
        """;

    [Given("the host answers the schedules {string} and {string} as a plain array")]
    public void TheHostAnswersAnArray(string first, string second) => _state.Body =
        $$"""
        [{"name":"{{first}}"},{"name":"{{second}}"}]
        """;

    [When("the client lists the schedules")]
    public async Task TheClientLists()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(_state.Body, Encoding.UTF8, "application/json") };
        using var handler = new MockHttpMessageHandler(response);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://test.example.com/") };

        _state.Listed = await new ScheduleHttpClient(http, Mock.Of<ILogger<ScheduleHttpClient>>()).List(TestContext.Current.CancellationToken);
    }

    [Then("the client lists {string}")]
    public void TheClientListsThese(string names)
    {
        var listed = Listed();
        string.Join(", ", listed.ShouldHaveSucceeded().ShouldNotBeNull().Select(schedule => schedule.Name)).ShouldBe(names);
    }

    [Then("the client states {string} left out with the code {string}")]
    public void TheClientStatesLeftOut(string name, string code)
    {
        var leftOut = Listed().Messages.OfType<LeftOutListMemberMessage>().ShouldHaveSingleItem();
        leftOut.Member.Name.ShouldBe(name);
        leftOut.Code.ShouldBe(code);
    }

    [Then("the client states nothing left out")]
    public void TheClientStatesNothing() => Listed().Messages.OfType<LeftOutListMemberMessage>().ShouldBeEmpty();

    private Result<IReadOnlyList<ScheduleInfoDto>> Listed()
    {
        var listed = _state.Listed.ShouldNotBeNull();
        listed.IsSuccess.ShouldBeTrue(listed.CurrentMessage);
        return listed;
    }
}
