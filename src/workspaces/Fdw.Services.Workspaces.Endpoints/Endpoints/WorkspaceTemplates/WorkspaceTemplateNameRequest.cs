namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Addresses a workspace template by name.</summary>
public class WorkspaceTemplateNameRequest
{
    /// <summary>Gets or sets the template's name.</summary>
    public string Name { get; set; } = string.Empty;
}
