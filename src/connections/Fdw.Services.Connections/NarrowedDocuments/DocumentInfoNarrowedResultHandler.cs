using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Documents.Abstractions;
using Fdw.Results;

namespace Fdw.Services.Connections.NarrowedDocuments;

/// <summary>Makes the path of a <see cref="DocumentInfo"/> relative to the folder.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(NarrowedResultHandlers), "DocumentInfo")]
public sealed class DocumentInfoNarrowedResultHandler : NarrowedResultHandlerBase<DocumentInfo>
{
    /// <summary>Initializes a new instance of the <see cref="DocumentInfoNarrowedResultHandler"/> class.</summary>
    public DocumentInfoNarrowedResultHandler()
        : base("DocumentInfo")
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20450, 20451)]
    [ReturnsResultCodes(91010)]
    protected override Result<DocumentInfo> Narrow(DocumentInfo value, DocumentScope folder) =>
        NarrowedPaths.RelativeInfo(folder, value);
}
