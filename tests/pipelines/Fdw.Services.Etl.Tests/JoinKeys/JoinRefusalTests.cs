using System;
using System.Collections.Generic;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Etl.Graphs.Building;
using Fdw.Services.Etl.Graphs.Logging;
using Fdw.Services.Etl.Pipelines.Loads;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Tests.JoinKeys;

/// <summary>
/// FDW-8053: a Graph's merge join and lookup do not build when whether a join in memory ignores case could not be read; no case rule is assumed.
/// </summary>
public sealed class JoinRefusalTests
{
    [Theory]
    [Trait("Category", "DataSets.FDW8053")]
    [InlineData("MergeJoin")]
    [InlineData("Lookup")]
    public void AStepThatJoinsDoesNotBuildWhenTheServersChoiceCannotBeRead(string kind)
    {
        var unread = Failure.From(GraphLog<JoinRefusalTests>.JoinPolicyMissing(NullLogger<JoinRefusalTests>.Instance, "Joins"));
        var context = new FlowBuildContext(
            "Joins", Guid.NewGuid(), Guid.NewGuid(), Mock.Of<IDataGateway>(),
            new PipelineLoadExecutor(new LoadTargetResolver(null, null), null, null, NullLogger<PipelineLoadExecutor>.Instance),
            null, DateTimeOffset.UtcNow, new Dictionary<string, object?>(), [], NullLogger<FlowBuildContext>.Instance, TimeSpan.Zero, 0, unread, FlowBuildContributions.None);
        FlowComponentBuilderBase builder = string.Equals(kind, "Lookup", StringComparison.Ordinal)
            ? new LookupFlowComponentBuilder()
            : new MergeJoinFlowComponentBuilder();

        var built = builder.Create(
            new PipelineComponentConfiguration { Name = "join", ComponentType = kind, BatchSize = 2, JoinKind = "Inner", RightPrefix = "r_" },
            context);

        built.IsFailure.ShouldBeTrue();
        built.CurrentMessage.ShouldBe(unread.CurrentMessage);
    }
}
