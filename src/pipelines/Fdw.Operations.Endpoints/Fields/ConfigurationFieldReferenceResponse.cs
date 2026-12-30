using System.Collections.Generic;

namespace Fdw.Operations.Endpoints.Fields;

/// <summary>What a Reference field of a configuration points at (FDW-9675): the items a picker offers.</summary>
public sealed class ConfigurationFieldReferenceResponse
{
    /// <summary>Gets or sets the kind of item the field holds the Id of: Evaluation, NotificationRule, Pipeline or Schedule.</summary>
    public string Domain { get; set; } = string.Empty;

    /// <summary>Gets or sets the route the items are listed from.</summary>
    public string Route { get; set; } = string.Empty;

    /// <summary>Gets or sets the types of item that are offered, for a domain whose items have types; none when every item is.</summary>
    public IReadOnlyList<string> Types { get; set; } = [];
}
