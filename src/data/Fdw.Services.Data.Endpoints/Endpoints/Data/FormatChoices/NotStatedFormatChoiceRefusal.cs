using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Data.RowSources.Abstractions.Logging;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Data.Endpoints.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>The request leaves out a choice the format needs.</summary>
[TypeOption(typeof(FormatChoiceRefusals), "NotStated", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class NotStatedFormatChoiceRefusal : FormatChoiceRefusalBase
{
    /// <summary>Initializes a new instance of the <see cref="NotStatedFormatChoiceRefusal"/> class.</summary>
    public NotStatedFormatChoiceRefusal()
        : base("NotStated", RowSourceLog<NotStatedFormatChoiceRefusal>.FormatChoiceNotStatedId)
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes(20002)]
    public override Result<RowWriterOptions> Refuse(ILogger logger, string resource, string format, string reason) =>
        Failure.From(StreamRecordsEndpointLog<NotStatedFormatChoiceRefusal>.StreamRecordsFormatChoiceNotStated(logger.ForOwner<NotStatedFormatChoiceRefusal>(), resource, format, reason));
}
