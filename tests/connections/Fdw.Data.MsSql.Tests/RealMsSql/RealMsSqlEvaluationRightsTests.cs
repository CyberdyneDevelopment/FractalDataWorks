using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Evaluations.ScheduleFails;
using Fdw.Results;
using Fdw.Services.Etl.Graphs;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;
using Shouldly;
using Xunit;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>FDW-11040: an evaluation attached to a pipeline is turned on or off, updated and deleted only by who may change the pipeline.</summary>
[Trait("Category", "Security")]
public sealed class RealMsSqlEvaluationRightsTests(ScopedDomainsFixture fixture) : IClassFixture<ScopedDomainsFixture>
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("enable")]
    [InlineData("update")]
    [InlineData("delete")]
    public async Task AWriteOfAnAttachedEvaluationIsRefusedWithoutTheRight(string route)
    {
        var (rig, _, name, id) = await Attached();
        rig.Manages = false;

        var written = await Write(rig, route, name, id);

        written.IsFailure.ShouldBeTrue("the write was not refused");
        var (status, problem) = ResultHttpStatusMapper.Map(written, new DefaultHttpContext());
        status.ShouldBe(403, written.CurrentMessage);
        problem.Detail.ShouldNotBeNull().ShouldContain("right to manage pipelines");
        var stored = (await Stored(id)).ShouldHaveSingleItem();
        ((bool)stored["IsEnabled"]!).ShouldBeTrue();
        ((bool)stored["FiresOnEntry"]!).ShouldBeTrue();
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("enable")]
    [InlineData("update")]
    [InlineData("delete")]
    public async Task AWriteOfAnAttachedEvaluationPassesWithTheRight(string route)
    {
        var (rig, _, name, id) = await Attached();

        var written = await Write(rig, route, name, id);

        written.IsSuccess.ShouldBeTrue(written.CurrentMessage);
        var stored = await Stored(id);
        if (string.Equals(route, "delete", StringComparison.Ordinal))
        {
            stored.ShouldBeEmpty();
            return;
        }

        var row = stored.ShouldHaveSingleItem();
        ((bool)row["IsEnabled"]!).ShouldBe(!string.Equals(route, "enable", StringComparison.Ordinal));
        ((bool)row["FiresOnEntry"]!).ShouldBe(!string.Equals(route, "update", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task AnAttachmentToADeletedPipelineRefusesNothing()
    {
        var (rig, pipeline, name, id) = await Attached();
        var removed = await rig.Pipelines.Delete(pipeline, Cancel);
        removed.IsSuccess.ShouldBeTrue(removed.CurrentMessage);
        rig.Manages = false;

        var written = await Write(rig, "enable", name, id);

        written.IsSuccess.ShouldBeTrue(written.CurrentMessage);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AnAttachmentToAPipelineTheCallerDoesNotSeeStillRefuses()
    {
        var (rig, _, name, id) = await Attached();
        rig.HidesPipelines = true;

        var written = await Write(rig, "enable", name, id);

        written.IsFailure.ShouldBeTrue("the write was not refused");
        ((bool)(await Stored(id)).ShouldHaveSingleItem()["IsEnabled"]!).ShouldBeTrue();
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("kept", false)]
    [InlineData("removed", true)]
    [InlineData("pipeline deleted", true)]
    public async Task AnAttachmentToAComponentCountsWhileAPipelineHoldsIt(string component, bool passes)
    {
        var rig = await PipelineRightsRig.Create(fixture);
        var pipeline = $"parts-{Guid.CreateVersion7():N}";
        var graph = Graph(Guid.Empty);
        graph.Components = [new PipelineComponentConfiguration { Name = "load", ComponentType = "ExecuteSql", Stage = 1 }];
        var made = await rig.Pipelines.Create(graph, "Pipeline", "Graph", pipeline, Cancel);
        made.IsSuccess.ShouldBeTrue(made.CurrentMessage);
        var stored = await rig.Stored(pipeline, Cancel);
        var (name, id) = await Evaluation(rig);
        await Link("pipe.PipelineComponentEvaluation", stored.Components.ShouldHaveSingleItem().Id, id, rig.Tenant);
        if (string.Equals(component, "removed", StringComparison.Ordinal))
        {
            var changed = await rig.Pipelines.Update(Graph(stored.Id), "Pipeline", "Graph", pipeline, Cancel);
            changed.IsSuccess.ShouldBeTrue(changed.CurrentMessage);
        }
        else if (string.Equals(component, "pipeline deleted", StringComparison.Ordinal))
        {
            var deleted = await rig.Pipelines.Delete(pipeline, Cancel);
            deleted.IsSuccess.ShouldBeTrue(deleted.CurrentMessage);
        }

        rig.Manages = false;

        var written = await Write(rig, "enable", name, id);

        written.IsSuccess.ShouldBe(passes, written.CurrentMessage);
    }

    private static GraphPipelineConfiguration Graph(Guid id)
        => new() { Id = id, IsEnabled = true, LinkCapacity = 1, MaxParallelRuns = 1, OverflowBehavior = "Refuse" };

    // What each route writes through the provider.
    private static Task<Result> Write(PipelineRightsRig rig, string route, string name, Guid id)
        => string.Equals(route, "delete", StringComparison.Ordinal)
            ? rig.Evaluations.Delete(name, Cancel)
            : rig.Evaluations.Update(
                new ScheduleFailsEvaluationConfiguration
                {
                    Id = id,
                    IsEnabled = !string.Equals(route, "enable", StringComparison.Ordinal),
                    FiresOnEntry = !string.Equals(route, "update", StringComparison.Ordinal),
                },
                "Evaluation", "ScheduleFails", name, Cancel);

    private Task<List<Dictionary<string, object?>>> Stored(Guid id)
        => fixture.Rows(
            "SELECT c.IsEnabled, c.FiresOnEntry FROM workflow.ScheduleFailsEvaluationConfiguration c "
            + "JOIN workflow.Evaluation e ON e.RowId = c.EvaluationRowId "
            + $"WHERE e.Id = '{id:D}' AND e.IsCurrent = 1 AND e.IsDeleted = 0 AND c.IsCurrent = 1 AND c.IsDeleted = 0");

    // A pipeline with an evaluation attached to it.
    private async Task<(PipelineRightsRig Rig, string Pipeline, string Evaluation, Guid Id)> Attached()
    {
        var rig = await PipelineRightsRig.Create(fixture);
        var pipeline = $"judged-{Guid.CreateVersion7():N}";
        var made = await rig.Pipelines.Create(Graph(Guid.Empty), "Pipeline", "Graph", pipeline, Cancel);
        made.IsSuccess.ShouldBeTrue(made.CurrentMessage);
        var (name, id) = await Evaluation(rig);
        await Link("pipe.PipelineEvaluation", (await rig.Stored(pipeline, Cancel)).Id, id, rig.Tenant);
        return (rig, pipeline, name, id);
    }

    private async Task<(string Name, Guid Id)> Evaluation(PipelineRightsRig rig)
    {
        var name = $"fails-{Guid.CreateVersion7():N}";
        var created = await rig.Evaluations.Create(
            new ScheduleFailsEvaluationConfiguration { IsEnabled = true, FiresOnEntry = true }, "Evaluation", "ScheduleFails", name, Cancel);
        created.IsSuccess.ShouldBeTrue(created.CurrentMessage);
        return (name, (Guid)(await fixture.Rows($"SELECT Id FROM workflow.Evaluation WHERE [Name] = '{name}' AND IsCurrent = 1")).ShouldHaveSingleItem()["Id"]!);
    }

    private Task<List<Dictionary<string, object?>>> Link(string table, Guid subject, Guid evaluation, Guid tenant)
        => fixture.Rows($"INSERT INTO {table} (Id, SubjectId, EvaluationId, TenantId) VALUES (NEWID(), '{subject:D}', '{evaluation:D}', '{tenant:D}')");
}
