using System.Linq;
using Fdw.Collections.Attributes;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Testing.DataTests.Abstractions.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The <c>address</c> data type: a container's data store, path and name in double quotes, as <c>"Warehouse/dbo/Orders"</c>.</summary>
[TypeOption(typeof(DataTestParameterDataTypes), "address")]
public sealed class AddressDataTestParameterDataType : DataTestParameterDataTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="AddressDataTestParameterDataType"/> class.</summary>
    public AddressDataTestParameterDataType() : base("address") { }

    /// <inheritdoc />
    public override bool CanCapture(string candidate) => DataTestQuotedValue.CanCapture(candidate);

    /// <inheritdoc />
    [ReturnsResultCodes(21013)]
    [ReturnsResultCodeRange(21005, 21006)]
    public override Result<object> ReadText(string parameter, string text, ILogger logger)
    {
        var owned = logger.ForOwner<AddressDataTestParameterDataType>();
        var read = DataTestQuotedValue.Read(parameter, text, mayBeEmpty: false, owned);
        if (!read.HasSucceeded(out var readValue)) return read;

        var parts = ((string)readValue!).Split(DataTestContainerAddress.Separator);
        return parts.Length == 3 && !parts.Any(string.IsNullOrWhiteSpace)
            ? Result<object>.Succeeded(new DataTestContainerAddress(parts[0], parts[1], parts[2]))
            : Failure.From(DataTestGrammarLog<AddressDataTestParameterDataType>.NotAnAddress(owned, parameter, text));
    }
}
