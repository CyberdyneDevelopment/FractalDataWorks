using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Services.Connections.Http.Abstractions.Results;

/// <summary>
/// A delete or an update is limited to some rows, by a filter or by soft-delete options, and the protocol's request does not carry that limit: it is
/// refused where it used to be sent to the whole resource (FDW-10328).
/// </summary>
[TypeOption(typeof(HttpResultCodes), "WriteRowsNotSent", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WriteRowsNotSentCode : HttpResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WriteRowsNotSentCode"/> class.</summary>
    public WriteRowsNotSentCode()
        : base(21022, "WriteRowsNotSent",
            ResultSeverities.ByName("Warning"),
            "Protocol '{Protocol}' does not send the {Limit} of the command '{CommandType}' on container '{Container}', so the request would reach the whole resource; nothing was sent",
            isRetryable: false)
    {
    }
}
