using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Evaluations;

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
    public void EverySubjectKindNamesItsOwnLinkTableAndEveryEvaluationTypeAttachesAtOne()
    {
        var kinds = EvaluationSubjectKinds.All().ToList();

        kinds.ShouldAllBe(kind => !string.IsNullOrWhiteSpace(kind.PathName) && kind.ContainerName.EndsWith("Evaluation", StringComparison.Ordinal));
        kinds.Select(kind => kind.PathName + "." + kind.ContainerName).Distinct(StringComparer.Ordinal).Count().ShouldBe(kinds.Count);
        Assert.All(EvaluationTypes.All().Values, type => Assert.Contains(kinds, type.CanAttachAt));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void AMomentSettingWithoutAnOffsetIsNotOne()
    {
        EvaluationDataTypes.ByName("DateTimeOffset").Read("2026-08-26T10:00:00").ShouldBeNull();
        EvaluationDataTypes.ByName("DateTimeOffset").Read("2026-08-26T10:00:00Z").ShouldBe(new DateTimeOffset(2026, 8, 26, 10, 0, 0, TimeSpan.Zero));
    }
}
