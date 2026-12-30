using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Tds.Endpoints.Sql.Functions.BuiltIns;

/// <summary>
/// OBJECT_ID(name[, type]): the id of a table the caller may read; NULL for anything else.
/// </summary>
[TypeOption(typeof(SqlScalarFunctions), "ObjectId", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class ObjectIdFunction : SqlScalarFunctionBase
{
    /// <summary>Initializes a new instance of the <see cref="ObjectIdFunction"/> class.</summary>
    public ObjectIdFunction()
        : base(name: "ObjectId", sqlName: "OBJECT_ID", fewestArguments: 1, mostArguments: 2)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override Result<object?> Run(SqlFunctionCall call)
    {
        var name = call.Text(0);
        if (!name.HasSucceeded(out var nameValue))
            return name.PassUp<object?>();

        var type = call.Arguments.Count > 1 ? call.Text(1) : Result<string?>.NoValue();
        if (!type.HasSucceeded(out var typeValue))
            return type.PassUp<object?>();

        return CatalogLookup.ObjectId(call, nameValue, typeValue);
    }
}
