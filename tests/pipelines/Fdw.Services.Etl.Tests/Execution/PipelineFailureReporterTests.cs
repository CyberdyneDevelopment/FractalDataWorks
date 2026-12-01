using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Results;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Graphs;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Etl.Tests.Execution;

/// <summary>
/// What the ETL host reports to the evaluation evaluator after a run (FDW-3864): the failures in a row that count, from the pipeline's last change, with the newest category and the
/// counted failures; nothing for a pipeline that is disabled; and the consequence of a rule that fires is the evaluator's, so a failed consequence fails the report.
/// </summary>
public sealed class PipelineFailureReporterTests
{
    private static readonly Guid Tenant = new("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid Run = new("bbbbbbbb-0000-0000-0000-000000000001");
    private static readonly DateTimeOffset Changed = new(2026, 11, 4, 12, 0, 0, TimeSpan.Zero);

    private sealed class Configurations(GraphPipelineConfiguration? graph, bool disableSucceeds = true) : IPipelineFailureConfigurations
    {
        public int Disabled { get; private set; }

        public Task<IGenericResult<GraphPipelineConfiguration?>> Read(string pipelineName, CancellationToken cancellationToken = default) =>
            Task.FromResult<IGenericResult<GraphPipelineConfiguration?>>(GenericResult<GraphPipelineConfiguration?>.Success(graph));

        public Task<IGenericResult> Disable(GraphPipelineConfiguration pipeline, CancellationToken cancellationToken = default)
        {
            Disabled++;
            pipeline.IsEnabled = false;
            return Task.FromResult(disableSucceeds ? GenericResult.Success() : GenericResult.Failure(new GenericMessage("the save was refused")));
        }
    }

    private sealed class History(params PipelineRunOutcome[] newestFirst) : IPipelineRunHistory
    {
        public Task<IGenericResult<IReadOnlyList<PipelineRunOutcome>>> Page(string pipelineName, int skip, int take, CancellationToken cancellationToken = default) =>
            Task.FromResult<IGenericResult<IReadOnlyList<PipelineRunOutcome>>>(GenericResult<IReadOnlyList<PipelineRunOutcome>>.Success([.. newestFirst.Skip(skip).Take(take)]));
    }

    private static readonly Guid PipelineId = new("cccccccc-0000-0000-0000-000000000001");

    private sealed class Source(params IEvaluationDefinition[] attached) : IEvaluationSource
    {
        public Task<IGenericResult<IReadOnlyList<IEvaluationDefinition>>> For(EvaluationSubject subject, CancellationToken cancellationToken = default) =>
            Task.FromResult<IGenericResult<IReadOnlyList<IEvaluationDefinition>>>(GenericResult<IReadOnlyList<IEvaluationDefinition>>.Success(attached));
    }

    private static Evaluation<PipelineRunEvaluationType> Evaluation(string name, params string[] countedOutcomes) =>
        new Evaluation<PipelineRunEvaluationType>(
            new PipelineRunEvaluationType(), name, true, false,
            new Dictionary<string, object?> { [PipelineRunEvaluationType.CountedOutcomes] = countedOutcomes.Cast<object?>().ToList() }, []);

    // The usual pipeline: one evaluation that counts failed runs only.
    private static PipelineFailureReporter NewReporter(IPipelineFailureConfigurations pipelines, IPipelineRunHistory history, IEvaluator evaluator) =>
        new(pipelines, history, new Source(Evaluation("Runs", "Failed")), evaluator);

    private static PipelineRunOutcome TimedOut(int minutes) =>
        new(Guid.NewGuid(), Changed.AddMinutes(minutes), false, false, null, "TimedOut", null, true);

    private static GraphPipelineConfiguration Graph(bool enabled = true) => new() { Id = PipelineId, Name = "Orders", IsEnabled = enabled, ModifyDate = Changed };

    private static PipelineRunOutcome Failed(int minutes, string? category = "Validation", string? code = "FDW-20000", Guid? connectionId = null) =>
        new(Guid.NewGuid(), Changed.AddMinutes(minutes), false, true, category, code, connectionId);

    private static PipelineRunOutcome Succeeded(int minutes) => new(Guid.NewGuid(), Changed.AddMinutes(minutes), true, false, null, null, null);

    private static (Mock<IEvaluator> Evaluator, List<(EvaluationSubject Subject, IReadOnlyDictionary<string, object?> Values)> Seen) Capturing()
    {
        var seen = new List<(EvaluationSubject, IReadOnlyDictionary<string, object?>)>();
        var evaluator = new Mock<IEvaluator>();
        evaluator.Setup(e => e.Judge(It.IsAny<EvaluationSubject>(), It.IsAny<IReadOnlyList<IEvaluationDefinition>>(), It.IsAny<IReadOnlyDictionary<string, object?>>(), It.IsAny<CancellationToken>()))
            .Callback((EvaluationSubject subject, IReadOnlyList<IEvaluationDefinition> _, IReadOnlyDictionary<string, object?> values, CancellationToken _) => seen.Add((subject, values)))
            .ReturnsAsync(GenericResult<EvaluationReport>.Success(new EvaluationReport(1, [], [])));
        return (evaluator, seen);
    }

    private static Mock<IEvaluator> Evaluator(IGenericResult? consequence = null)
    {
        var fired = consequence is null ? [] : new List<EvaluationFired> { new("Runs", 1, "DisablePipeline", "consecutiveFailures >= 3", consequence) };
        var evaluator = new Mock<IEvaluator>();
        evaluator.Setup(e => e.Judge(It.IsAny<EvaluationSubject>(), It.IsAny<IReadOnlyList<IEvaluationDefinition>>(), It.IsAny<IReadOnlyDictionary<string, object?>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<EvaluationReport>.Success(new EvaluationReport(1, fired, [])));
        return evaluator;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task TheCountTheNewestCategoryAndTheCountedFailuresAreReportedForThePipelineAndTheRun()
    {
        var (evaluator, seen) = Capturing();
        var reporter = NewReporter(new Configurations(Graph()), new History(Failed(30, "Missing"), Failed(20), Succeeded(10), Failed(5)), evaluator.Object);

        var result = await reporter.Report("Orders", Run, Tenant, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        var (subject, values) = seen.ShouldHaveSingleItem();
        subject.ShouldBe(new EvaluationSubject("Pipeline", "Orders", PipelineId, Tenant, Run));
        values[PipelineRunEvaluationType.ConsecutiveFailures].ShouldBe(2);
        values[PipelineRunEvaluationType.LastFailureCategory].ShouldBe("Missing");
        var carried = values[PipelineRunEvaluationType.Failures].ShouldBeOfType<string>();
        JsonSerializer.Deserialize<List<PipelineRunOutcome>>(carried, (JsonSerializerOptions?)null).ShouldNotBeNull().Count.ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task AFailureThatCarriesNoCategoryReportsNoCategoryNotAStandInWord()
    {
        var (evaluator, seen) = Capturing();
        var reporter = NewReporter(new Configurations(Graph()), new History(Failed(30, null, null)), evaluator.Object);

        await reporter.Report("Orders", Run, Tenant, TestContext.Current.CancellationToken);

        var (_, values) = seen.ShouldHaveSingleItem();
        values.ContainsKey(PipelineRunEvaluationType.LastFailureCategory).ShouldBeFalse();
        values[PipelineRunEvaluationType.ConsecutiveFailures].ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task TheConnectionOfTheNewestCountedFailureIsReportedAsText()
    {
        var connection = new Guid("cccccccc-0000-0000-0000-000000000001");
        var (evaluator, seen) = Capturing();
        var reporter = NewReporter(
            new Configurations(Graph()), new History(Failed(30, connectionId: connection), Failed(20, connectionId: Guid.NewGuid())), evaluator.Object);

        await reporter.Report("Orders", Run, Tenant, TestContext.Current.CancellationToken);

        var (_, values) = seen.ShouldHaveSingleItem();
        values[PipelineRunEvaluationType.LastFailureConnectionId].ShouldBe(connection.ToString());
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task ANewestFailureThatRecordedNoConnectionReportsNoneAndNeverAnOlderOnes()
    {
        var (evaluator, seen) = Capturing();
        var reporter = NewReporter(
            new Configurations(Graph()), new History(Failed(30), Failed(20, connectionId: Guid.NewGuid())), evaluator.Object);

        await reporter.Report("Orders", Run, Tenant, TestContext.Current.CancellationToken);

        var (_, values) = seen.ShouldHaveSingleItem();
        values.ContainsKey(PipelineRunEvaluationType.LastFailureConnectionId).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task APipelineThatIsAlreadyDisabledIsNotReported()
    {
        var evaluator = Evaluator();
        var reporter = NewReporter(new Configurations(Graph(enabled: false)), new History(Failed(30)), evaluator.Object);

        var result = await reporter.Report("Orders", Run, Tenant, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        evaluator.VerifyNoOtherCalls();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task ARunWithNoTenantIsNotReportedAndNothingIsAssumed()
    {
        var evaluator = Evaluator();
        var reporter = NewReporter(new Configurations(Graph()), new History(Failed(30)), evaluator.Object);

        var result = await reporter.Report("Orders", Run, null, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        evaluator.VerifyNoOtherCalls();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task AConsequenceThatFailedFailsTheReport()
    {
        var reporter = NewReporter(
            new Configurations(Graph()), new History(Failed(30)), Evaluator(GenericResult.Failure(new GenericMessage("the policy does not exist"))).Object);

        var result = await reporter.Report("Orders", Run, Tenant, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task EvaluationsThatCouldNotBeJudgedFailTheReport()
    {
        var evaluator = new Mock<IEvaluator>();
        evaluator.Setup(e => e.Judge(It.IsAny<EvaluationSubject>(), It.IsAny<IReadOnlyList<IEvaluationDefinition>>(), It.IsAny<IReadOnlyDictionary<string, object?>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<EvaluationReport>.Failure(new GenericMessage("the evaluations could not be read")));
        var reporter = NewReporter(new Configurations(Graph()), new History(Failed(30)), evaluator.Object);

        (await reporter.Report("Orders", Run, Tenant, TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task AnEvaluationThatCountsTimeoutsCountsARunThatTimedOutAndOneThatDoesNotPassesItOver()
    {
        var (evaluator, seen) = Capturing();
        var reporter = new PipelineFailureReporter(
            new Configurations(Graph()), new History(TimedOut(30), Failed(20)), new Source(Evaluation("Counts", "Failed", "TimedOut"), Evaluation("Skips", "Failed")), evaluator.Object);

        var result = await reporter.Report("Orders", Run, Tenant, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        seen.Count.ShouldBe(2);
        seen[0].Values[PipelineRunEvaluationType.ConsecutiveFailures].ShouldBe(2);
        seen[1].Values[PipelineRunEvaluationType.ConsecutiveFailures].ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task AnOutcomeThatIsNeitherFailedNorTimedOutRefusesTheEvaluationAndNothingIsJudged()
    {
        var evaluator = Evaluator();
        var reporter = new PipelineFailureReporter(
            new Configurations(Graph()), new History(Failed(30)), new Source(Evaluation("Runs", "Cancelled")), evaluator.Object);

        var result = await reporter.Report("Orders", Run, Tenant, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        evaluator.VerifyNoOtherCalls();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task APipelineWithNoEvaluationAttachedIsNotJudged()
    {
        var evaluator = Evaluator();
        var reporter = new PipelineFailureReporter(new Configurations(Graph()), new History(Failed(30)), new Source(), evaluator.Object);

        (await reporter.Report("Orders", Run, Tenant, TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
        evaluator.VerifyNoOtherCalls();
    }
}
