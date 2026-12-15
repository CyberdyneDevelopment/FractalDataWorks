using System;
using System.Linq;
using Fdw.Results;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces;

/// <summary>What a note may be about: any kind of resource a workspace can hold, or the workspace itself (FDW-8978).</summary>
/// <remarks>
/// The resource kinds are the <see cref="WorkspaceResourceKinds"/> options, declared by the packages that own the resources, so the set a host admits is the set of
/// packages it references. The workspace is the one subject that is not a resource of itself, so it is stated here, once, as a kind's name is
/// (<c>DataContainerResourceKind.KindName</c>).
/// </remarks>
public static class WorkspaceNoteSubjects
{
    /// <summary>The subject kind of a note about the workspace itself.</summary>
    public const string WorkspaceKind = "Workspace";

    /// <summary>Gets the subject kinds a note may name, in name order.</summary>
    /// <returns>The kind names, comma separated.</returns>
    public static string KindNames() => string.Join(
        ", ",
        WorkspaceResourceKinds.All().Select(kind => kind.Name).Append(WorkspaceKind).OrderBy(name => name, StringComparer.Ordinal));

    /// <summary>Decides whether a kind name is one a note may be about.</summary>
    /// <param name="subjectKind">The subject kind a note or a label source names.</param>
    /// <returns>True for the workspace and for a registered <see cref="WorkspaceResourceKinds"/> option; false for blank or any other name.</returns>
    public static bool Admits(string? subjectKind) =>
        !string.IsNullOrWhiteSpace(subjectKind)
        && (string.Equals(subjectKind, WorkspaceKind, StringComparison.Ordinal)
            || !ReferenceEquals(WorkspaceResourceKinds.ByName(subjectKind), WorkspaceResourceKinds.NotFound));

    /// <summary>Decides whether a note may be about a subject of this kind.</summary>
    /// <param name="workspaceName">The workspace the note is written in.</param>
    /// <param name="subjectKind">The subject kind the note names.</param>
    /// <param name="logger">The logger the refusal is recorded with.</param>
    /// <returns>Success, or <c>WorkspaceNoteSubjectKindUnknown</c> naming the kinds a note may be about.</returns>
    public static IGenericResult Validate(string workspaceName, string? subjectKind, ILogger logger)
    {
        return Admits(subjectKind)
            ? GenericResult.Success()
            : GenericResult.Failure(
                WorkspacesResultCodes.ByName("WorkspaceNoteSubjectKindUnknown"), logger,
                ResultDetails.Create("name", workspaceName, "subjectKind", subjectKind ?? string.Empty, "kinds", KindNames()));
    }
}
