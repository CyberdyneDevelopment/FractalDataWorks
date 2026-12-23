using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Testing.Results.Abstractions;
using Fdw.Testing.Results.Abstractions.ResultFormatOptions;
using Fdw.Testing.Results.Reading;
using Microsoft.Extensions.Logging;

namespace Fdw.Testing.Results.ResultFormatOptions;

/// <summary>Cucumber Messages: NDJSON, one envelope a line, as Reqnroll's formatter and every Cucumber implementation write it.</summary>
[TypeOption(typeof(ResultFormats), "CucumberMessages")]
[ExcludeFromCodeCoverage]
public sealed class CucumberMessagesResultFormat : ResultFormatBase
{
    /// <summary>Initializes a new instance of the <see cref="CucumberMessagesResultFormat"/> class.</summary>
    public CucumberMessagesResultFormat()
        : base("CucumberMessages", "cucumber-messages")
    {
    }

    /// <inheritdoc />
    public override IGenericResult<RunReading> Read(string content, ILogger logger) => CucumberMessagesReader.Read(content, Wording, logger);
}
