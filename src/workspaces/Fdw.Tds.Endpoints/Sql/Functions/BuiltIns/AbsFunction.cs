using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Tds.Endpoints.Sql.Functions.BuiltIns;

/// <summary>
/// ABS(number): the number without its sign, of the number's own type.
/// </summary>
[TypeOption(typeof(SqlScalarFunctions), "Abs", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class AbsFunction : SqlScalarFunctionBase
{
    /// <summary>Initializes a new instance of the <see cref="AbsFunction"/> class.</summary>
    public AbsFunction()
        : base(name: "Abs", sqlName: "ABS", fewestArguments: 1, mostArguments: 1)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override Result<object?> Run(SqlFunctionCall call)
    {
        var value = call.Value(0);
        if (!value.HasSucceeded(out var valueValue) || valueValue is null)
            return value;

        return NumberFunctions.Map(call, valueValue, Math.Abs, Math.Abs, Math.Abs);
    }
}
