using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.DataTests.Clients.Models;
using Fdw.Services.DataTests.Configuration;
using Fdw.Services.DataTests.Logging;
using Fdw.Services.DataTests.Runs;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Shouldly;
using Xunit;

namespace Fdw.Services.DataTests.Endpoints.Tests.Bindings;

/// <summary>The steps of DataTestRoutes.feature (FDW-9927): each endpoint base, in process, over a stand-in of the service it calls.</summary>
[Binding]
internal sealed class DataTestRoutesSteps
{
    private readonly Mock<IDataTestRuns> _runs = new(MockBehavior.Strict);
    private readonly Mock<IDataTestSuiteConfigurationProvider> _suites = new(MockBehavior.Strict);
    private readonly Guid _runId = Guid.CreateVersion7();
    private bool _full;
    private int _status;
    private SaveDataTestSuiteResponse? _saved;
    private SubmitDataTestRunResponse? _submitted;
    private DataTestRunResponse? _read;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Given("saving a suite finds one step no keyword reads")]
    public void SavingFindsAStep()
        => _suites.Setup(s => s.SaveSuite(It.IsAny<IDataTestSuiteImplementationConfiguration>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<DataTestUndefinedStep>>.Succeeded(
                [new DataTestUndefinedStep("A step nobody reads", 3, "the orders are fine", "No keyword reads it")]));

    [Given("the host already runs as many data test runs as it allows")]
    public void TheHostIsFull()
    {
        _full = true;
        _runs.Setup(r => r.Submit("orders", "Api", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(DataTestRunsLog<DataTestRoutesSteps>.RunsFull(NullLogger<DataTestRoutesSteps>.Instance, "orders", 1)));
    }

    [Given("no run of that id is recorded")]
    public void NoRunIsRecorded()
        => _runs.Setup(r => r.Read(_runId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(DataTestRunsLog<DataTestRoutesSteps>.RunNotFound(NullLogger<DataTestRoutesSteps>.Instance, _runId)));

    [Given("a recorded run whose second step failed")]
    public void ARunWithAFailedStep()
        => _runs.Setup(r => r.Read(_runId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTestRunReport>.Succeeded(new DataTestRunReport(
                _runId, "orders", ExecutionStateTypes.Failed, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, null,
                [
                    new DataTestScenarioReport(0, "One is missing", ExecutionStateTypes.Failed, "Failed", "Quotes is not there",
                    DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddSeconds(3),
                    [
                        new DataTestStepReport(0, "first", "Passed", null, DateTimeOffset.UnixEpoch, TimeSpan.FromSeconds(1)),
                        new DataTestStepReport(1, "second", "Failed", "Quotes is not there", DateTimeOffset.UnixEpoch.AddSeconds(1), TimeSpan.FromSeconds(2)),
                        new DataTestStepReport(2, "third", "Skipped", null, null, null),
                    ]),
                ])));

    [When("the suite is saved over the route")]
    public async Task TheSuiteIsSaved()
    {
        var endpoint = Factory.Create<Save>(Services, _suites.Object);
        await endpoint.HandleAsync(new SaveDataTestSuiteRequest { Name = "orders", Owner = "dana", Language = "en", FeatureText = "Feature: x" }, Ct);
        _status = endpoint.HttpContext.Response.StatusCode;
        _saved = Succeeded ? endpoint.Response : null;
    }

    [When("a run is submitted over the route")]
    public async Task ARunIsSubmitted()
    {
        if (!_full)
            _runs.Setup(r => r.Submit("orders", "Api", It.IsAny<CancellationToken>())).ReturnsAsync(Result<Guid>.Succeeded(_runId));

        var endpoint = Factory.Create<Submitted>(Services, _runs.Object);
        await endpoint.HandleAsync(new SubmitDataTestRunRequest { Name = "orders" }, Ct);
        _status = endpoint.HttpContext.Response.StatusCode;
        _submitted = Succeeded ? endpoint.Response : null;
    }

    [When("the run is read over the route")]
    public async Task TheRunIsRead()
    {
        var endpoint = Factory.Create<Read>(Services, _runs.Object);
        await endpoint.HandleAsync(new GetDataTestRunRequest { Id = _runId }, Ct);
        _status = endpoint.HttpContext.Response.StatusCode;
        _read = Succeeded ? endpoint.Response : null;
    }

    [Then("the {word} {word} route requires {string}")]
    public void TheRouteRequires(string verb, string what, string permission)
    {
        var definition = $"{verb} {what}" switch
        {
            "save suite" => Factory.Create<Save>(_suites.Object).Definition,
            "submit run" => Factory.Create<Submitted>(_runs.Object).Definition,
            "read run" => Factory.Create<Read>(_runs.Object).Definition,
            "cancel run" => Factory.Create<Cancelled>(Mock.Of<IExecutionTracker>(), Mock.Of<IExecutionRunControl>(), Mock.Of<IUserNames>()).Definition,
            _ => throw new ArgumentOutOfRangeException(nameof(what), $"{verb} {what}", "No such route."),
        };
        definition.PreBuiltUserPolicies.ShouldNotBeNull().ShouldBe(new[] { permission });
    }

    [Then("the status is {int}")]
    public void TheStatusIs(int status) => _status.ShouldBe(status);

    [Then("the answer holds that step's scenario, line and reason")]
    public void TheAnswerHoldsTheStep()
    {
        var step = _saved.ShouldNotBeNull().UndefinedSteps.ShouldHaveSingleItem();
        step.Scenario.ShouldBe("A step nobody reads");
        step.Line.ShouldBe(3);
        step.Reason.ShouldBe("No keyword reads it");
    }

    [Then("the answer holds the run's id")]
    public void TheAnswerHoldsTheId() => _submitted.ShouldNotBeNull().RunId.ShouldBe(_runId);

    [Then("the answer's steps read {string}")]
    public void TheStepsRead(string outcomes)
        => string.Join(", ", _read.ShouldNotBeNull().Scenarios.ShouldHaveSingleItem().Steps.Select(step => step.Outcome)).ShouldBe(outcomes);

    [Then("the answer holds the times of the scenario and of each step that ran")]
    public void TheAnswerHoldsTheTimes()
    {
        var scenario = _read.ShouldNotBeNull().Scenarios.ShouldHaveSingleItem();
        scenario.StartedAt.ShouldBe(DateTimeOffset.UnixEpoch);
        scenario.CompletedAt.ShouldBe(DateTimeOffset.UnixEpoch.AddSeconds(3));
        scenario.Steps.Select(step => step.Duration).ShouldBe(new TimeSpan?[] { TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), null });
        scenario.Steps[2].StartedAt.ShouldBeNull();
    }

    private bool Succeeded => _status is >= 200 and < 300;

    private static void Services(DefaultHttpContext context)
        => context.RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider();

    private sealed class Save(IDataTestSuiteConfigurationProvider suites) : SaveDataTestSuiteEndpointBase(suites);

    private sealed class Submitted(IDataTestRuns runs) : SubmitDataTestRunEndpointBase(runs);

    private sealed class Read(IDataTestRuns runs) : GetDataTestRunEndpointBase(runs);

    private sealed class Cancelled(IExecutionTracker tracker, IExecutionRunControl control, IUserNames users)
        : CancelDataTestRunEndpointBase(NullLogger<CancelDataTestRunEndpointBase>.Instance, tracker, control, users);
}
