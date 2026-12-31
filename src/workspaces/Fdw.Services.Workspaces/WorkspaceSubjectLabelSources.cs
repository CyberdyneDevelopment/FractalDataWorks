using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Results;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces;

/// <summary>
/// The check, made at Initialize, that every subject kind a note may be about has at most one label source and that every source labels a kind a note may be about
/// (FDW-8978), as <c>LinkTargetSources.Check</c> does for link target kinds (FDW-8979).
/// </summary>
public static class WorkspaceSubjectLabelSources
{
    /// <summary>Checks the registered label sources.</summary>
    /// <param name="sources">The label sources the owning packages registered.</param>
    /// <param name="logger">The logger the refusal is recorded with.</param>
    /// <returns>
    /// Success; <c>WorkspaceSubjectLabelKindClaimedTwice</c> naming the kind and the sources for the first kind two sources state; or
    /// <c>WorkspaceSubjectLabelKindUnknown</c> naming the source for a source whose kind a note may not be about. Nothing is merged and no source is chosen.
    /// </returns>
    [ReturnsResultCodeRange(90060, 90061)]
    public static Result Check(IEnumerable<IWorkspaceSubjectLabelSource> sources, ILogger logger)
    {
        var listed = sources.ToList();

        var twice = listed
            .GroupBy(source => source.Kind, StringComparer.Ordinal)
            .FirstOrDefault(group => group.Count() > 1);
        if (twice is not null)
        {
            var named = string.Join(", ", twice.Select(source => source.GetType().Name));
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceSubjectLabelKindClaimedTwice"), logger,
                ResultDetails.Create("subjectKind", twice.Key, "sources", named));
        }

        var unknown = listed.FirstOrDefault(source => !WorkspaceNoteSubjects.Admits(source.Kind));
        if (unknown is not null)
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceSubjectLabelKindUnknown"), logger,
                ResultDetails.Create("subjectKind", unknown.Kind, "source", unknown.GetType().Name, "kinds", WorkspaceNoteSubjects.KindNames()));
        }

        return Result.Succeeded();
    }
}
