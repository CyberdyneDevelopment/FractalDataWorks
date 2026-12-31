using System;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>The request that removes the rights of a schedule or webhook.</summary>
public sealed class RemoveRunRightsRequest
{
    /// <summary>Gets or sets the kind of holder.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>Gets or sets the holder.</summary>
    public Guid HolderId { get; set; }
}
