using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Services.Etl.Evaluations;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Tests.Evaluations;
using Reqnroll;
using Xunit;
using static Fdw.Services.Etl.Tests.Evaluations.WaitEvaluationKit;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The steps of WaitEvaluationReports.feature (FDW-3975, FDW-9493, FDW-9495): one <see cref="WaitEvaluationReporter"/> per scenario, told of the runs each table states, over
/// evaluations of the run queue that keep every subject they are told of.
/// </summary>
[Binding]
internal sealed class WaitEvaluationReportSteps
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);

    // The names a scenario uses for tenants, pipelines and schedule Ids, with the Ids they stand for.
    private static readonly Dictionary<string, Guid?> Tenants = new(StringComparer.Ordinal)
    {
        ["our tenant"] = Guid.Parse("11111111-1111-4111-8111-111111111111"),
        ["the other tenant"] = Guid.Parse("55555555-5555-4555-8555-555555555555"),
        ["no tenant"] = null,
    };

    private static readonly Dictionary<string, Guid> Pipelines = new(StringComparer.Ordinal)
    {
        ["Load"] = Guid.Parse("22222222-2222-4222-8222-222222222221"),
        ["Export"] = Guid.Parse("22222222-2222-4222-8222-222222222222"),
    };

    private static readonly Dictionary<string, Guid> ScheduleIds = new(StringComparer.Ordinal)
    {
        ["ours"] = Guid.Parse("33333333-3333-4333-8333-333333333333"),
        ["theirs"] = Guid.Parse("66666666-6666-4666-8666-666666666666"),
    };

    private readonly RecordingRunQueueEvaluations _evaluations = new();
    private WaitEvaluationReporter? _reporter;

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private WaitEvaluationReporter Reporter() => _reporter ??= new WaitEvaluationReporter(Scopes(_evaluations), new FixedTime(Now));

    private static string? Cell(DataTableRow row, string column) => row[column].Length == 0 ? null : row[column];

    private static IReadOnlyList<long> Counts(string counts) => [.. counts.Split(", ").Select(count => long.Parse(count, CultureInfo.InvariantCulture))];

    private IEnumerable<RunQueue> Of(string kind) => _evaluations.Judged.Where(report => string.Equals(report.Kind.Name, kind, StringComparison.Ordinal));

    // Who a report is of and when, leaving out its count.
    private static (string Kind, string Name, Guid SubjectId, Guid TenantId, DateTimeOffset At) Who(RunQueue report) =>
        (report.Kind.Name, report.Name, report.SubjectId, report.TenantId, report.At);

    private Task Report(IReadOnlyList<PipelineRunQueueEntry> waiting) => Reporter().Report(new PipelineRunQueueSnapshot([], waiting), TestContext.Current.CancellationToken);

    [Given("the evaluations throw when they are told of {string}")]
    public void TheEvaluationsThrow(string subject) => _evaluations.ThrowsFor = subject;

    [When("these runs wait and are reported:")]
    public Task TheseRunsWait(DataTable runs) =>
        Report([.. runs.Rows.Select(row => new PipelineRunQueueEntry(
            new PipelineRunIdentity(
                Guid.NewGuid(), Pipelines[row["pipeline"]], row["pipeline"], Tenants[row["tenant"]], Cell(row, "schedule"),
                Cell(row, "schedule id") is { } id ? ScheduleIds[id] : null),
            DateTimeOffset.UnixEpoch, null, null))]);

    [When("nothing waits, and that is reported twice")]
    public async Task NothingWaits()
    {
        await Report([]);
        await Report([]);
    }

    [Then("the pipelines reported are {string}")]
    public void ThePipelinesReported(string names) =>
        Assert.Equal(names.Split(", "), Of("Pipeline").Select(report => report.Name).Order(StringComparer.Ordinal));

    [Then("the pipeline {string} was reported for our tenant, now, with waiting runs {string}")]
    public void ThePipelineWasReported(string pipeline, string counts)
    {
        var reports = Of("Pipeline").Where(report => string.Equals(report.Name, pipeline, StringComparison.Ordinal)).ToList();
        Assert.All(reports, report => Assert.Equal(("Pipeline", pipeline, Pipelines[pipeline], Tenants["our tenant"]!.Value, Now), Who(report)));
        Assert.Equal(Counts(counts), reports.Select(report => report.WaitingRuns));
    }

    [Then("the schedule {string} of {string} was reported by the Id {string}, now, with waiting runs {string}")]
    public void TheScheduleWasReported(string schedule, string tenant, string id, string counts)
    {
        var reports = Of("Schedule").Where(report => report.SubjectId == ScheduleIds[id]).ToList();
        Assert.All(reports, report => Assert.Equal(("Schedule", schedule, ScheduleIds[id], Tenants[tenant]!.Value, Now), Who(report)));
        Assert.Equal(Counts(counts), reports.Select(report => report.WaitingRuns));
    }

    [Then("the kinds reported are {string}")]
    public void TheKindsReported(string kinds) => Assert.Equal(kinds.Split(", "), _evaluations.Judged.Select(report => report.Kind.Name));

    [Then("the server was reported {int} times")]
    public void TheServerWasReported(int count)
    {
        Assert.Equal(count, Of("Server").Count());
        Assert.All(Of("Server"), report => Assert.Equal(("Server", report.TenantId), (report.Name, report.SubjectId)));
    }

    [Then("the server was reported for {string} with waiting runs {string}")]
    public void TheServerWasReportedFor(string tenant, string counts) =>
        Assert.Equal(
            Counts(counts),
            Of("Server").Where(report => report.TenantId == Tenants[tenant]).Select(report => report.WaitingRuns));
}
