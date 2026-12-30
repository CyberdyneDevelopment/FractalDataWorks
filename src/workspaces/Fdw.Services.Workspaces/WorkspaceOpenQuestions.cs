using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>Reads the questions raised in a workspace that are not answered (FDW-8984).</summary>
public sealed class WorkspaceOpenQuestions : IWorkspaceOpenQuestions
{
    private readonly INoteConfigurationProvider _notes;
    private readonly ILogger<WorkspaceOpenQuestions> _logger;

    /// <summary>Initializes a new instance of the <see cref="WorkspaceOpenQuestions"/> class.</summary>
    /// <param name="notes">Reads the notes as the caller.</param>
    /// <param name="logger">The logger.</param>
    public WorkspaceOpenQuestions(INoteConfigurationProvider notes, ILogger<WorkspaceOpenQuestions>? logger = null)
    {
        _notes = notes;
        _logger = logger ?? NullLogger<WorkspaceOpenQuestions>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<WorkspaceOpenQuestion>>> RaisedIn(Guid workspaceId, CancellationToken cancellationToken = default)
    {
        var notes = await _notes.Get(cancellationToken).ConfigureAwait(false);
        if (!notes.HasSucceeded(out var notesValue)) return notes.PassUp<IReadOnlyList<WorkspaceOpenQuestion>>();

        if (notesValue is null)

        {
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceLoadReturnedNoValue"), _logger, ResultDetails.Create("name", workspaceId.ToString("D", System.Globalization.CultureInfo.InvariantCulture)));
        }

        return Result<IReadOnlyList<WorkspaceOpenQuestion>>.Succeeded([.. notesValue

            .Where(n => n.WorkspaceId == workspaceId && n.IsCurrent && !n.IsDeleted && !n.IsAnswered && WorkspaceNoteKinds.ByName(n.NoteKind).CanBeAnswered)
            .OrderBy(n => n.CreateDate)
            .Select(n => new WorkspaceOpenQuestion(n.Id, n.SubjectType, n.SubjectId, n.Body, n.AuthorUserId))]);
    }
}
