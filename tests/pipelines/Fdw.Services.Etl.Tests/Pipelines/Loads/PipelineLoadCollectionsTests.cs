using Fdw.Commands.Data.SoftDeletes;
using Fdw.Services.Etl.Abstractions.OptionTypes;

namespace Fdw.Services.Etl.Tests.Pipelines.Loads;

/// <summary>
/// Tests for the vocabularies a pipeline's load configuration is validated against (FDW-1108). Each option states
/// the rules it carries as flags, so the validator never branches on an option's name.
/// </summary>
public sealed class PipelineLoadCollectionsTests
{
    [Theory]
    [InlineData("Insert", false, false, true, false, false, true)]
    [InlineData("Upsert", true, true, true, true, true, true)]
    [InlineData("Update", true, false, true, false, true, true)]
    [InlineData("Delete", true, false, false, false, true, true)]
    [InlineData("Truncate", false, false, false, false, false, false)]
    public void LoadStepKindStatesWhichOptionsItTakes(
        string name, bool keys, bool compares, bool writes, bool versioning, bool softDelete, bool rows)
    {
        // Act
        var kind = LoadStepKinds.ByName(name);

        // Assert
        ReferenceEquals(kind, LoadStepKinds.NotFound).ShouldBeFalse();
        kind.UsesKeyColumns.ShouldBe(keys);
        kind.UsesCompareColumns.ShouldBe(compares);
        kind.UsesWriteColumns.ShouldBe(writes);
        kind.AllowsVersioning.ShouldBe(versioning);
        kind.AllowsSoftDelete.ShouldBe(softDelete);
        kind.UsesRows.ShouldBe(rows);
    }

    [Theory]
    [InlineData("NextSequenceValue", true, true, false, false)]
    [InlineData("CurrentTimestamp", false, false, false, false)]
    [InlineData("Constant", false, false, true, false)]
    [InlineData("UuidV7", false, false, false, true)]
    public void ValueSourceKindStatesWhatItNeeds(
        string name, bool sequenceName, bool sequenceOrder, bool constant, bool guidColumn)
    {
        // Act
        var kind = ValueSourceKinds.ByName(name);

        // Assert
        ReferenceEquals(kind, ValueSourceKinds.NotFound).ShouldBeFalse();
        kind.RequiresSequenceName.ShouldBe(sequenceName);
        kind.RequiresSequenceOrder.ShouldBe(sequenceOrder);
        kind.RequiresConstant.ShouldBe(constant);
        kind.RequiresGuidColumn.ShouldBe(guidColumn);
    }
}
