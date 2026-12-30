using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Tds.Endpoints.Sql.Functions.BuiltIns;

/// <summary>
/// CHARINDEX(find, text[, start]): the 1-based position of find in the text, or 0; matched without case.
/// </summary>
[TypeOption(typeof(SqlScalarFunctions), "CharIndex", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class CharIndexFunction : SqlScalarFunctionBase
{
    /// <summary>Initializes a new instance of the <see cref="CharIndexFunction"/> class.</summary>
    public CharIndexFunction()
        : base(name: "CharIndex", sqlName: "CHARINDEX", fewestArguments: 2, mostArguments: 3)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override Result<object?> Run(SqlFunctionCall call)
    {
        var find = call.Text(0);
        var text = call.Text(1);
        var start = call.Arguments.Count > 2 ? call.Whole(2) : Result<long?>.Succeeded(1);
        if (!find.HasSucceeded(out var findValue) || !text.HasSucceeded(out var textValue) || !start.HasSucceeded(out var startValue))
            return FirstFailure.Of(find, text, start);

        if (findValue is null || textValue is null || startValue is not { } from)
            return SqlFunctionCall.Ok(null);

        return SqlFunctionCall.Ok(TextFunctions.IndexOf(findValue, textValue, from));
    }
}
