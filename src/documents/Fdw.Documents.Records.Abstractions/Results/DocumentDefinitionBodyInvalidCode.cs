using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Documents.Abstractions.Results;
using Fdw.Results;

namespace Fdw.Documents.Records.Abstractions.Results;

/// <summary>The body is not a 'Kind' definition: Reason. (Validation, 20459.)</summary>
[TypeOption(typeof(DocumentRecordResultCodes), "DocumentDefinitionBodyInvalid", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class DocumentDefinitionBodyInvalidCode : DocumentResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="DocumentDefinitionBodyInvalidCode"/> class.</summary>
    public DocumentDefinitionBodyInvalidCode()
        : base(20459, "DocumentDefinitionBodyInvalid",
            ResultSeverities.ByName("Error"),
            "The body is not a '{Kind}' definition: {Reason}.",
            isRetryable: false)
    {
    }
}
