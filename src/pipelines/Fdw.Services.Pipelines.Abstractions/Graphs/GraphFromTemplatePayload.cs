using System.Collections.Generic;

namespace Fdw.Services.Pipelines.Clients.Abstractions;

/// <summary>
/// The request that makes a pipeline from a template (FDW-3379).
/// </summary>
public class GraphFromTemplatePayload
{
    /// <summary>Gets or sets the name of the template.</summary>
    public string Template { get; set; } = string.Empty;

    /// <summary>Gets or sets the name of the new pipeline.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the implementation of the new pipeline (FDW-6718). The new pipeline is of the type the template was saved as, read from the stored template, so this takes no
    /// type of its own: leave it out. One that is stated and differs from the template's is refused.
    /// </summary>
    public string? Implementation { get; set; }

    /// <summary>
    /// Gets or sets the organization the new pipeline belongs to (FDW-4573). Left out, the organization the caller acts in is used, and a caller who acts in none is refused. The
    /// template's own organization is never copied.
    /// </summary>
    public System.Guid? OrgId { get; set; }

    /// <summary>Gets or sets the values for the template's parameters. A parameter with no value stays a run parameter of the new pipeline.</summary>
    public IList<TemplateValuePayload> Values { get; set; } = [];

    /// <summary>Gets or sets the workspace, by name, that owns the new pipeline (FDW-9475): its Owns row is written there in the same unit as the pipeline, and the default
    /// placement does not run. A workspace that is not there, is another tenant's, or that the caller may not add to refuses the create; it never falls back to the
    /// default workspace. <see langword="null"/> places it as before.</summary>
    public string? OwningWorkspace { get; set; }
}
