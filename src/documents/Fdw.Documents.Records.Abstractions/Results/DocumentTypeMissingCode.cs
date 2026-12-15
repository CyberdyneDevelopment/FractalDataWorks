using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Documents.Abstractions.Results;
using Fdw.Results;

namespace Fdw.Documents.Records.Abstractions.Results;

/// <summary>A call that lists documents did not say which document type to list. (Validation, 20460.)</summary>
[TypeOption(typeof(DocumentRecordResultCodes), "DocumentTypeMissing", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class DocumentTypeMissingCode : DocumentResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="DocumentTypeMissingCode"/> class.</summary>
    public DocumentTypeMissingCode()
        : base(20460, "DocumentTypeMissing",
            ResultSeverities.ByName("Error"),
            "The call did not say which document type to list: pass {Parameter}.",
            isRetryable: false)
    {
    }
}
