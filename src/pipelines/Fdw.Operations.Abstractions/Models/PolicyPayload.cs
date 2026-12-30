using System;
using System.Text.Json;

namespace Fdw.Operations.Clients.Models;

/// <summary>
/// A policy as the <c>/policies</c> routes take and answer it (FDW-9493): what a rule of an evaluation does when it fires. Its type is an option of <c>PolicyTypes</c>, and its
/// configuration is that type's own configuration, as <c>GET /policies/types</c> declares its fields.
/// </summary>
public sealed class PolicyPayload
{
    /// <summary>Gets or sets the policy's Id; the route's Id on a read or a replace, none on a create.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the policy's name, unique in its tenant.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets what the policy is for.</summary>
    public string? Description { get; set; }

    /// <summary>Gets or sets the policy's type, the name of an option of <c>PolicyTypes</c>. A replace keeps the type.</summary>
    public string Type { get; set; } = string.Empty;

    /// <summary>Gets or sets the type's configuration as a JSON object; <c>{}</c> for a type that takes none.</summary>
    public JsonElement Configuration { get; set; }
}
