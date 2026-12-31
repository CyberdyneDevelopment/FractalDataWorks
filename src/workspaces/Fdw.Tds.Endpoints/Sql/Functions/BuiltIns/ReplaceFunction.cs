using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Tds.Endpoints.Sql.Functions.BuiltIns;

/// <summary>
/// REPLACE(text, find, with): the text with every occurrence of find replaced, matched without case as the collation compares.
/// </summary>
[TypeOption(typeof(SqlScalarFunctions), "Replace", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class ReplaceFunction : SqlScalarFunctionBase
{
    /// <summary>Initializes a new instance of the <see cref="ReplaceFunction"/> class.</summary>
    public ReplaceFunction()
        : base(name: "Replace", sqlName: "REPLACE", fewestArguments: 3, mostArguments: 3)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override Result<object?> Run(SqlFunctionCall call)
    {
        var text = call.Text(0);
        var find = call.Text(1);
        var with = call.Text(2);
        if (!text.HasSucceeded(out var textValue) || !find.HasSucceeded(out var findValue) || !with.HasSucceeded(out var withValue))
            return FirstFailure.Of(text, find, with);

        if (textValue is null || findValue is null || withValue is null)
            return SqlFunctionCall.Ok(null);

        return SqlFunctionCall.Ok(findValue.Length == 0 ? textValue : textValue.Replace(findValue, withValue, StringComparison.OrdinalIgnoreCase));
    }
}
