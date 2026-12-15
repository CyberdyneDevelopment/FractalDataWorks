using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Documents.Abstractions.Results;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Documents.Records.Abstractions.Results;

/// <summary>There is no kind of document definition 'Kind': the kinds are Kinds. (Validation, 20458.)</summary>
[TypeOption(typeof(DocumentRecordResultCodes), "DocumentDefinitionKindUnknown", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class DocumentDefinitionKindUnknownCode : DocumentResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="DocumentDefinitionKindUnknownCode"/> class.</summary>
    public DocumentDefinitionKindUnknownCode()
        : base(20458, "DocumentDefinitionKindUnknown",
            ResultSeverities.ByName("Error"),
            "There is no kind of document definition '{Kind}': the kinds are {Kinds}.",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message names the kind asked for and lists the kinds there are, and is written for them.</summary>
    /// <param name="details">The details formatted into the message: the kind asked for and the kinds there are.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
