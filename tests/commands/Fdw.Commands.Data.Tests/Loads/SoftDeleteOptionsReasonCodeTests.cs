using System.Collections.Generic;
using Fdw.Commands.Data.SoftDeletes;

namespace Fdw.Commands.Data.Tests.Loads;

/// <summary>
/// FDW-6952: each thing wrong with a soft delete's options answers its own coded message, in the Validation band, so a caller, a log reader and the
/// result-code report can tell the reasons apart. Before, every reason was the text of one message, CMDDATA-62024.
/// </summary>
public sealed class SoftDeleteOptionsReasonCodeTests
{
    private static AbsentKeySet Keys(params string[] columns) => new(columns, new List<IReadOnlyDictionary<string, object?>>());

    private static StagedKeySet Staged(long expected = 3, string stageKeyColumn = "StageKey", string stageKey = "run/dst", params string[] keys) =>
        new(Mock.Of<Fdw.Data.Abstractions.IStorageContainer>(), stageKeyColumn, stageKey, keys.Length == 0 ? ["Code"] : keys, expected);

    private static string? CodeOf(SoftDeleteOptions options) => options.FirstProblem().ShouldNotBeNull().Code;

    [Fact]
    public void AnUnnamedFlagColumnAnswersItsOwnCode() =>
        CodeOf(new SoftDeleteOptions(" ", SoftDeleteModes.FilterMatches) { FlagValue = true }).ShouldBe("CMDDATA-22080");

    [Fact]
    public void ABlankDeletedAtColumnAnswersItsOwnCode() =>
        CodeOf(new SoftDeleteOptions("IsDeleted", SoftDeleteModes.FilterMatches) { DeletedAtColumn = " ", FlagValue = true }).ShouldBe("CMDDATA-22081");

    [Fact]
    public void AModeThatIsNotASoftDeleteModeAnswersItsOwnCode() =>
        CodeOf(new SoftDeleteOptions("IsDeleted", SoftDeleteModes.NotFound) { FlagValue = true }).ShouldBe("CMDDATA-22082");

    [Theory]
    [InlineData("FilterMatches")]
    [InlineData("AbsentFromSource")]
    [InlineData("AbsentFromStage")]
    public void AMarkerOnAModeThatTakesNoneAnswersItsOwnCodeAndStatesTheMode(string mode)
    {
        var problem = new SoftDeleteOptions("IsDeleted", SoftDeleteModes.ByName(mode))
        {
            Marker = new SoftDeleteMarker("Status", "gone"),
            AbsentFromSource = Keys("Code"),
            AbsentFromStage = Staged(),
            FlagValue = true,
        }.FirstProblem().ShouldNotBeNull();

        problem.Code.ShouldBe("CMDDATA-22083");
        problem.Message.ShouldContain(mode);
    }

    [Theory]
    [InlineData("FilterMatches")]
    [InlineData("MarkerMatches")]
    public void ASourceSetOnAModeThatTakesNoneAnswersItsOwnCode(string mode) =>
        CodeOf(new SoftDeleteOptions("IsDeleted", SoftDeleteModes.ByName(mode))
        {
            Marker = mode == "MarkerMatches" ? new SoftDeleteMarker("Status", "gone") : null,
            AbsentFromSource = Keys("Code"),
            FlagValue = true,
        }).ShouldBe("CMDDATA-22084");

    [Fact]
    public void AStageOnAnAbsentFromSourceSoftDeleteAnswersItsOwnCode() =>
        CodeOf(new SoftDeleteOptions("IsDeleted", SoftDeleteModes.AbsentFromSource) { AbsentFromStage = Staged(), AbsentFromSource = Keys("Code"), FlagValue = true })
            .ShouldBe("CMDDATA-22085");

    [Fact]
    public void ASourceSetOnAnAbsentFromStageSoftDeleteAnswersItsOwnCode() =>
        CodeOf(new SoftDeleteOptions("IsDeleted", SoftDeleteModes.AbsentFromStage) { AbsentFromStage = Staged(), AbsentFromSource = Keys("Code"), FlagValue = true })
            .ShouldBe("CMDDATA-22086");

    [Fact]
    public void AnAbsentFromSourceSoftDeleteWithNoSourceSetAnswersItsOwnCode() =>
        CodeOf(new SoftDeleteOptions("IsDeleted", SoftDeleteModes.AbsentFromSource) { FlagValue = true }).ShouldBe("CMDDATA-22087");

    [Fact]
    public void ASourceSetWithNoKeyColumnAnswersItsOwnCode() =>
        CodeOf(new SoftDeleteOptions("IsDeleted", SoftDeleteModes.AbsentFromSource) { AbsentFromSource = Keys(), FlagValue = true }).ShouldBe("CMDDATA-22088");

    [Fact]
    public void AnAbsentFromStageSoftDeleteWithNoStageAnswersItsOwnCode() =>
        CodeOf(new SoftDeleteOptions("IsDeleted", SoftDeleteModes.AbsentFromStage) { FlagValue = true }).ShouldBe("CMDDATA-22089");

    [Fact]
    public void AStageWithNoContainerAnswersItsOwnCode() =>
        CodeOf(new SoftDeleteOptions("IsDeleted", SoftDeleteModes.AbsentFromStage)
        {
            AbsentFromStage = new StagedKeySet(null!, "StageKey", "run/dst", ["Code"], 3),
            FlagValue = true,
        }).ShouldBe("CMDDATA-22090");

    [Fact]
    public void AStageWithNoStageKeyColumnAnswersItsOwnCode() =>
        CodeOf(new SoftDeleteOptions("IsDeleted", SoftDeleteModes.AbsentFromStage) { AbsentFromStage = Staged(stageKeyColumn: " "), FlagValue = true })
            .ShouldBe("CMDDATA-22091");

    [Fact]
    public void AStageWithNoStageKeyAnswersItsOwnCode() =>
        CodeOf(new SoftDeleteOptions("IsDeleted", SoftDeleteModes.AbsentFromStage) { AbsentFromStage = Staged(stageKey: ""), FlagValue = true })
            .ShouldBe("CMDDATA-22092");

    [Fact]
    public void AStagedKeySetWithABlankKeyColumnAnswersItsOwnCode() =>
        CodeOf(new SoftDeleteOptions("IsDeleted", SoftDeleteModes.AbsentFromStage) { AbsentFromStage = Staged(3, "StageKey", "run/dst", "Code", " "), FlagValue = true })
            .ShouldBe("CMDDATA-22093");

    [Theory]
    [InlineData(0L)]
    [InlineData(-1L)]
    public void AStageThatStatesNoRowsAnswersItsOwnCode(long expected) =>
        CodeOf(new SoftDeleteOptions("IsDeleted", SoftDeleteModes.AbsentFromStage) { AbsentFromStage = Staged(expected), FlagValue = true })
            .ShouldBe("CMDDATA-22094");

    [Fact]
    public void AMarkerMatchesSoftDeleteWithNoMarkerAnswersItsOwnCode() =>
        CodeOf(new SoftDeleteOptions("IsDeleted", SoftDeleteModes.MarkerMatches) { FlagValue = true }).ShouldBe("CMDDATA-22095");

    [Fact]
    public void AMarkerWithNoValueAnswersTheSameCode() =>
        CodeOf(new SoftDeleteOptions("IsDeleted", SoftDeleteModes.MarkerMatches) { Marker = new SoftDeleteMarker("Status", null!), FlagValue = true })
            .ShouldBe("CMDDATA-22095");
}
