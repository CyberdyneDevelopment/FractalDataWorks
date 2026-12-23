using System;
using System.Linq;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Testing.DataTests.Abstractions.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The <c>fields</c> data type: one field or several in double quotes, a comma between them, as <c>"OrderId, Line"</c>.</summary>
[TypeOption(typeof(DataTestParameterDataTypes), "fields")]
public sealed class FieldsDataTestParameterDataType : DataTestParameterDataTypeBase
{
    /// <summary>What stands between two fields.</summary>
    public const char Separator = ',';

    /// <summary>Initializes a new instance of the <see cref="FieldsDataTestParameterDataType"/> class.</summary>
    public FieldsDataTestParameterDataType() : base("fields") { }

    /// <inheritdoc />
    public override bool CanCapture(string candidate) => DataTestQuotedValue.CanCapture(candidate);

    /// <inheritdoc />
    public override IGenericResult<object> ReadText(string parameter, string text, ILogger logger)
    {
        var read = DataTestQuotedValue.Read(parameter, text, mayBeEmpty: false, logger);
        if (read.IsFailure) return read;

        string[] fields = [.. ((string)read.Value!).Split(Separator).Select(field => field.Trim())];
        return Array.Exists(fields, field => field.Length == 0)
            ? GenericResult<object>.Failure(DataTestGrammarLog.FieldEmpty(logger, parameter, text))
            : GenericResult<object>.Success(fields);
    }
}
