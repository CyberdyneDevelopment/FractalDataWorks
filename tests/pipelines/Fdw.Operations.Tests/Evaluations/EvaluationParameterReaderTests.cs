using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Configuration;
using Fdw.Operations.Evaluations;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Operations.Abstractions.Results;

namespace Fdw.Operations.Tests.Evaluations;

/// <summary>Tests for reading an evaluation's parameters (FDW-3935): they are checked against what the type declares and refused, not repaired, when they do not fit.</summary>
public sealed class EvaluationParameterReaderTests
{
    private sealed class RangeType : EvaluationTypeBase
    {
        public RangeType() : base("TestRange", "A range check in a test.")
        {
        }

        public override string SubjectKind => "DataSet";

        public override IReadOnlyList<EvaluationField> Fields { get; } = [new("violations", typeof(long), "rows", "Rows outside the range.")];

        public override IReadOnlyList<EvaluationParameterDeclaration> Parameters { get; } =
        [
            new("FieldName", typeof(string), true, false, "The field read."),
            new("MinValue", typeof(double), false, false, "The lowest allowed value."),
            new("AllowedValues", typeof(string), false, true, "The allowed values."),
        ];
    }

    private static EvaluationParameterConfiguration Row(string name, string? value, string dataType, int ordinal = 1) =>
        new() { Id = Guid.NewGuid(), Name = name, Value = value, DataType = dataType, Ordinal = ordinal };

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void StatedParametersAreReadTypedAndAListKeepsItsOrder()
    {
        var read = EvaluationParameterReader.From(new RangeType(), "T", [Row("FieldName", "Age", "String"), Row("MinValue", "1.5", "Double"), Row("AllowedValues", "b", "String", 2), Row("AllowedValues", "a", "String", 1)], NullLogger.Instance);

        read.IsSuccess.ShouldBeTrue();
        read.Value!["FieldName"].ShouldBe("Age");
        read.Value["MinValue"].ShouldBe(1.5);
        read.Value["AllowedValues"].ShouldBe(new List<object?> { "a", "b" });
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void AParameterTheTypeDoesNotDeclareIsRefused()
    {
        EvaluationParameterReader.From(new RangeType(), "T", [Row("FieldName", "Age", "String"), Row("Nope", "1", "Int64")], NullLogger.Instance).IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void ARequiredParameterThatIsMissingIsRefused()
    {
        EvaluationParameterReader.From(new RangeType(), "T", [Row("MinValue", "1", "Double")], NullLogger.Instance).IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void AValueOfTheWrongTypeOrMissingOrStatedTwiceIsRefused()
    {
        EvaluationParameterReader.From(new RangeType(), "T", [Row("FieldName", "Age", "String"), Row("MinValue", "low", "Double")], NullLogger.Instance).IsFailure.ShouldBeTrue();
        EvaluationParameterReader.From(new RangeType(), "T", [Row("FieldName", "Age", "Int64")], NullLogger.Instance).IsFailure.ShouldBeTrue();
        EvaluationParameterReader.From(new RangeType(), "T", [Row("FieldName", null, "String")], NullLogger.Instance).IsFailure.ShouldBeTrue();
        EvaluationParameterReader.From(new RangeType(), "T", [Row("FieldName", "a", "String", 1), Row("FieldName", "b", "String", 2)], NullLogger.Instance).IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void ATypeThatDeclaresNoParameterAcceptsNone()
    {
        EvaluationTypes.ByName("ServerWaits").Parameters.ShouldBeEmpty();
        EvaluationParameterReader.From(EvaluationTypes.ByName("ServerWaits"), "T", [], NullLogger.Instance).Value.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Logging")]
    public void ARefusedParameterWritesItsLine()
    {
        var logger = new CapturingLogger();

        EvaluationParameterReader.From(new RangeType(), "T", [Row("Nope", "x", "String")], logger).IsFailure.ShouldBeTrue();

        logger.Entries.ShouldHaveSingleItem().Event.Name.ShouldBe(OperationsResultCodes.ByName("EvaluationParameterInvalid").Code);
    }
}
