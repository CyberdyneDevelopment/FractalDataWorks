using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Fdw.Operations.Clients.Models;
using Microsoft.Extensions.Logging;
using Reqnroll;

namespace Fdw.Operations.Clients.Tests.Scenarios;

/// <summary>The steps of AuditPageRead.feature (FDW-8961): the real audit client over a handler that answers the scenario's page.</summary>
[Binding]
internal sealed class AuditPageReadSteps(AuditPageReadState state)
{
    [Given("the host answers the audit records {string} and {string}, and says another page follows")]
    public void TheHostAnswers(string first, string second) => state.Body = JsonSerializer.Serialize(new
    {
        items = new[] { first, second }.Select(user => new { id = Guid.NewGuid(), userName = user }),
        skip = 10,
        take = 2,
        hasMore = true,
    });

    [Given("the host answers the executions {string} and {string}, and says another page follows")]
    public void TheHostAnswersExecutions(string first, string second) => state.Body = JsonSerializer.Serialize(new
    {
        items = new[] { first, second }.Select(name => new { id = Guid.NewGuid(), itemType = "Pipeline", name, state = "Completed" }),
        skip = 20,
        take = 2,
        hasMore = true,
    });

    [When("the executions from {int}, taking {int}, are read")]
    public async Task TheExecutionsAreRead(int skip, int take)
    {
        using var handler = new MockHttpMessageHandler((request, _) =>
        {
            state.Asked.Add(request.RequestUri!.PathAndQuery.TrimStart('/'));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(state.Body, Encoding.UTF8, "application/json") });
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://test.example.com/") };

        state.ListedExecutions = await new ExecutionApiClient(http, Mock.Of<ILogger<ExecutionApiClient>>()).List(skip: skip, take: take, ct: TestContext.Current.CancellationToken);
    }

    [Then("the executions listed are {string}")]
    public void TheExecutionsListed(string names)
    {
        var listed = state.ListedExecutions.ShouldNotBeNull();
        listed.HasSucceeded(out var items).ShouldBeTrue(listed.CurrentMessage);
        string.Join(", ", items.ShouldNotBeNull().Select(execution => execution.Name)).ShouldBe(names);
    }

    [When("the audit records from {int}, taking {int}, are read")]
    public async Task TheRecordsAreRead(int skip, int take)
    {
        using var handler = new MockHttpMessageHandler((request, _) =>
        {
            state.Asked.Add(request.RequestUri!.PathAndQuery.TrimStart('/'));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(state.Body, Encoding.UTF8, "application/json") });
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://test.example.com/") };

        state.Listed = await new AuditApiClient(http, Mock.Of<ILogger<AuditApiClient>>())
            .GetAuditRecords(new AuditFilterRequest { Skip = skip, Take = take }, TestContext.Current.CancellationToken);
    }

    [Then("the audit records listed are {string}")]
    public void TheRecordsListed(string users)
    {
        var listed = state.Listed.ShouldNotBeNull();
        listed.HasSucceeded(out var items).ShouldBeTrue(listed.CurrentMessage);
        string.Join(", ", items.ShouldNotBeNull().Select(record => record.UserName)).ShouldBe(users);
    }

    [Then("the host was asked once for {string}")]
    public void TheHostWasAskedOnce(string request) => state.Asked.ShouldBe([request]);
}
