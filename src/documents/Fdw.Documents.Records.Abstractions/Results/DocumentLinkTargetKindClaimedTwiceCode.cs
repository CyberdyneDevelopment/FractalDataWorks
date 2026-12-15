using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Documents.Abstractions.Results;
using Fdw.Results;

namespace Fdw.Documents.Records.Abstractions.Results;

/// <summary>The link target kind 'TargetKind' is answered by more than one source: Sources. (Conflict, 40454.)</summary>
[TypeOption(typeof(DocumentRecordResultCodes), "DocumentLinkTargetKindClaimedTwice", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class DocumentLinkTargetKindClaimedTwiceCode : DocumentResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="DocumentLinkTargetKindClaimedTwiceCode"/> class.</summary>
    public DocumentLinkTargetKindClaimedTwiceCode()
        : base(40454, "DocumentLinkTargetKindClaimedTwice",
            ResultSeverities.ByName("Error"),
            "The link target kind '{TargetKind}' is answered by more than one source: {Sources}. A kind has one source; none is chosen for the others.",
            isRetryable: false)
    {
    }
}
