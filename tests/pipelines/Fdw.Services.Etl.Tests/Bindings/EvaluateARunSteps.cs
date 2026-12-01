using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Evaluations;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Evaluations;
using Fdw.Services.Etl.Flow;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Etl.Tests.Flow;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;

namespace Fdw.Services.Etl.Tests.Bindings;

[Binding]
internal sealed class EvaluateARunSteps(EvaluateARunScenario scenario)
{
    // Why this message stands for what a component called: it is a coded failure of FDW's own, as a connection's refusal is.
    private static IGenericResult CodedFailure() => GenericResult.Failure(RunEvaluationLog.ReportFailed(NullLogger.Instance, "the callee", "it refused"));

    private static string CodeOf(IGenericResult failure) => failure.FirstFailureMessage().ShouldNotBeNull().Code;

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

    [Given("what {string} calls answers a coded failure")]
    public void GivenACodedFailure(string component) => scenario.CalledAnswers = CodedFailure();

    [Given("the component {string} has an evaluation on that result code")]
    public void GivenAnEvaluationOnTheCode(string component) =>
        scenario.Evaluator.UnmetOnCode = ("load/" + component, CodeOf(scenario.CalledAnswers.ShouldNotBeNull()));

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
        var sink = new FlowDestination(scenario.Sink, (_, _) => Task.FromResult(scenario.CalledAnswers is { } failed ? failed : GenericResult.Success()));
        var graph = FlowTestKit.Graph(
            [FlowTestKit.Source(scenario.Source, scenario.Rows), sink],
            [FlowTestKit.Link(scenario.Source, scenario.Sink)]);
        var executor = new RunEvaluationFlowExecutor(
            new FlowExecutor(), "load", scenario.TenantId, Guid.Parse("66666666-6666-4666-8666-666666666664"), new Dictionary<string, Guid>(scenario.Ids, StringComparer.OrdinalIgnoreCase),
            scenario.Evaluator, scenario.DrainLimit, NullLogger.Instance, scenario.Findings);

        var outcome = await executor.Execute(graph, FlowTestKit.Options(), TestContext.Current.CancellationToken);

        scenario.Run = outcome.Result;
    }

    [Then("the run succeeds")]
    public void ThenTheRunSucceeds() => scenario.Run.ShouldNotBeNull().IsSuccess.ShouldBeTrue(scenario.Run?.CurrentMessage);

    [Then("the run fails")]
    public void ThenTheRunFails() => scenario.Run.ShouldNotBeNull().IsFailure.ShouldBeTrue();

    [Then("the answer has the unmet rule of {string}")]
    public void ThenTheAnswerHasTheUnmetRule(string subject)
    {
        scenario.Evaluator.Reported.Keys.ShouldContain(subject);
        scenario.Findings.Answer(scenario.Rows).Fired.ShouldHaveSingleItem().EvaluationName.ShouldBe("watch");
    }

    [Then("the answer has no unmet rule")]
    public void ThenNothingIsUnmet() => scenario.Findings.Answer(scenario.Rows).Fired.ShouldBeEmpty();

    [Then("no figures are left unjudged")]
    public void ThenNothingIsUnjudged() => scenario.Findings.Answer(scenario.Rows).NotJudged.ShouldBeEmpty();

    [Then("the figures of {string} and {string} are said to be unjudged")]
    public void ThenTheFiguresAreUnjudged(string first, string second) =>
        scenario.Findings.Answer(scenario.Rows).NotJudged.Select(unjudged => unjudged.SubjectName).OrderBy(name => name, StringComparer.Ordinal)
            .ShouldBe(new[] { first, second }.OrderBy(name => name, StringComparer.Ordinal));

    [Then("{string} reported that result code")]
    public void ThenTheSubjectReportedTheCode(string subject) =>
        scenario.Evaluator.Reported[subject][ComponentIoEvaluationType.ResultCode].ShouldBe(CodeOf(scenario.CalledAnswers.ShouldNotBeNull()));

    [Then("{string} reported no result code")]
    public void ThenTheSubjectReportedNoCode(string subject) => scenario.Evaluator.Reported[subject].ContainsKey(ComponentIoEvaluationType.ResultCode).ShouldBeFalse();

    [Given("a component that reads {int} rows, passes {int} on and rejects {int}")]
    public void GivenARejectingComponent(int read, int passed, int rejected)
    {
        (passed + rejected).ShouldBe(read);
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
        var subject = new EvaluationSubject(ComponentIoEvaluationType.Subject, "load/check", Guid.Parse("66666666-6666-4666-8666-666666666665"), scenario.TenantId, null);

        scenario.Judged = await scenario.Component.ShouldNotBeNull().Evaluate(
            new ListPorts(scenario.Rows), subject, new Evaluator<ComponentEvaluationSubjectKind>(scenario.Evaluator), NullLogger.Instance, TestContext.Current.CancellationToken);
        scenario.Evaluation = scenario.Judged;
    }

    [Then("the findings say {string} was not judged")]
    public void ThenTheFindingsSayNotJudged(string subject) =>
        scenario.Judged.ShouldNotBeNull().Value.ShouldNotBeNull().NotJudged.ShouldHaveSingleItem().SubjectName.ShouldBe(subject);

    [Then("the failure lists the unmet rule")]
    public void ThenTheFailureListsTheRule() =>
        EvaluatedFailures.FindingsOf(scenario.Evaluation.ShouldNotBeNull()).ShouldNotBeNull().Fired.ShouldHaveSingleItem().EvaluationName.ShouldBe("watch");

    [Then("the failure lists no unmet rule")]
    public void ThenTheFailureListsNoRule() =>
        EvaluatedFailures.FindingsOf(scenario.Evaluation.ShouldNotBeNull()).ShouldNotBeNull().Fired.ShouldBeEmpty();

    [Then("the evaluation succeeds")]
    public void ThenTheEvaluationSucceeds() => scenario.Evaluation.ShouldNotBeNull().IsSuccess.ShouldBeTrue(scenario.Evaluation?.CurrentMessage);

    [Then("the evaluation fails")]
    public void ThenTheEvaluationFails() => scenario.Evaluation.ShouldNotBeNull().IsFailure.ShouldBeTrue();

    [Then("the evaluation fails with that code")]
    public void ThenTheEvaluationFailsWithThatCode() =>
        CodeOf(scenario.Evaluation.ShouldNotBeNull()).ShouldBe(CodeOf(scenario.CalledAnswers.ShouldNotBeNull()));

    [Then("the component reported {int} rows in, {int} rows out and {int} rejected")]
    public void ThenTheComponentReportedItsRows(int read, int passed, int rejected)
    {
        var figures = scenario.Evaluator.Reported["load/check"];
        figures[ComponentIoEvaluationType.RowsIn].ShouldBe((long)read);
        figures[ComponentIoEvaluationType.RowsOut].ShouldBe((long)passed);
        figures[ComponentIoEvaluationType.Rejected].ShouldBe((long)rejected);
    }

    [Then("the component reported no result code")]
    public void ThenTheComponentReportedNoCode() => ThenTheSubjectReportedNoCode("load/check");

    [Then("the component reported that result code")]
    public void ThenTheComponentReportedTheCode() => ThenTheSubjectReportedTheCode("load/check");

    [Given("the evaluator of component subjects")]
    public static void GivenTheComponentEvaluator()
    {
        // The evaluator is made where it is asked: it holds nothing of its own.
    }

    [When("a pipeline's figures are reported to it")]
    public async Task WhenAPipelinesFiguresAreReported()
    {
        var subject = new EvaluationSubject(PipelineRunSubject, "load", Guid.Parse("66666666-6666-4666-8666-666666666666"), scenario.TenantId, null);

        scenario.Evaluation = await new Evaluator<ComponentEvaluationSubjectKind>(scenario.Evaluator).Report(
            subject, new Dictionary<string, object?>(StringComparer.Ordinal), TestContext.Current.CancellationToken);
    }

    [Then("nothing was judged")]
    public void ThenNothingWasJudged() => scenario.Evaluator.Reported.ShouldBeEmpty();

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
            CommittedReportSeconds = 10,
            UnmatchedKeySample = 10,
        };

        scenario.Evaluation = await pipeline.Evaluate(new PipelineExecutionOptions { TenantId = scenario.TenantId }, TestContext.Current.CancellationToken);
    }

    [Then("the evaluation fails saying there is no execution id")]
    public void ThenThereIsNoExecutionId()
    {
        scenario.Evaluation.ShouldNotBeNull().IsFailure.ShouldBeTrue();
        scenario.Evaluation.CurrentMessage.ShouldNotBeNull().ShouldContain("no execution id");
    }

    private const string PipelineRunSubject = "Pipeline";
}
