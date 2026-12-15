using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Documents.Abstractions.Results;
using Fdw.Results;

namespace Fdw.Documents.Records.Abstractions.Results;

/// <summary>Tenant 'TenantId' holds no 'Kind' definition with the public id 'DefinitionId'. (Missing, 30454.)</summary>
/// <remarks>The details also carry <c>OrganizationId</c> when the definition asked for is an organization's.</remarks>
[TypeOption(typeof(DocumentRecordResultCodes), "DocumentDefinitionNotFound", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class DocumentDefinitionNotFoundCode : DocumentResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="DocumentDefinitionNotFoundCode"/> class.</summary>
    public DocumentDefinitionNotFoundCode()
        : base(30454, "DocumentDefinitionNotFound",
            ResultSeverities.ByName("Error"),
            "Tenant '{TenantId}' holds no '{Kind}' definition with the public id '{DefinitionId}'.",
            isRetryable: false)
    {
    }
}
