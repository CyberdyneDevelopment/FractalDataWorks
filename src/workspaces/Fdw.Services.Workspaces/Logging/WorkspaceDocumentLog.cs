using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Logging;

/// <summary>Messages of a workspace's documents: each step of an upload, a read, a count and a delete (FDW-8981).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("WORKSPACES")]
public static partial class WorkspaceDocumentLog<T>
{
    /// <summary>Logs that an upload began.</summary>
    [MessageLogging(EventId = 11850, Level = LogLevel.Trace, Message = "Workspace '{workspace}': document {documentId} is being added, {length} bytes declared")]
    public static partial IGenericMessage UploadStarted(ILogger<T> logger, string workspace, Guid documentId, long length);

    /// <summary>Logs that the definitions a workspace document is saved under, and its links, were judged in force.</summary>
    [MessageLogging(EventId = 11851, Level = LogLevel.Trace, Message = "Workspace '{workspace}': document {documentId} of type '{documentType}' was judged against the definitions in force and {links} link(s)")]
    public static partial IGenericMessage UploadJudged(ILogger<T> logger, string workspace, Guid documentId, string documentType, int links);

    /// <summary>Logs that a document's bytes were stored.</summary>
    [MessageLogging(EventId = 11852, Level = LogLevel.Trace, Message = "Workspace '{workspace}': document {documentId} is stored at '{path}', {length} bytes")]
    public static partial IGenericMessage BytesStored(ILogger<T> logger, string workspace, Guid documentId, string path, long length);

    /// <summary>Logs that a document's record was saved.</summary>
    [MessageLogging(EventId = 11853, Level = LogLevel.Trace, Message = "Workspace '{workspace}': the record of document {documentId} was saved, the organization's records are at revision {revision}")]
    public static partial IGenericMessage RecordSaved(ILogger<T> logger, string workspace, Guid documentId, long revision);

    /// <summary>Logs that a document's media row was added.</summary>
    [MessageLogging(EventId = 11854, Level = LogLevel.Trace, Message = "Workspace '{workspace}': the file of document {documentId} was recorded, the organization's records are at revision {revision}")]
    public static partial IGenericMessage MediaAdded(ILogger<T> logger, string workspace, Guid documentId, long revision);

    /// <summary>Logs that a document was linked.</summary>
    [MessageLogging(EventId = 11855, Level = LogLevel.Trace, Message = "Workspace '{workspace}': document {documentId} was linked to {targetKind} {targetId} as '{linkKind}', the organization's records are at revision {revision}")]
    public static partial IGenericMessage Linked(ILogger<T> logger, string workspace, Guid documentId, string targetKind, Guid targetId, string linkKind, long revision);

    /// <summary>Logs that an upload finished.</summary>
    [MessageLogging(EventId = 11856, Level = LogLevel.Information, Message = "Workspace '{workspace}': document {documentId} ('{title}') was added, {length} bytes")]
    public static partial IGenericMessage UploadCompleted(ILogger<T> logger, string workspace, Guid documentId, string title, long length);

    /// <summary>Logs that a failed upload was undone: its file removed and its record, when it was saved, retired.</summary>
    [MessageLogging(EventId = 11857, Level = LogLevel.Information, Message = "Workspace '{workspace}': the failed upload of document {documentId} was undone")]
    public static partial IGenericMessage UploadUndone(ILogger<T> logger, string workspace, Guid documentId);

    /// <summary>Logs that a failed upload could not be undone, so a file or a record of it is left stored.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="workspace">The workspace.</param>
    /// <param name="documentId">The document.</param>
    /// <param name="cause">Why the upload failed.</param>
    /// <param name="undoCause">Why undoing it failed.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 91858, Level = LogLevel.Error,
        Message = "Workspace '{workspace}': the upload of document {documentId} failed ({cause}), and undoing it failed too ({undoCause}); what it stored is left in place",
        ClientMessage = "The document was not added, and what was stored of it could not be removed; an operator must remove it")]
    public static partial IGenericMessage UploadNotUndone(ILogger<T> logger, string workspace, Guid documentId, string cause, string undoCause);

    /// <summary>Logs the documents a read of one or several workspaces returned.</summary>
    [MessageLogging(EventId = 11859, Level = LogLevel.Trace, Message = "A read of the documents of {workspaces} workspace(s) about '{subjectKind}' returned {returned} document(s)")]
    public static partial IGenericMessage DocumentsRead(ILogger<T> logger, int workspaces, string subjectKind, int returned);

    /// <summary>Logs that a document's file was read.</summary>
    [MessageLogging(EventId = 11860, Level = LogLevel.Trace, Message = "Workspace '{workspace}': the file of document {documentId} was read, as a range: {ranged}")]
    public static partial IGenericMessage ContentRead(ILogger<T> logger, string workspace, Guid documentId, bool ranged);

    /// <summary>Logs that a range was asked for and the store reads whole files only.</summary>
    [MessageLogging(EventId = 11861, Level = LogLevel.Trace, Message = "Workspace '{workspace}': a range of document {documentId} was asked for, and its store does not declare ranged reads, so the whole file is read")]
    public static partial IGenericMessage RangeNotSupported(ILogger<T> logger, string workspace, Guid documentId);

    /// <summary>Logs that a document was deleted.</summary>
    [MessageLogging(EventId = 11862, Level = LogLevel.Information, Message = "Workspace '{workspace}': document {documentId} was deleted, its file removed and its record retired")]
    public static partial IGenericMessage Deleted(ILogger<T> logger, string workspace, Guid documentId);
}
