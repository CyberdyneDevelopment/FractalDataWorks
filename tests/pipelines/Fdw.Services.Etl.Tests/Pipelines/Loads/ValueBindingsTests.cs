using Fdw.Commands.Data.ValueSources;
using Fdw.Services.Etl.Pipelines.Loads;
using Fdw.Services.Etl.Pipelines.Loads.ValueSources;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Etl.Abstractions.OptionTypes;

namespace Fdw.Services.Etl.Tests.Pipelines.Loads;

/// <summary>
/// Tests for <see cref="ValueBindings"/> and the value source factories (FDW-1109): a configuration row becomes the
/// command layer's value source, and only the kinds the engine can put in a row are put there.
/// </summary>
public sealed class ValueBindingsTests
{
    private static PipelineLoadValueSourceConfiguration Constant(string column, string value, string type) =>
        new() { Name = column, ColumnName = column, SourceKind = "Constant", ConstantValue = value, ConstantDataType = type };

    private static PipelineLoadValueSourceConfiguration Stamp(string column) =>
        new() { Name = column, ColumnName = column, SourceKind = "CurrentTimestamp" };

    private static PipelineLoadValueSourceConfiguration Sequence(string column) =>
        new()
        {
            Name = column,
            ColumnName = column,
            SourceKind = "NextSequenceValue",
            SequenceName = "OrderNumbers",
            SequenceSchema = "seq",
            SequenceDatabase = "Other",
            SequenceOrderColumns =
            [
                new PipelineLoadColumnConfiguration { Name = "b", Role = "SequenceOrder", ColumnName = "Created", Ordinal = 1 },
                new PipelineLoadColumnConfiguration { Name = "a", Role = "SequenceOrder", ColumnName = "Region", Ordinal = 0 },
            ],
        };

    private static PipelineLoadValueSourceConfiguration Uuid(string column) =>
        new() { Name = column, ColumnName = column, SourceKind = "UuidV7" };

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void BuildMakesTheCommandLayersValueSourceOfEachKindInOrder()
    {
        // Act
        var result = ValueBindings.Build(
            [Constant("Batch", "7", "Int64"), Stamp("LoadedAt"), Sequence("Number")], "test", NullLogger<ValueBindingsTests>.Instance);

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        var bindings = resultValue!;
        bindings.Select(b => b.Column).ShouldBe(new[] { "Batch", "LoadedAt", "Number" });
        bindings[0].Source.ShouldBeOfType<ConstantValueSource>().Value.ShouldBe(7L);
        bindings[1].Source.ShouldBeOfType<CurrentTimestampValueSource>();
        var sequence = bindings[2].Source.ShouldBeOfType<NextSequenceValueSource>();
        sequence.SequenceName.ShouldBe("OrderNumbers");
        sequence.Schema.ShouldBe("seq");
        sequence.Database.ShouldBe("Other");
        sequence.OrderBy.ShouldBe(new[] { "Region", "Created" });
    }

    [Theory]
    [InlineData("Int64", "ten")]
    [InlineData("Bool", "maybe")]
    [InlineData("DateTimeOffset", "soon")]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void BuildRefusesAConstantThatIsNotAValueOfItsType(string type, string value)
    {
        // Act
        var result = ValueBindings.Build([Constant("Batch", value, type)], "load step 'x'", NullLogger<ValueBindingsTests>.Instance);

        // Assert
        result.IsSuccess.ShouldBeFalse();
        result.Messages[^1].Code.ShouldBe("PIPELINERUN-20211");
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("Batch");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void BuildRefusesAKindThatNoFactoryBuilds()
    {
        // Act
        var result = ValueBindings.Build(
            [new PipelineLoadValueSourceConfiguration { Name = "x", ColumnName = "X", SourceKind = "Telepathy" }], "test", NullLogger<ValueBindingsTests>.Instance);

        // Assert
        result.IsSuccess.ShouldBeFalse();
        result.Messages[^1].Code.ShouldBe("PIPELINERUN-20212");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void RowValuesGivesAConstantItsValueAndATimestampTheMomentTheLoadBegan()
    {
        // Arrange
        var bindings = ValueBindings.Build([Constant("Batch", "7", "Int64"), Stamp("LoadedAt")], "test", NullLogger<ValueBindingsTests>.Instance).ShouldHaveSucceeded()!;
        var now = new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero);

        // Act
        var result = ValueBindings.RowValues(bindings, "test", "Insert", replacesRows: false, now, NullLogger<ValueBindingsTests>.Instance);

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.Select(p => (p.Key, p.Value())).ShouldBe(new[] { ("Batch", (object?)7L), ("LoadedAt", now) });
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void RowValuesRefusesAKindTheDatabaseMustSupplySetBased()
    {
        // Arrange
        var source = Sequence("Number");
        var bindings = ValueBindings.Build([source], "test", NullLogger<ValueBindingsTests>.Instance).ShouldHaveSucceeded()!;

        // Act
        var result = ValueBindings.RowValues(bindings, "load step 'x'", "Insert", replacesRows: false, DateTimeOffset.UtcNow, NullLogger<ValueBindingsTests>.Instance);

        // Assert
        result.IsSuccess.ShouldBeFalse();
        result.Messages[^1].Code.ShouldBe("PIPELINERUN-20213");
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("Insert");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void BuildMakesAUuidV7ValueSourceThatStatesNothingElse()
    {
        // Act
        var result = ValueBindings.Build([Uuid("PublicId")], "test", NullLogger<ValueBindingsTests>.Instance);

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.Single().Column.ShouldBe("PublicId");
        resultValue!.Single().Source.ShouldBeOfType<UuidV7ValueSource>().Kind.ShouldBe("UuidV7");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void RowValuesGivesAUuidV7ProducerThatMintsANewVersionSevenGuidForEachCall()
    {
        // Arrange
        var bindings = ValueBindings.Build([Uuid("PublicId")], "test", NullLogger<ValueBindingsTests>.Instance).ShouldHaveSucceeded()!;

        // Act
        var result = ValueBindings.RowValues(bindings, "test", "Insert", replacesRows: false, DateTimeOffset.UtcNow, NullLogger<ValueBindingsTests>.Instance);

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        var produce = resultValue!.Single().Value;
        var ids = Enumerable.Range(0, 200).Select(_ => produce().ShouldBeOfType<Guid>()).ToList();
        ids.Distinct().Count().ShouldBe(200);
        ids.ShouldAllBe(id => id.Version == 7);
        ids.ShouldAllBe(id => id != Guid.Empty);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void RowValuesRefusesAUuidV7ForALoadThatReplacesRowsThatExist()
    {
        // Arrange
        var bindings = ValueBindings.Build([Uuid("PublicId")], "test", NullLogger<ValueBindingsTests>.Instance).ShouldHaveSucceeded()!;

        // Act
        var result = ValueBindings.RowValues(bindings, "load step 'x'", "Update", replacesRows: true, DateTimeOffset.UtcNow, NullLogger<ValueBindingsTests>.Instance);

        // Assert
        result.IsSuccess.ShouldBeFalse();
        result.Messages[^1].Code.ShouldBe("PIPELINERUN-20213");
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("PublicId");
        result.CurrentMessage.ShouldContain("UuidV7");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void OnlyAUuidV7FactoryIsInsertOnly()
    {
        foreach (var factory in ValueSourceFactories.All())
        {
            factory.InsertOnly.ShouldBe(factory.Name == "UuidV7", factory.Name);
        }
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void EveryValueSourceKindHasAFactoryOfTheSameName()
    {
        foreach (var kind in ValueSourceKinds.All())
        {
            ReferenceEquals(ValueSourceFactories.ByName(kind.Name), ValueSourceFactories.NotFound).ShouldBeFalse($"no factory for value source kind {kind.Name}");
        }
    }
}
