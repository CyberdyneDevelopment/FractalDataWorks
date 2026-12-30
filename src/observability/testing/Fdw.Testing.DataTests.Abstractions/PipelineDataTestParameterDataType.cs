using Fdw.Collections.Attributes;
using Fdw.MessageLogging;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The <c>pipeline</c> data type: the name of a pipeline, in double quotes. Read as a name; the run resolves it.</summary>
[TypeOption(typeof(DataTestParameterDataTypes), "pipeline")]
public sealed class PipelineDataTestParameterDataType : DataTestParameterDataTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="PipelineDataTestParameterDataType"/> class.</summary>
    public PipelineDataTestParameterDataType() : base("pipeline") { }

    /// <inheritdoc />
    public override bool CanCapture(string candidate) => DataTestQuotedValue.CanCapture(candidate);

    /// <inheritdoc />
    [ReturnsResultCodeRange(21005, 21006)]
    public override Result<object> ReadText(string parameter, string text, ILogger logger)
        => DataTestQuotedValue.Read(parameter, text, mayBeEmpty: false, logger.ForOwner<PipelineDataTestParameterDataType>());
}
