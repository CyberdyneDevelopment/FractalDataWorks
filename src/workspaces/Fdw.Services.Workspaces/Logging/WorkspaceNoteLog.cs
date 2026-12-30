using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Logging;

/// <summary>Messages of a workspace's discussion: the notes written, answered and labelled (FDW-8978).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("WORKSPACENOTE")]
public static partial class WorkspaceNoteLog<T>
{
    /// <summary>Logs that a note was written.</summary>
    [MessageLogging(EventId = 11800, Level = LogLevel.Information, Message = "Workspace '{workspace}': a {noteKind} note {noteId} was written about {subjectKind} {subjectId}")]
    public static partial IGenericMessage NoteWritten(ILogger<T> logger, string workspace, string noteKind, Guid noteId, string subjectKind, Guid subjectId);

    /// <summary>Logs that a question was marked answered or reopened.</summary>
    [MessageLogging(EventId = 11801, Level = LogLevel.Information, Message = "Workspace '{workspace}': note {noteId} was set to answered={isAnswered} by user {userId}")]
    public static partial IGenericMessage NoteAnswerChanged(ILogger<T> logger, string workspace, Guid noteId, bool isAnswered, Guid userId);

    /// <summary>Logs that no package registered a label source for a subject kind.</summary>
    [MessageLogging(EventId = 11802, Level = LogLevel.Trace, Message = "No label source is registered for subject kind '{subjectKind}'; the note's subject label answers KindStatesNoLabel")]
    public static partial IGenericMessage SubjectKindStatesNoLabel(ILogger<T> logger, string subjectKind);

    /// <summary>Logs the notes a read of a workspace's discussion returned.</summary>
    [MessageLogging(EventId = 11803, Level = LogLevel.Trace, Message = "Workspace '{workspace}': a read of the discussion selected {selected} of {current} current notes and returned {returned} threads")]
    public static partial IGenericMessage DiscussionRead(ILogger<T> logger, string workspace, int selected, int current, int returned);
}
