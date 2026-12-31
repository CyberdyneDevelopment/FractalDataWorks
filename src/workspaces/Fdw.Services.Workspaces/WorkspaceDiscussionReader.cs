using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Workspaces.Logging;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>
/// Reads the notes about one thing across the workspace it is in and the workspaces it was promoted out of (FDW-8984).
/// </summary>
/// <remarks>
/// The sources come from <see cref="IPromotionSources"/> alone, so this reader and the documents read cannot differ about which workspaces a thing has been in.
/// A note is current when it is the current version of its row and not deleted, as the notes route has always counted it.
/// </remarks>
public sealed class WorkspaceDiscussionReader : IWorkspaceDiscussionReader
{
    private readonly INoteConfigurationProvider _notes;
    private readonly IPromotionSources _sources;
    private readonly ILogger<WorkspaceDiscussionReader> _logger;

    /// <summary>Initializes a new instance of the <see cref="WorkspaceDiscussionReader"/> class.</summary>
    /// <param name="notes">Reads the notes as the caller.</param>
    /// <param name="sources">Reads the workspaces a thing was promoted out of.</param>
    /// <param name="logger">The logger.</param>
    public WorkspaceDiscussionReader(INoteConfigurationProvider notes, IPromotionSources sources, ILogger<WorkspaceDiscussionReader>? logger = null)
    {
        _notes = notes;
        _sources = sources;
        _logger = logger ?? NullLogger<WorkspaceDiscussionReader>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<WorkspaceNoteAbout>>> About(
        IWorkspaceImplementationConfiguration workspace, string subjectKind, Guid subjectId, CancellationToken cancellationToken = default)
    {
        var sources = await _sources.ViewableSources(workspace, subjectKind, subjectId, cancellationToken).ConfigureAwait(false);
        if (!sources.HasSucceeded(out var sourcesValue) || sourcesValue is null) return sources.PassUp<IReadOnlyList<WorkspaceNoteAbout>>();

        var current = await Current(workspace.Name, cancellationToken).ConfigureAwait(false);
        if (!current.HasSucceeded(out var currentValue) || currentValue is null) return current.PassUp<IReadOnlyList<WorkspaceNoteAbout>>();

        var names = new Dictionary<Guid, string> { [workspace.Id] = workspace.Name };
        foreach (var source in sourcesValue)
            names[source.Id] = source.Name;

        var about = currentValue.Where(n =>
            n.WorkspaceId is { } raisedIn
            && names.ContainsKey(raisedIn)
            && n.SubjectId == subjectId
            && string.Equals(n.SubjectType, subjectKind, StringComparison.Ordinal));

        var found = Newest(about, names);
        PromotionReadLog<WorkspaceDiscussionReader>.DiscussionRead(_logger, subjectKind, subjectId.ToString("D", CultureInfo.InvariantCulture), found.Count, names.Count);
        return Result<IReadOnlyList<WorkspaceNoteAbout>>.Succeeded(found);
    }

    // The current notes, read as the caller. A provider that answers success with no list is a fault of the provider, reported as the notes route reports it.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<INoteImplementationConfiguration>>> Current(string workspaceName, CancellationToken cancellationToken)
    {
        var notes = await _notes.Get(cancellationToken).ConfigureAwait(false);
        if (!notes.HasSucceeded(out var notesValue)) return notes.PassUp<IReadOnlyList<INoteImplementationConfiguration>>();

        if (notesValue is null)
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceLoadReturnedNoValue"), _logger, ResultDetails.Create("name", workspaceName));
        }

        return Result<IReadOnlyList<INoteImplementationConfiguration>>.Succeeded(notesValue.Where(n => n.IsCurrent && !n.IsDeleted).ToList());

    }

    private static List<WorkspaceNoteAbout> Newest(IEnumerable<INoteImplementationConfiguration> notes, Dictionary<Guid, string> names)
        => notes.OrderByDescending(n => n.CreateDate).Select(n => new WorkspaceNoteAbout(n, names[n.WorkspaceId!.Value])).ToList();
}
