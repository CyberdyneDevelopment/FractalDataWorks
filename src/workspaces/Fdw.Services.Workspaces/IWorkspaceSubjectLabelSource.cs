using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Workspaces;

/// <summary>
/// States the labels of the subjects of one kind, for the notes that are about them (FDW-8978).
/// </summary>
/// <remarks>
/// Registered by the package that owns the kind, in its Registration phase and with <c>TryAddEnumerable</c>, as an <c>IPlaceParentSource</c> is: a host that
/// has not referenced a package has no source for its kinds, and a note about one of them answers <c>KindStatesNoLabel</c> rather than a label chosen here.
/// A kind has one source: <see cref="WorkspaceSubjectLabelSources.Check"/> refuses, at Initialize, a kind two sources state and a kind a note may not be about.
/// A source reads all the subjects of a list in one call, so a list of fifty notes about fifty data sets is not fifty reads.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IWorkspaceSubjectLabelSource
{
    /// <summary>Gets the subject kind this source labels: a <c>WorkspaceItemTypes</c> name, or the workspace itself.</summary>
    string Kind { get; }

    /// <summary>Gets the labels of subjects of this kind.</summary>
    /// <param name="subjectIds">The subjects' durable ids, distinct.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>
    /// Success with the label of each subject that is current, keyed by its id; a subject that is not there, or that was retired, is absent from the answer.
    /// A failure when the read failed.
    /// </returns>
    Task<Result<IReadOnlyDictionary<Guid, string>>> Labels(IReadOnlyCollection<Guid> subjectIds, CancellationToken cancellationToken = default);
}
