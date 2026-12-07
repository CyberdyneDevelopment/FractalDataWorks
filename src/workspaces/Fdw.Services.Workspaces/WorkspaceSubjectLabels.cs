using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Logging;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>
/// The default <see cref="IWorkspaceSubjectLabels"/>: asks the one registered <see cref="IWorkspaceSubjectLabelSource"/> that states the subject's kind (FDW-8978).
/// </summary>
public sealed class WorkspaceSubjectLabels : IWorkspaceSubjectLabels
{
    private readonly IReadOnlyList<IWorkspaceSubjectLabelSource> _sources;
    private readonly ILogger<WorkspaceSubjectLabels> _logger;

    /// <summary>Initializes a new instance of the <see cref="WorkspaceSubjectLabels"/> class.</summary>
    /// <param name="sources">The label sources the owning packages registered.</param>
    /// <param name="logger">The logger.</param>
    public WorkspaceSubjectLabels(IEnumerable<IWorkspaceSubjectLabelSource> sources, ILogger<WorkspaceSubjectLabels>? logger)
    {
        _sources = [.. sources];
        _logger = logger ?? NullLogger<WorkspaceSubjectLabels>.Instance;
    }

    /// <inheritdoc />
    public async Task<IGenericResult<WorkspaceSubjectLabel>> Of(string subjectKind, Guid subjectId, CancellationToken cancellationToken = default)
    {
        var read = await Of([(subjectKind, subjectId)], cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
            return read.ToNewResult<WorkspaceSubjectLabel>();

        if (read.Value is null || !read.Value.TryGetValue((subjectKind, subjectId), out var label))
        {
            return GenericResult<WorkspaceSubjectLabel>.Failure(
                WorkspacesResultCodes.ByName("WorkspaceLoadReturnedNoValue"), _logger, ResultDetails.Create("name", subjectKind));
        }

        return GenericResult<WorkspaceSubjectLabel>.Success(label);
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IReadOnlyDictionary<(string Kind, Guid Id), WorkspaceSubjectLabel>>> Of(
        IEnumerable<(string Kind, Guid Id)> subjects, CancellationToken cancellationToken = default)
    {
        var labels = new Dictionary<(string Kind, Guid Id), WorkspaceSubjectLabel>();
        foreach (var kind in subjects.Distinct().GroupBy(subject => subject.Kind, StringComparer.Ordinal))
        {
            var ids = kind.Select(subject => subject.Id).ToList();

            // One source states a kind: WorkspaceSubjectLabelSources.Check refuses two at Initialize, so this is the only source there is, not the first of several.
            var source = _sources.FirstOrDefault(s => string.Equals(s.Kind, kind.Key, StringComparison.Ordinal));
            if (source is null)
            {
                WorkspaceNoteLog.SubjectKindStatesNoLabel(_logger, kind.Key);
                foreach (var id in ids)
                    labels[(kind.Key, id)] = new WorkspaceSubjectLabel(null, WorkspaceSubjectLabelStates.KindStatesNoLabel);

                continue;
            }

            var read = await source.Labels(ids, cancellationToken).ConfigureAwait(false);
            if (read.IsFailure)
                return read.ToNewResult<IReadOnlyDictionary<(string Kind, Guid Id), WorkspaceSubjectLabel>>();

            // A source that succeeds with no answer is a fault of the source, not a kind whose subjects all have no label.
            if (read.Value is null)
            {
                return GenericResult<IReadOnlyDictionary<(string Kind, Guid Id), WorkspaceSubjectLabel>>.Failure(
                    WorkspacesResultCodes.ByName("WorkspaceLoadReturnedNoValue"), _logger, ResultDetails.Create("name", kind.Key));
            }

            foreach (var id in ids)
                labels[(kind.Key, id)] = read.Value.TryGetValue(id, out var label) && !string.IsNullOrEmpty(label)
                    ? new WorkspaceSubjectLabel(label, WorkspaceSubjectLabelStates.Resolved)
                    : new WorkspaceSubjectLabel(null, WorkspaceSubjectLabelStates.SubjectNotFound);
        }

        return GenericResult<IReadOnlyDictionary<(string Kind, Guid Id), WorkspaceSubjectLabel>>.Success(labels);
    }
}
