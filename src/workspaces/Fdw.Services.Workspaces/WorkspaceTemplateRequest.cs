using System;

namespace Fdw.Services.Workspaces;

/// <summary>Which template a workspace is to be made from.</summary>
/// <param name="WorkspaceName">The name of the workspace, for the refusal.</param>
/// <param name="TenantId">The tenant the workspace is made in.</param>
/// <param name="Template">The template's name; <see langword="null"/> for the default.</param>
/// <param name="OfferedOnly">Whether a named template must be one that is offered: true for a person who picks one, false for the platform, which may use one that is not.</param>
public sealed record WorkspaceTemplateRequest(string WorkspaceName, Guid TenantId, string? Template, bool OfferedOnly);
