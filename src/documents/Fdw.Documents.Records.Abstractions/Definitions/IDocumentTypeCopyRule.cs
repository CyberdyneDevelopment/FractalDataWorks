namespace Fdw.Documents.Records.Abstractions.Definitions;

/// <summary>A value copied from a record into a new document of a type (FDW-9034).</summary>
public interface IDocumentTypeCopyRule
{
    /// <summary>Gets the code of the record attribute the value is read from.</summary>
    string FromRecordAttribute { get; }

    /// <summary>Gets the code of the document attribute the value is written to.</summary>
    string ToDocumentAttribute { get; }
}
