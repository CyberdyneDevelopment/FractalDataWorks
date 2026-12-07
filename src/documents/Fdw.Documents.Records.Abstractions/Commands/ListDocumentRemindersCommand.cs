using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Documents.Records.Abstractions.Commands;

/// <summary>Lists the reminders sent about a document, oldest first.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DocumentRecordCommands), "ListDocumentReminders", RestrictToCurrentCompilation = true)]
public sealed class ListDocumentRemindersCommand : DocumentRecordCommandBase<System.Collections.Generic.IReadOnlyList<IReminderEntry>>
{
    /// <summary>Initializes the unfilled instance the collection registers; a real command comes from the other constructor.</summary>
    public ListDocumentRemindersCommand()
        : base("ListDocumentReminders")
    {
        OrganizationId = Guid.Empty;
        DocumentId = Guid.Empty;
    }

    /// <summary>Initializes a new instance of the <see cref="ListDocumentRemindersCommand"/> class.</summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="documentId">The document's public id.</param>
    public ListDocumentRemindersCommand(Guid organizationId, Guid documentId)
        : base("ListDocumentReminders")
    {
        OrganizationId = organizationId;
        DocumentId = documentId;
    }

    /// <summary>Gets the organization.</summary>
    public Guid OrganizationId { get; }

    /// <summary>Gets the document's public id.</summary>
    public Guid DocumentId { get; }

    /// <inheritdoc />
    public override string? FirstProblem() =>
        First(OrganizationProblem(OrganizationId), IdProblem(DocumentId, "DocumentRecord"));
}
