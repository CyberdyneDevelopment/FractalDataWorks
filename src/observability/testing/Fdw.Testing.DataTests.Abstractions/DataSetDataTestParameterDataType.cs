using Fdw.Collections.Attributes;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The <c>dataSet</c> data type: the name of a data set, in double quotes. Read as a name; the run resolves it.</summary>
[TypeOption(typeof(DataTestParameterDataTypes), "dataSet")]
public sealed class DataSetDataTestParameterDataType : DataTestParameterDataTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="DataSetDataTestParameterDataType"/> class.</summary>
    public DataSetDataTestParameterDataType() : base("dataSet") { }

    /// <inheritdoc />
    public override bool CanCapture(string candidate) => DataTestQuotedValue.CanCapture(candidate);

    /// <inheritdoc />
    public override IGenericResult<object> ReadText(string parameter, string text, ILogger logger)
        => DataTestQuotedValue.Read(parameter, text, mayBeEmpty: false, logger);
}
