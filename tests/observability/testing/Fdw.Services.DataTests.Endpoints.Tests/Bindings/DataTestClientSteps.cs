using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Results;
using Fdw.Services.DataTests.Clients;
using Fdw.Services.DataTests.Clients.Models;
using Fdw.Services.DataTests.Runs;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Shouldly;
using Xunit;

namespace Fdw.Services.DataTests.Endpoints.Tests.Bindings;

/// <summary>The steps of DataTestClient.feature (FDW-9927): the client over a handler that records each request and answers in the host's place.</summary>
[Binding]
internal sealed class DataTestClientSteps : IDisposable
{
    private readonly Guid _runId = Guid.CreateVersion7();
    private readonly Host _host = new();
    private readonly HttpClient _http;
    private readonly DataTestApiClient _client;
    private Result? _result;
    private DataTestRunResponse? _read;

    public DataTestClientSteps()
    {
        _http = new HttpClient(_host) { BaseAddress = new Uri("http://host.invalid/") };
        _client = new DataTestApiClient(_http, NullLogger<DataTestApiClient>.Instance);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _http.Dispose();
        _host.Dispose();
    }

    [Given("the host answers a run whose second step failed")]
    public void TheHostAnswersARun()
        => _host.Body = new DataTestRunResponse
        {
            RunId = _runId,
            SuiteName = "orders",
            State = "Failed",
            Scenarios =
            [
                new DataTestScenarioResponse
                {
                    Name = "One is missing",
                    Steps =
                    [
                        new DataTestStepResponse { Ordinal = 0, Outcome = "Passed" },
                        new DataTestStepResponse { Ordinal = 1, Outcome = "Failed" },
                        new DataTestStepResponse { Ordinal = 2, Outcome = "Skipped" },
                    ],
                },
            ],
        };

    [Given("the host refuses the call with status {int}")]
    public void TheHostRefuses(int status) => _host.Status = (HttpStatusCode)status;

    [When("the client is asked to save a suite")]
    public async Task ASuiteIsSaved()
        => _result = (await _client.SaveSuite(new SaveDataTestSuiteRequest { Name = "orders", Owner = "dana", Language = "en", FeatureText = "Feature: x" }, Ct)).WithoutValue();

    [When("the client is asked to submit a run")]
    public async Task ARunIsSubmitted() => _result = (await _client.SubmitRun("orders", Ct)).WithoutValue();

    [When("the client is asked to read a run")]
    public async Task ARunIsRead()
    {
        var read = await _client.GetRun(_runId, Ct);
        _result = read.WithoutValue();
        _read = read.HasSucceeded(out var readValue) ? readValue : null;
    }

    [When("the client is asked to cancel a run")]
    public async Task ARunIsCancelled() => _result = await _client.CancelRun(_runId, Ct);

    [Then("it sends the verb and path of the {word} {word} route")]
    public void TheRequestIsTheRoutes(string verb, string what)
    {
        var definition = $"{verb} {what}" switch
        {
            "save suite" => Factory.Create<Save>(Mock.Of<IDataTestSuiteConfigurationProvider>()).Definition,
            "submit run" => Factory.Create<Submitted>(Mock.Of<IDataTestRuns>()).Definition,
            "read run" => Factory.Create<Read>(Mock.Of<IDataTestRuns>()).Definition,
            _ => throw new ArgumentOutOfRangeException(nameof(what), $"{verb} {what}", "No such route."),
        };

        var sent = _host.Sent.ShouldHaveSingleItem();
        definition.Verbs.ShouldNotBeNull().ShouldHaveSingleItem().ShouldBe(sent.Method);
        sent.Path.ShouldBe(definition.Routes.ShouldNotBeNull().ShouldHaveSingleItem()
            .Replace("{Name}", "orders", StringComparison.Ordinal)
            .Replace("{Id}", _runId.ToString("D"), StringComparison.Ordinal));
    }

    [Then("it posts to the run's cancel path")]
    public void TheCancelIsPosted()
        => _host.Sent.ShouldHaveSingleItem().ShouldBe(("POST", $"/data-tests/runs/{_runId:D}/cancel"));

    [Then("the client's steps read {string}")]
    public void TheStepsRead(string outcomes)
        => string.Join(", ", _read.ShouldNotBeNull().Scenarios.ShouldHaveSingleItem().Steps.Select(step => step.Outcome)).ShouldBe(outcomes);

    [Then("the client's result is a failure")]
    public void TheResultIsAFailure() => _result.ShouldNotBeNull().IsFailure.ShouldBeTrue();

    private sealed class Host : HttpMessageHandler
    {
        public List<(string Method, string Path)> Sent { get; } = [];

        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        public object Body { get; set; } = new object();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Sent.Add((request.Method.Method, request.RequestUri!.AbsolutePath));
            return Task.FromResult(new HttpResponseMessage(Status) { Content = JsonContent.Create(Body, Body.GetType()), RequestMessage = request });
        }
    }

    private sealed class Save(IDataTestSuiteConfigurationProvider suites) : SaveDataTestSuiteEndpointBase(suites);

    private sealed class Submitted(IDataTestRuns runs) : SubmitDataTestRunEndpointBase(runs);

    private sealed class Read(IDataTestRuns runs) : GetDataTestRunEndpointBase(runs);
}
