using Fdw.Collections.Attributes;
using Fdw.MessageLogging;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The <c>connection</c> data type: the name of a configured connection, in double quotes, so a step can ask for one. Read as a name; the run resolves it through the connection layer, so the connection's type stays out of sight.</summary>
[TypeOption(typeof(DataTestParameterDataTypes), "connection")]
public sealed class ConnectionDataTestParameterDataType : DataTestParameterDataTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="ConnectionDataTestParameterDataType"/> class.</summary>
    public ConnectionDataTestParameterDataType() : base("connection") { }

    /// <inheritdoc />
    public override bool CanCapture(string candidate) => DataTestQuotedValue.CanCapture(candidate);

    /// <inheritdoc />
    [ReturnsResultCodeRange(21005, 21006)]
    public override Result<object> ReadText(string parameter, string text, ILogger logger)
        => DataTestQuotedValue.Read(parameter, text, mayBeEmpty: false, logger.ForOwner<ConnectionDataTestParameterDataType>());
}
