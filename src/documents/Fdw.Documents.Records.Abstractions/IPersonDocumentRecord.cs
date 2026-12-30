using System;

namespace Fdw.Documents.Records.Abstractions;

/// <summary>The record of a document that is kept for one person, and not for its organization as a whole.</summary>
/// <remarks>
/// A document stated this way tells the connection the person together with the document, so the connection can write both in one statement: the
/// document is never there without its person. A save that states a plain <see cref="IDocumentRecord"/> says nothing of a person, and the
/// connection leaves the stored one as it is, so a caller that does not know of the person cannot open the document to others.
/// </remarks>
public interface IPersonDocumentRecord : IDocumentRecord
{
    /// <summary>Gets the person the document is kept for.</summary>
    Guid PersonId { get; }
}
