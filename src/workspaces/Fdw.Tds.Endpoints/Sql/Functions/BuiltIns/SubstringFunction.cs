using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Tds.Endpoints.Sql.Functions.BuiltIns;

/// <summary>
/// SUBSTRING(text, start, length): the characters from a 1-based start; a start before 1 still counts toward the length, as SQL Server counts it.
/// </summary>
[TypeOption(typeof(SqlScalarFunctions), "Substring", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class SubstringFunction : SqlScalarFunctionBase
{
    /// <summary>Initializes a new instance of the <see cref="SubstringFunction"/> class.</summary>
    public SubstringFunction()
        : base(name: "Substring", sqlName: "SUBSTRING", fewestArguments: 3, mostArguments: 3)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override Result<object?> Run(SqlFunctionCall call)
    {
        var text = call.Text(0);
        var start = call.Whole(1);
        var length = call.Whole(2);
        if (!text.HasSucceeded(out var textValue) || !start.HasSucceeded(out var startValue) || !length.HasSucceeded(out var lengthValue))
            return FirstFailure.Of(text, start, length);

        if (textValue is null || startValue is not { } from || lengthValue is not { } count)
            return SqlFunctionCall.Ok(null);

        return TextFunctions.Substring(call, textValue, from, count);
    }
}
