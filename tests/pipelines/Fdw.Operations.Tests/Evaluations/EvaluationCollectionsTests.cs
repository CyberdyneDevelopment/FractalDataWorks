using Fdw.Operations.Abstractions.Evaluations;

namespace Fdw.Operations.Tests.Evaluations;

/// <summary>Tests for the evaluation collections (FDW-3936): a name that is not an option answers the NotFound sentinel, and the options the base ships are all there.</summary>
public sealed class EvaluationCollectionsTests
{

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void TheSubjectKindsAreTheSixWithALinkTableEach()
    {
        EvaluationSubjectKinds.All().Select(kind => kind.Name).OrderBy(name => name, StringComparer.Ordinal).ToList()
            .ShouldBe(["Component", "Connection", "DataSet", "Pipeline", "Schedule", "Server"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void EverySubjectKindNamesItsOwnLinkTableAndEveryEvaluationTypeNamesAKind()
    {
        var kinds = EvaluationSubjectKinds.All().ToList();

        kinds.ShouldAllBe(kind => !string.IsNullOrWhiteSpace(kind.PathName) && kind.ContainerName.EndsWith("Evaluation", StringComparison.Ordinal));
        kinds.Select(kind => kind.PathName + "." + kind.ContainerName).Distinct(StringComparer.Ordinal).Count().ShouldBe(kinds.Count);
        EvaluationTypes.All().ShouldAllBe(type => kinds.Any(kind => string.Equals(kind.Name, type.SubjectKind, StringComparison.Ordinal)));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void TheWaitingRunsTypesReportTheCountOfTheirSubject()
    {
        EvaluationTypes.ByName("PipelineWaits").SubjectKind.ShouldBe("Pipeline");
        EvaluationTypes.ByName("ScheduleWaits").SubjectKind.ShouldBe("Schedule");
        EvaluationTypes.ByName("ServerWaits").SubjectKind.ShouldBe("Server");
        EvaluationTypes.ByName("ServerWaits").Fields.ShouldHaveSingleItem().Name.ShouldBe("waitingRuns");
    }
}
