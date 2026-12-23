using System;

namespace Fdw.Services.Connections.Endpoints;

/// <summary>Gives a connection to an organization, or to its tenant as a whole (FDW-10001).</summary>
/// <remarks>The request states one of the two. A request that states neither, or both, is refused: leaving the organization out never opens a connection to the whole tenant.</remarks>
public sealed class SetConnectionOrganizationRequest
{
    /// <summary>Gets or sets the connection's name, from the route.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the organization the connection belongs to from now on.</summary>
    public Guid? OrganizationId { get; set; }

    /// <summary>Gets or sets whether the connection belongs to its tenant as a whole from now on, so every organization of the tenant can use it. Only true is a statement.</summary>
    public bool? WholeTenant { get; set; }
}
