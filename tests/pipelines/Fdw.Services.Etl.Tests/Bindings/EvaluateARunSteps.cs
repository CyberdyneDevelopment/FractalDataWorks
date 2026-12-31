using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Evaluations;
using Fdw.Services.Etl.Evaluations.ComponentIo;
using Fdw.Services.Etl.Flow;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Etl.Tests.Flow;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Xunit;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The steps of EvaluateARun.feature (FDW-7477, FDW-9496): a flow or one component run under the evaluations of a component's run as <see cref="ScriptedEvaluator"/> answers,
/// and what the findings and the run answer.
/// </summary>
[Binding]
internal sealed class EvaluateARunSteps(EvaluateARunScenario scenario)
{
    // Why this message stands for what a component called: it is a coded failure of FDW's own, as a connection's refusal is.
    private static Result CodedFailure() => Failure.From(RunEvaluationLog<EvaluateARunSteps>.ReportFailed(NullLogger<EvaluateARunSteps>.Instance, "the callee", "it refused"));

    private static string CodeOf(Result? failure) => Assert.IsType<FailureMessage>(Assert.IsAssignableFrom<Result>(failure).FirstFailureMessage()).Code;

    [Given("a flow that loads {int} rows from {string} into {string}")]
    public void GivenAFlow(int rows, string source, string sink)
    {
        scenario.Rows = rows;
        scenario.Source = source;
        scenario.Sink = sink;
        scenario.Ids[source] = Guid.Parse("66666666-6666-4666-8666-666666666662");
        scenario.Ids[sink] = Guid.Parse("66666666-6666-4666-8666-666666666663");
    }

    [Given("the component {string} has an evaluation that is not met")]
    public void GivenAnUnmetEvaluation(string component) => scenario.Evaluator.Unmet = "load/" + component;

    [Given("the component {string} has an evaluation that cannot judge its run, saying {string}")]
    public void GivenAnEvaluationThatCannotJudge(string component, string detail) => scenario.Evaluator.Unjudged = ("load/" + component, detail);

    [Given("what {string} calls answers a coded failure")]
    public void GivenACodedFailure(string component) => scenario.CalledAnswers = CodedFailure();

    [Given("the component {string} has an evaluation on that result code")]
    public void GivenAnEvaluationOnTheCode(string component) =>
        scenario.Evaluator.UnmetOnCode = ("load/" + component, CodeOf(scenario.CalledAnswers));

    [Given("the evaluations cannot be read")]
    public void GivenUnreadableEvaluations() => scenario.Evaluator.Unreadable = true;

    [Given("evaluations that never answer, with {int} milliseconds to answer in")]
    public void GivenEvaluationsThatNeverAnswer(int milliseconds)
    {
        scenario.Evaluator.NeverAnswers = true;
        scenario.DrainLimit = TimeSpan.FromMilliseconds(milliseconds);
    }

    [Given("evaluations that stop only when cancelled, with {int} milliseconds to answer in")]
    public void GivenEvaluationsThatStopWhenCancelled(int milliseconds)
    {
        GivenEvaluationsThatNeverAnswer(milliseconds);
        scenario.Evaluator.StopsWhenCancelled = true;
    }

    [When("the flow is run and its evaluations are collected")]
    public async Task WhenTheFlowIsRun()
    {
        var sink = new FlowDestination(scenario.Sink, (_, _) => Task.FromResult(scenario.CalledAnswers is { } failed ? failed : Result.Succeeded()));
        var graph = FlowTestKit.Graph(
            [FlowTestKit.Source(scenario.Source, scenario.Rows), sink],
            [FlowTestKit.Link(scenario.Source, scenario.Sink)]);
        var executor = new RunEvaluationFlowExecutor(
            new FlowExecutor(), "load", scenario.TenantId, Guid.Parse("66666666-6666-4666-8666-666666666664"), new Dictionary<string, Guid>(scenario.Ids, StringComparer.OrdinalIgnoreCase),
            scenario.Evaluator, scenario.DrainLimit, TimeProvider.System, NullLogger<GraphPipeline>.Instance, scenario.Findings);

        var outcome = await executor.Execute(graph, FlowTestKit.Options(), TestContext.Current.CancellationToken);

        scenario.Run = outcome.Result;
    }

    [Then("the run succeeds")]
    public void ThenTheRunSucceeds() => Assert.True(Assert.IsAssignableFrom<Result>(scenario.Run).IsSuccess, scenario.Run?.CurrentMessage);

    [Then("the run fails")]
    public void ThenTheRunFails() => Assert.True(Assert.IsAssignableFrom<Result>(scenario.Run).IsFailure);

    [Then("the answer has the unmet rule of {string}")]
    public void ThenTheAnswerHasTheUnmetRule(string subject)
    {
        Assert.Contains(subject, scenario.Evaluator.Reported.Keys);
        Assert.Equal("watch", Assert.Single(scenario.Findings.Snapshot().Fired).EvaluationName);
    }

    [Then("the answer has no unmet rule")]
    public void ThenNothingIsUnmet() => Assert.Empty(scenario.Findings.Snapshot().Fired);

    [Then("no figures are left unjudged")]
    public void ThenNothingIsUnjudged() => Assert.Empty(scenario.Findings.Snapshot().NotJudged);

    [Then("the figures of {string} and {string} are said to be unjudged")]
    public void ThenTheFiguresAreUnjudged(string first, string second) =>
        Assert.Equal(
            new[] { first, second }.OrderBy(name => name, StringComparer.Ordinal),
            scenario.Findings.Snapshot().NotJudged.Select(unjudged => unjudged.SubjectName).OrderBy(name => name, StringComparer.Ordinal));

    [Then("the answer says {string} was not judged by {string}, saying {string}")]
    public void ThenTheAnswerSaysNotJudgedBy(string subject, string evaluation, string detail)
    {
        var unjudged = Assert.Single(scenario.Findings.Snapshot().NotJudged);
        Assert.Equal(subject, unjudged.SubjectName);
        Assert.Equal(evaluation + ": " + detail, unjudged.Reason);
    }

    [Then("{string} reported that result code")]
    public void ThenTheSubjectReportedTheCode(string subject) =>
        Assert.Equal(CodeOf(scenario.CalledAnswers), scenario.Evaluator.Reported[subject][ComponentIoEvaluator.ResultCode]);

    [Then("{string} reported no result code")]
    public void ThenTheSubjectReportedNoCode(string subject) => Assert.False(scenario.Evaluator.Reported[subject].ContainsKey(ComponentIoEvaluator.ResultCode));

    [Given("a component that reads {int} rows, passes {int} on and rejects {int}")]
    public void GivenARejectingComponent(int read, int passed, int rejected)
    {
        Assert.Equal(read, passed + rejected);
        scenario.Rows = read;
        scenario.Component = new RejectingComponent(rejected);
    }

    [Given("a component whose call answers a coded failure")]
    public void GivenAFailingComponent()
    {
        var failure = CodedFailure();
        scenario.CalledAnswers = failure;
        scenario.Component = new ScriptedComponent("check", ["input"], ["output"], (_, _) => Task.FromResult(failure));
    }

    [When("the component is evaluated")]
    public async Task WhenTheComponentIsEvaluated()
    {
        var subject = new ComponentRunSubject(Guid.Parse("66666666-6666-4666-8666-666666666665"), "load/check", scenario.TenantId, null, DateTimeOffset.UnixEpoch);

        scenario.Judged = await Assert.IsAssignableFrom<IFlowComponent>(scenario.Component).Evaluate(
            new ListPorts(scenario.Rows), subject, scenario.Evaluator, NullLogger<EvaluateARunSteps>.Instance, TestContext.Current.CancellationToken);
        scenario.Evaluation = scenario.Judged?.ToResult();
    }

    // Why the switch has no default arm: the build fails on CS8509 unless the compiler sees, from this assembly, that every case is handled (FDW-7475).
    private static string CaseOf(Evaluated answer) => answer switch
    {
        Met => "met",
        Unmet => "not met",
        Failure => "failed",
        Cancelled => "cancelled",
    };

    [Then("the answer is that every rule is met")]
    public void ThenEveryRuleIsMet() => Assert.Equal("met", CaseOf(Assert.IsType<Evaluated>(scenario.Judged)));

    [Then("the answer is that the rule of {string} is not met")]
    public void ThenTheRuleIsNotMet(string evaluation)
    {
        var judged = Assert.IsType<Evaluated>(scenario.Judged);
        Assert.Equal("not met", CaseOf(judged));
        Assert.Equal(evaluation, judged is Unmet unmet ? Assert.Single(unmet.Fired).EvaluationName : string.Empty);
    }

    [Then("the answer is a failure")]
    public void ThenTheAnswerIsAFailure() => Assert.Equal("failed", CaseOf(Assert.IsType<Evaluated>(scenario.Judged)));

    [Then("the answer is a cancel")]
    public void ThenTheAnswerIsACancel() => Assert.Equal("cancelled", CaseOf(Assert.IsType<Evaluated>(scenario.Judged)));

    [Then("the findings say {string} was not judged")]
    public void ThenTheFindingsSayNotJudged(string subject) =>
        Assert.Equal(subject, Assert.IsType<Evaluated>(scenario.Judged) is Met met ? Assert.Single(met.NotJudged).SubjectName : string.Empty);

    [Then("the failure lists the unmet rule")]
    public void ThenTheFailureListsTheRule() =>
        Assert.Equal("watch", Assert.Single(Assert.IsType<EvaluationFindings>(EvaluatedFailures.FindingsOf(Assert.IsAssignableFrom<Result>(scenario.Evaluation))).Fired).EvaluationName);

    [Then("the failure lists no unmet rule")]
    public void ThenTheFailureListsNoRule() =>
        Assert.Empty(Assert.IsType<EvaluationFindings>(EvaluatedFailures.FindingsOf(Assert.IsAssignableFrom<Result>(scenario.Evaluation))).Fired);

    [Then("the evaluation succeeds")]
    public void ThenTheEvaluationSucceeds() => Assert.True(Assert.IsAssignableFrom<Result>(scenario.Evaluation).IsSuccess, scenario.Evaluation?.CurrentMessage);

    [Then("the evaluation fails with that code")]
    public void ThenTheEvaluationFailsWithThatCode() => Assert.Equal(CodeOf(scenario.CalledAnswers), CodeOf(scenario.Evaluation));

    [Then("the component reported {int} rows in, {int} rows out and {int} rejected")]
    public void ThenTheComponentReportedItsRows(int read, int passed, int rejected)
    {
        var figures = scenario.Evaluator.Reported["load/check"];
        Assert.Equal((long)read, figures[ComponentIoEvaluator.RowsIn]);
        Assert.Equal((long)passed, figures[ComponentIoEvaluator.RowsOut]);
        Assert.Equal((long)rejected, figures[ComponentIoEvaluator.Rejected]);
    }

    [Then("the component reported no result code")]
    public void ThenTheComponentReportedNoCode() => ThenTheSubjectReportedNoCode("load/check");

    [Then("the component reported that result code")]
    public void ThenTheComponentReportedTheCode() => ThenTheSubjectReportedTheCode("load/check");

    [Given("a component whose call answers a cancel")]
    public void GivenACancellingComponent() =>
        scenario.Component = new ScriptedComponent("check", ["input"], ["output"], (_, _) => Task.FromResult(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult()));

    [When("the component is evaluated by a caller that has cancelled")]
    public async Task WhenTheComponentIsEvaluatedByACancelledCaller()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var subject = new ComponentRunSubject(Guid.Parse("66666666-6666-4666-8666-666666666665"), "load/check", scenario.TenantId, null, DateTimeOffset.UnixEpoch);

        scenario.Judged = await Assert.IsAssignableFrom<IFlowComponent>(scenario.Component).Evaluate(
            new ListPorts(scenario.Rows), subject, scenario.Evaluator, NullLogger<EvaluateARunSteps>.Instance, cancelled.Token);
        scenario.Evaluation = scenario.Judged?.ToResult();
    }

    [Then("the evaluation is cancelled, not failed")]
    public void ThenTheEvaluationIsCancelled()
    {
        var evaluation = scenario.Evaluation.ShouldNotBeNull();
        evaluation.IsSuccess.ShouldBeFalse();
        evaluation.IsFailure.ShouldBeFalse();
    }

    [Then("the cancel carries no findings")]
    public void ThenTheCancelCarriesNoFindings() => EvaluatedFailures.FindingsOf(scenario.Evaluation.ShouldNotBeNull()).ShouldBeNull();
    [Given("a graph pipeline")]
    public static void GivenAGraphPipeline()
    {
        // The pipeline is made where it is evaluated: a refused run needs no more than the pipeline itself.
    }

    [When("it is evaluated with options that carry no execution id")]
    public async Task WhenEvaluatedWithoutAnExecutionId()
    {
        using var pipeline = new GraphPipeline(new GraphPipelineConfiguration { Name = "Orders" }, NullLogger<GraphPipeline>.Instance, Mock.Of<IFlowExecutor>())
        {
            EvaluationDrainSeconds = 30,
            ReportQueueCapacity = 1000,
            ReportDrainSeconds = 30,
            CommittedReportSeconds = 10,
            UnmatchedKeySample = 10,
        };

        scenario.Evaluation = (await pipeline.Evaluate(new PipelineExecutionOptions { TenantId = scenario.TenantId }, TestContext.Current.CancellationToken)).ToResult().WithoutValue();
    }

    [Then("the evaluation fails saying there is no execution id")]
    public void ThenThereIsNoExecutionId()
    {
        var evaluation = Assert.IsAssignableFrom<Result>(scenario.Evaluation);
        Assert.True(evaluation.IsFailure);
        Assert.Contains("no execution id", evaluation.CurrentMessage ?? string.Empty, StringComparison.Ordinal);
    }
}
