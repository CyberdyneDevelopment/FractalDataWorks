using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Results;

/// <summary>
/// The definition of a cancelled result (FDW-6060, decided on FDW-6051: "Not a failure"): the code 10010 in band 1, which RESULTCODE-CATALOG.md
/// names Cancelled, and the client text and HTTP status a cancelled result is answered with.
/// </summary>
/// <remarks>
/// <para>
/// Why Warning severity: a cancel is not an error (the three codes numbered 10010 before this carried Error and so made a call fail
/// that the catalog calls a non-failure). The result's status says it is cancelled, never this severity, which <c>Success(code)</c> would
/// read as a success; <c>Success</c> refuses this code for that reason.
/// </para>
/// <para>
/// Why the client text and the status are here and not on band 1's category: band 1 is Success, 200. A cancel is answered 499 (the
/// caller went away), and the endpoint that answers it reads these members.
/// </para>
/// <para>
/// Reached as <c>ResultsResultCodes.ByName("Cancelled")</c>, like every code of a collection. A domain's own band 1 cancel message stays a
/// log line and a detail of the result; the result's code is this one.
/// </para>
/// </remarks>
[TypeOption(typeof(ResultsResultCodes), "Cancelled", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class CancelledResult : ResultsResultCodeBase
{
    /// <summary>The code's number, 10010, in band 1 (non-error outcomes).</summary>
    public const int ResultCode = 10010;

    /// <summary>The HTTP status a cancelled result is answered with: 499, the caller went away.</summary>
    public const int HttpStatus = 499;

    /// <summary>The text a client is shown for a cancelled result.</summary>
    public const string ClientMessage = "The operation was cancelled before it completed";

    /// <summary>Initializes a new instance of the <see cref="CancelledResult"/> class.</summary>
    public CancelledResult()
        : base(ResultCode, "Cancelled", ResultSeverities.ByName("Warning"), "The operation was cancelled before it completed.")
    {
    }
}
