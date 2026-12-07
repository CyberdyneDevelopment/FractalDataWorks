using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Documents.Abstractions.Results;
using Fdw.Results;

namespace Fdw.Documents.Records.Abstractions.Results;

/// <summary>A 'TargetKind' target could not be checked: Reason. (Internal, 90450.) Every reason is a fault of the host or of a kind's declaration, never of the caller's input.</summary>
[TypeOption(typeof(DocumentRecordResultCodes), "DocumentLinkTargetNotChecked", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class DocumentLinkTargetNotCheckedCode : DocumentResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="DocumentLinkTargetNotCheckedCode"/> class.</summary>
    public DocumentLinkTargetNotCheckedCode()
        : base(90450, "DocumentLinkTargetNotChecked",
            ResultSeverities.ByName("Error"),
            "A '{TargetKind}' target could not be checked: {Reason}.",
            isRetryable: false)
    {
    }
}
