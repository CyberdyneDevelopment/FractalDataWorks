using System;
using Fdw.Results;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces;

/// <summary>Judges the subject a read of notes or documents states: a kind and an id together, or neither (FDW-8984).</summary>
/// <remarks>
/// One place, so the notes route and the documents route refuse a half-stated subject the same way. Answering with everything when only one of the two is
/// stated would be a different question from the one asked.
/// </remarks>
public static class WorkspaceSubjectFilter
{
    /// <summary>Judges whether a read states a subject.</summary>
    /// <param name="workspaceName">The workspace asked.</param>
    /// <param name="subjectKind">The subject kind the read states, or null or blank when it states none.</param>
    /// <param name="subjectId">The subject Id the read states, or null when it states none.</param>
    /// <param name="logger">Records the refusal.</param>
    /// <returns>True when both are stated; false when neither is; a <c>WorkspaceSubjectFilterIncomplete</c> failure when only one is.</returns>
    [ReturnsResultCodes(20036)]
    public static Result<bool> Stated(string workspaceName, string? subjectKind, Guid? subjectId, ILogger logger)
    {
        var kindStated = !string.IsNullOrWhiteSpace(subjectKind);
        if (kindStated == subjectId.HasValue) return Result<bool>.Succeeded(kindStated);

        return Failure.From(
            WorkspacesResultCodes.ByName("WorkspaceSubjectFilterIncomplete"), logger,
            ResultDetails.Create("name", workspaceName, "missing", kindStated ? "subject id" : "subject kind"));
    }
}
