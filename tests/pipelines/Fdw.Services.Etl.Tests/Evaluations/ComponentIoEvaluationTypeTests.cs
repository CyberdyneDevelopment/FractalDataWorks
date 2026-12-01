using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Services.Etl.Evaluations;

namespace Fdw.Services.Etl.Tests.Evaluations;

/// <summary>Tests for the evaluation type of a component's input and output (FDW-3865): the type is in EvaluationTypes and reports the four figures with their types.</summary>
public sealed class ComponentIoEvaluationTypeTests
{

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void TheTypeReportsRowsInRowsOutRejectedAsCountsAndRunTimeAsATimeSpan()
    {
        var fields = new ComponentIoEvaluationType().Fields.ToDictionary(field => field.Name, field => field.ValueType);

        fields.ShouldBe(new Dictionary<string, Type>
        {
            ["rowsIn"] = typeof(long),
            ["rowsOut"] = typeof(long),
            ["rejected"] = typeof(long),
            ["runTime"] = typeof(TimeSpan),
            ["resultCode"] = typeof(string),
        });
    }
}
