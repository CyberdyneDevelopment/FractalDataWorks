using Fdw.Results;
using Fdw.Services.Etl.Abstractions.OptionTypes;
using Fdw.Services.Etl.Pipelines.Loads;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Tests.Pipelines.Loads;

/// <summary>
/// Tests for <see cref="PipelineLoadValidator"/> (FDW-1108): a load row that is incomplete or contradicts itself is
/// refused with a reason, and nothing is filled in on the caller's behalf. The tests run the checks a graph's
/// destination component runs on its row: column lists, versioning, soft delete and value sources.
/// </summary>
public sealed class PipelineLoadValidatorTests
{
    private const string Owner = "load step 'step'";

    // The checks a graph's destination component runs on its row (DestinationOptions), in the same order, for the kind the row states.
    private static Result Check(PipelineLoadStepConfiguration step)
    {
        var kind = LoadStepKinds.ByName(step.Kind.ShouldNotBeNull());
        var columns = PipelineLoadValidator.ValidateColumnLists(Owner, step, kind, kind.Name, NullLogger<PipelineLoadValidatorTests>.Instance);
        if (columns.IsFailure)
            return columns;
        var versioning = PipelineLoadValidator.ValidateVersioning(Owner, step, kind, kind.Name, NullLogger<PipelineLoadValidatorTests>.Instance);
        if (versioning.IsFailure)
            return versioning;
        var softDelete = PipelineLoadValidator.ValidateSoftDelete(Owner, step, kind, kind.Name, NullLogger<PipelineLoadValidatorTests>.Instance);
        return softDelete.IsFailure
            ? softDelete
            : PipelineLoadValidator.ValidateValueSources(Owner, step, NullLogger<PipelineLoadValidatorTests>.Instance);
    }

    private static PipelineLoadColumnConfiguration Column(string role, string column, int ordinal = 0) =>
        new() { Name = column, Role = role, ColumnName = column, Ordinal = ordinal };

    private static PipelineLoadStepConfiguration Step(string kind, int order = 1, string name = "step")
    {
        var step = new PipelineLoadStepConfiguration { Phase = "Load", Name = name, StepOrder = order, Kind = kind, DestinationDataSet = "Orders", IsEnabled = true };
        switch (kind)
        {
            case "Insert":
                step.Columns = [Column("Write", "Name")];
                break;
            case "Upsert":
            case "Update":
                step.Columns = [Column("Key", "Id"), Column("Write", "Name")];
                break;
            case "Delete":
                step.Columns = [Column("Key", "Id")];
                break;
        }

        return step;
    }

    private static PipelineLoadValueSourceConfiguration Source(string kind, string column = "Target") =>
        new() { Name = column, ColumnName = column, SourceKind = kind };

    private static void Fails(Result result, string reason)
    {
        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull();
        result.CurrentMessage.ShouldContain(reason);
    }

    // FDW-7335: each soft-delete and stage refusal answers the code of its own reason, as its last message.
    private static void FailsWith(Result result, string code)
    {
        result.IsFailure.ShouldBeTrue();
        result.Messages[^1].Code.ShouldBe(code);
    }

    // An absent-from-source soft delete into a database: the load row of a graph destination that stages its keys (FDW-4956).
    private static PipelineLoadStepConfiguration Staging()
    {
        var step = Step("Delete");
        step.SoftDeleteMode = "AbsentFromSource";
        step.DeletedFlagColumn = "IsDeleted";
        step.DeletedFlagValue = true;
        step.StageContainer = "OrdersStage";
        step.StageKeyColumn = "StageKey";
        step.SweepRejectedRowsRule = "Refuse";
        return step;
    }

    private static Result Stage(PipelineLoadStepConfiguration step, bool stagesKeys) =>
        PipelineLoadValidator.ValidateStage(Owner, step, stagesKeys, NullLogger<PipelineLoadValidatorTests>.Instance);

    // ---- a load row of each kind

    [Theory]
    [InlineData("Insert")]
    [InlineData("Upsert")]
    [InlineData("Update")]
    [InlineData("Delete")]
    [InlineData("Truncate")]
    public void EveryKindIsValidWithItsOwnOptions(string kind) => Check(Step(kind)).IsSuccess.ShouldBeTrue();

    // ---- what each kind takes

    [Fact]
    public void ATruncateRefusesWriteColumns()
    {
        var step = Step("Truncate");
        step.Columns = [Column("Write", "Name")];
        Fails(Check(step), "which Truncate does not use");
    }

    [Fact]
    public void ADeleteRefusesWriteColumns()
    {
        var step = Step("Delete");
        step.Columns = [Column("Key", "Id"), Column("Write", "Name")];
        Fails(Check(step), "which Delete does not use");
    }

    [Fact]
    public void AnInsertRefusesKeyColumns()
    {
        var step = Step("Insert");
        step.Columns = [Column("Key", "Id"), Column("Write", "Name")];
        Fails(Check(step), "which Insert does not use");
    }

    [Fact]
    public void AnUpdateNeedsKeyColumns()
    {
        var step = Step("Update");
        step.Columns = [Column("Write", "Name")];
        Fails(Check(step), "key columns is needed");
    }

    [Fact]
    public void AnUpdateRefusesVersioning()
    {
        var step = Step("Update");
        step.EffectiveFromColumn = "ValidFrom";
        step.EffectiveToColumn = "ValidTo";
        Fails(Check(step), "versioning is stated, which Update does not use");
    }

    [Fact]
    public void ADeleteMayBeASoftDeleteByMarker()
    {
        var step = Step("Delete");
        step.SoftDeleteMode = "MarkerMatches";
        step.DeletedFlagColumn = "IsDeleted";
        step.DeletedFlagValue = true;
        step.SoftDeleteMarkerColumn = "Status";
        step.SoftDeleteMarkerValue = "Closed";
        Check(step).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void AnInsertRefusesASoftDelete()
    {
        var step = Step("Insert");
        step.SoftDeleteMode = "AbsentFromSource";
        step.DeletedFlagColumn = "IsDeleted";
        step.DeletedFlagValue = true;
        Fails(Check(step), "which Insert does not use");
    }

    // ---- column lists

    [Fact]
    public void AColumnWithAnUnknownRoleIsRefused()
    {
        var step = Step("Delete");
        step.Columns = [Column("Index", "Id")];
        Fails(Check(step), "not a load column role");
    }

    [Fact]
    public void ASequenceOrderColumnDoesNotBelongOnAStep()
    {
        var step = Step("Delete");
        step.Columns = [Column("Key", "Id"), Column("SequenceOrder", "CreatedAt")];
        Fails(Check(step), "is not valid there");
    }

    [Fact]
    public void AColumnNeedsAName()
    {
        var step = Step("Delete");
        step.Columns = [Column("Key", " ")];
        Fails(Check(step), "has no column name");
    }

    [Fact]
    public void TwoColumnsOfOneRoleCannotShareAnOrdinal()
    {
        var step = Step("Delete");
        step.Columns = [Column("Key", "Id", 0), Column("Key", "Region", 0)];
        Fails(Check(step), "at ordinal 0");
    }

    [Fact]
    public void ACompositeKeyWithDistinctOrdinalsIsValid()
    {
        var step = Step("Delete");
        step.Columns = [Column("Key", "Id", 0), Column("Key", "Region", 1)];
        Check(step).IsSuccess.ShouldBeTrue();
    }

    // ---- versioning, insert-only rule, soft delete

    [Fact]
    public void VersioningNeedsBothColumns()
    {
        var load = Step("Upsert");
        load.EffectiveFromColumn = "ValidFrom";
        Fails(Check(load), "EffectiveToColumn");
    }

    [Fact]
    public void ACurrentFlagColumnNeedsVersioning()
    {
        var load = Step("Upsert");
        load.CurrentFlagColumn = "IsCurrent";
        Fails(Check(load), "EffectiveFromColumn");
    }

    [Fact]
    public void AnInsertOnlyRuleNeedsVersioning()
    {
        var load = Step("Upsert");
        load.InsertOnlyRuleColumn = "Source";
        load.InsertOnlyRuleValue = "Manual";
        Fails(Check(load), "EffectiveFromColumn");
    }

    [Fact]
    public void AnInsertOnlyRuleNeedsItsValue()
    {
        var load = Step("Upsert");
        load.EffectiveFromColumn = "ValidFrom";
        load.EffectiveToColumn = "ValidTo";
        load.InsertOnlyRuleColumn = "Source";
        Fails(Check(load), "InsertOnlyRuleValue");
    }

    [Fact]
    public void ASoftDeleteFlagWithoutAModeIsRefused()
    {
        var step = Step("Delete");
        step.DeletedFlagColumn = "IsDeleted";
        step.DeletedFlagValue = true;
        FailsWith(Check(step), "PIPELINELOAD-20037");
        Check(step).CurrentMessage.ShouldNotBeNull().ShouldContain(Owner);
    }

    [Fact]
    public void ASoftDeleteModeThatDoesNotExistIsRefused()
    {
        var step = Step("Delete");
        step.SoftDeleteMode = "Never";
        step.DeletedFlagColumn = "IsDeleted";
        step.DeletedFlagValue = true;
        Fails(Check(step), "not a soft delete mode");
    }

    [Fact]
    public void ASoftDeleteNeedsItsFlagColumn()
    {
        var step = Step("Delete");
        step.SoftDeleteMode = "AbsentFromSource";
        // FDW-6952's own message for the reason, passed up whole.
        FailsWith(Check(step), "CMDDATA-22080");
        Check(step).Messages.Count.ShouldBe(1);
    }

    [Fact]
    public void ASoftDeleteNeedsTheValueItSetsItsFlagColumnTo()
    {
        var step = Step("Delete");
        step.SoftDeleteMode = "AbsentFromSource";
        step.DeletedFlagColumn = "IsDeleted";
        FailsWith(Check(step), "PIPELINELOAD-20038");
    }

    [Fact]
    public void AMarkerMatchesSoftDeleteNeedsItsMarker()
    {
        var step = Step("Delete");
        step.SoftDeleteMode = "MarkerMatches";
        step.DeletedFlagColumn = "IsDeleted";
        step.DeletedFlagValue = true;
        FailsWith(Check(step), "CMDDATA-22095");
        Check(step).Messages.Count.ShouldBe(1);
    }

    [Fact]
    public void AnAbsentFromSourceSoftDeleteRefusesAMarker()
    {
        var step = Step("Delete");
        step.SoftDeleteMode = "AbsentFromSource";
        step.DeletedFlagColumn = "IsDeleted";
        step.DeletedFlagValue = true;
        step.SoftDeleteMarkerColumn = "Status";
        step.SoftDeleteMarkerValue = "Closed";
        FailsWith(Check(step), "CMDDATA-22083");
        Check(step).Messages.Count.ShouldBe(1);
    }

    [Fact]
    public void AFilterMatchesSoftDeleteRefusesAMarker()
    {
        var step = Step("Delete");
        step.SoftDeleteMode = "FilterMatches";
        step.DeletedFlagColumn = "IsDeleted";
        step.DeletedFlagValue = true;
        step.SoftDeleteMarkerColumn = "Status";
        step.SoftDeleteMarkerValue = "Closed";
        FailsWith(Check(step), "CMDDATA-22083");
    }

    [Fact]
    public void ALoadThatStatesAbsentFromStageIsRefused()
    {
        var step = Step("Delete");
        step.SoftDeleteMode = "AbsentFromStage";
        step.DeletedFlagColumn = "IsDeleted";
        step.DeletedFlagValue = true;
        FailsWith(Check(step), "PIPELINELOAD-20039");
    }

    // ---- the stage of a load that stages its keys (FDW-4956)

    [Fact]
    public void ALoadThatStagesItsKeysIsValidWithItsWholeStage() => Stage(Staging(), stagesKeys: true).IsSuccess.ShouldBeTrue();

    [Fact]
    public void ALoadThatStagesNothingIsValidWithNoStage()
    {
        var step = Staging();
        step.StageContainer = null;
        step.StageKeyColumn = null;
        step.SweepRejectedRowsRule = null;
        Stage(step, stagesKeys: false).IsSuccess.ShouldBeTrue();
    }

    [Theory]
    [InlineData(nameof(PipelineLoadStepConfiguration.StageContainer))]
    [InlineData(nameof(PipelineLoadStepConfiguration.StageKeyColumn))]
    [InlineData(nameof(PipelineLoadStepConfiguration.SweepRejectedRowsRule))]
    public void ALoadThatStagesNothingRefusesEachStageOption(string stated)
    {
        var step = Staging();
        step.StageContainer = string.Equals(stated, nameof(step.StageContainer), System.StringComparison.Ordinal) ? "OrdersStage" : null;
        step.StageKeyColumn = string.Equals(stated, nameof(step.StageKeyColumn), System.StringComparison.Ordinal) ? "StageKey" : null;
        step.SweepRejectedRowsRule = string.Equals(stated, nameof(step.SweepRejectedRowsRule), System.StringComparison.Ordinal) ? "Refuse" : null;
        FailsWith(Stage(step, stagesKeys: false), "PIPELINELOAD-20040");
    }

    [Fact]
    public void AStageNeedsItsContainer()
    {
        var step = Staging();
        step.StageContainer = " ";
        FailsWith(Stage(step, stagesKeys: true), "PIPELINELOAD-20041");
    }

    [Fact]
    public void AStageNeedsItsStageKeyColumn()
    {
        var step = Staging();
        step.StageKeyColumn = null;
        FailsWith(Stage(step, stagesKeys: true), "PIPELINELOAD-20042");
    }

    [Fact]
    public void AStageNeedsItsRejectedRowsRule()
    {
        var step = Staging();
        step.SweepRejectedRowsRule = null;
        FailsWith(Stage(step, stagesKeys: true), "PIPELINELOAD-20043");
    }

    [Fact]
    public void AStageRejectedRowsRuleMustBeARule()
    {
        var step = Staging();
        step.SweepRejectedRowsRule = "Ignore";
        FailsWith(Stage(step, stagesKeys: true), "PIPELINELOAD-20034");
    }

    [Fact]
    public void ASoftDeleteMarkerNeedsBothParts()
    {
        var step = Step("Delete");
        step.SoftDeleteMode = "MarkerMatches";
        step.DeletedFlagColumn = "IsDeleted";
        step.DeletedFlagValue = true;
        step.SoftDeleteMarkerColumn = "Status";
        Fails(Check(step), "SoftDeleteMarkerValue");
    }

    // ---- value sources

    [Fact]
    public void AStepMaySupplySequenceTimestampAndConstantValueSources()
    {
        var step = Step("Insert");
        var sequence = Source("NextSequenceValue", "Number");
        sequence.SequenceName = "dbo.OrderNumbers";
        sequence.SequenceOrderColumns = [Column("SequenceOrder", "CreatedAt")];
        var constant = Source("Constant", "Origin");
        constant.ConstantValue = "import";
        constant.ConstantDataType = "String";
        step.ValueSources = [sequence, Source("CurrentTimestamp", "LoadedAt"), constant];
        Check(step).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void ASequenceMayBeQualifiedWithASchemaAndADatabase()
    {
        var step = Step("Insert");
        var sequence = Source("NextSequenceValue", "Number");
        sequence.SequenceName = "OrderNumbers";
        sequence.SequenceSchema = "dbo";
        sequence.SequenceDatabase = "Sales";
        sequence.SequenceOrderColumns = [Column("SequenceOrder", "CreatedAt")];
        step.ValueSources = [sequence];
        Check(step).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void ASequenceSchemaOnAConstantIsRefused()
    {
        var step = Step("Insert");
        var source = Source("Constant");
        source.ConstantValue = "1";
        source.ConstantDataType = "Int32";
        source.SequenceSchema = "dbo";
        step.ValueSources = [source];
        Fails(Check(step), "a sequence schema");
    }

    [Fact]
    public void ASequenceDatabaseOnATimestampIsRefused()
    {
        var step = Step("Insert");
        var source = Source("CurrentTimestamp");
        source.SequenceDatabase = "Sales";
        step.ValueSources = [source];
        Fails(Check(step), "a sequence database");
    }

    [Fact]
    public void AColumnValueSourceIsRefusedAsAKindThatIsNotOffered()
    {
        var step = Step("Insert");
        step.ValueSources = [Source("Column")];
        Fails(Check(step), "Column");
    }

    [Fact]
    public void ANextSequenceValueNeedsASequenceName()
    {
        var step = Step("Insert");
        var source = Source("NextSequenceValue");
        source.SequenceOrderColumns = [Column("SequenceOrder", "CreatedAt")];
        step.ValueSources = [source];
        Fails(Check(step), "a sequence name");
    }

    [Fact]
    public void ANextSequenceValueNeedsOrderingColumns()
    {
        var step = Step("Insert");
        var source = Source("NextSequenceValue");
        source.SequenceName = "dbo.OrderNumbers";
        step.ValueSources = [source];
        Fails(Check(step), "sequence ordering columns");
    }

    [Fact]
    public void ASequenceOrderingColumnMustHaveTheSequenceOrderRole()
    {
        var step = Step("Insert");
        var source = Source("NextSequenceValue");
        source.SequenceName = "dbo.OrderNumbers";
        source.SequenceOrderColumns = [Column("Key", "Id")];
        step.ValueSources = [source];
        Fails(Check(step), "is not valid there");
    }

    [Fact]
    public void AConstantNeedsItsValueAndType()
    {
        var step = Step("Insert");
        var source = Source("Constant");
        source.ConstantValue = "1";
        step.ValueSources = [source];
        Fails(Check(step), "a constant value and the type that reads it");
    }

    [Fact]
    public void AConstantTypeMustBeADataType()
    {
        var step = Step("Insert");
        var source = Source("Constant");
        source.ConstantValue = "1";
        source.ConstantDataType = "Telepathy";
        step.ValueSources = [source];
        Fails(Check(step), "not a data type");
    }

    [Fact]
    public void AUuidV7NeedsNothingBeyondItsColumn()
    {
        var step = Step("Insert");
        step.ValueSources = [Source("UuidV7", "PublicId")];
        Check(step).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void AUuidV7RefusesASequenceName()
    {
        var step = Step("Insert");
        var source = Source("UuidV7", "PublicId");
        source.SequenceName = "OrderNumbers";
        step.ValueSources = [source];
        Fails(Check(step), "states a sequence name, which a UuidV7 value source does not use");
    }

    [Fact]
    public void AUuidV7RefusesAConstant()
    {
        var step = Step("Insert");
        var source = Source("UuidV7", "PublicId");
        source.ConstantValue = "1";
        step.ValueSources = [source];
        Fails(Check(step), "states a constant, which a UuidV7 value source does not use");
    }

    [Fact]
    public void ACurrentTimestampRefusesAConstant()
    {
        var step = Step("Insert");
        var source = Source("CurrentTimestamp");
        source.ConstantValue = "1";
        step.ValueSources = [source];
        Fails(Check(step), "states a constant, which a CurrentTimestamp value source does not use");
    }

    [Fact]
    public void AValueSourceKindMustExist()
    {
        var step = Step("Insert");
        step.ValueSources = [Source("Random")];
        Fails(Check(step), "not a value source kind");
    }

    [Fact]
    public void AValueSourceNeedsATargetColumn()
    {
        var step = Step("Insert");
        step.ValueSources = [Source("CurrentTimestamp", " ")];
        Fails(Check(step), "the target column name");
    }

    [Fact]
    public void TwoValueSourcesCannotSupplyTheSameColumn()
    {
        var step = Step("Insert");
        step.ValueSources = [Source("CurrentTimestamp", "LoadedAt"), Source("CurrentTimestamp", "loadedat")];
        Fails(Check(step), "by two value sources");
    }
}
