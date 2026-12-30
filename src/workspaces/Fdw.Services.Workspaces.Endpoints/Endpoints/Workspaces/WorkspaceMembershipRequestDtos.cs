namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Projects a stored membership request onto its DTO.</summary>
/// <remarks>Shared by every endpoint in this file group that returns one, so the shape is defined once.</remarks>
internal static class WorkspaceMembershipRequestDtos
{
    /// <summary>Projects one row.</summary>
    /// <param name="request">The stored request.</param>
    /// <param name="names">The names of its people.</param>
    /// <returns>The request, with the names.</returns>
    public static WorkspaceMembershipRequestDto From(WorkspaceMembershipRequestConfiguration request, WorkspaceSubjectNames names) => new()
    {
        Id = request.Id,
        RequestedByUserId = request.RequestedByUserId,
        RequestedByName = names.OfUser(request.RequestedByUserId),
        SubjectType = request.SubjectType,
        SubjectId = request.SubjectId,
        SubjectName = names.OfSubject(request.SubjectType, request.SubjectId),
        RequestedRole = request.RequestedRole,
        Justification = request.Justification,
        Status = request.Status,
        ReviewedByUserId = request.ReviewedByUserId,
        ReviewedByName = request.ReviewedByUserId is { } reviewer ? names.OfUser(reviewer) : null,
        ReviewedAt = request.ReviewedAt,
        ReviewNotes = request.ReviewNotes,
    };
}
