using System.Collections.Generic;
using System.Linq;

namespace Fdw.Operations.Evaluations;

/// <summary>Reads a stored value back from its text and data type (FDW-3935): the one reader for a criteria condition and an evaluation parameter.</summary>
internal static class EvaluationValueText
{
    // The data types Read understands, for a validator that refuses a row naming any other: the names of EvaluationDataTypes.
    public static IReadOnlyList<string> DataTypes => [.. EvaluationDataTypes.All().Select(type => type.Name)];

    public static object? Read(string dataType, string text) => EvaluationDataTypes.ByName(dataType).Read(text);
}
