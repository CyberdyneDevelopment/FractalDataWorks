using System;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>A request to join a workspace.</summary>
public class WorkspaceMembershipRequestDto
{
    /// <summary>Gets or sets the request's logical identity.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets who asked.</summary>
    public Guid RequestedByUserId { get; set; }

    /// <summary>Gets or sets the name of who asked; null when the account is not found or has no name.</summary>
    public string? RequestedByName { get; set; }

    /// <summary>Gets or sets what the membership would be for: User or Role.</summary>
    public string SubjectType { get; set; } = string.Empty;

    /// <summary>Gets or sets the user or role the membership would be for.</summary>
    public Guid SubjectId { get; set; }

    /// <summary>Gets or sets the name of the user or role the membership would be for; null when it is not found or has no name.</summary>
    public string? SubjectName { get; set; }

    /// <summary>Gets or sets the role asked for.</summary>
    public string RequestedRole { get; set; } = string.Empty;

    /// <summary>Gets or sets the stated reason for the request.</summary>
    public string? Justification { get; set; }

    /// <summary>Gets or sets the status: Pending, Approved, Declined, Withdrawn or Expired.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>Gets or sets who reviewed the request.</summary>
    public Guid? ReviewedByUserId { get; set; }

    /// <summary>Gets or sets the name of who reviewed the request; null when nobody has, or when the account is not found or has no name.</summary>
    public string? ReviewedByName { get; set; }

    /// <summary>Gets or sets when the request was reviewed.</summary>
    public DateTimeOffset? ReviewedAt { get; set; }

    /// <summary>Gets or sets the reviewer's notes.</summary>
    public string? ReviewNotes { get; set; }
}
