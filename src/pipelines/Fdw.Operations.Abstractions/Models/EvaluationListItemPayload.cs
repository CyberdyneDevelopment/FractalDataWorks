using System;

namespace Fdw.Operations.Clients.Models;

/// <summary>One evaluation of a list.</summary>
public sealed class EvaluationListItemPayload
{
    /// <summary>Gets or sets its Id.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets its name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets its description.</summary>
    public string? Description { get; set; }

    /// <summary>Gets or sets its type.</summary>
    public string Type { get; set; } = string.Empty;

    /// <summary>Gets or sets whether it is judged.</summary>
    public bool IsEnabled { get; set; }

    /// <summary>Gets or sets whether it fires only when a rule begins to hold.</summary>
    public bool FiresOnEntry { get; set; }

    /// <summary>Gets or sets how many rules it has.</summary>
    public int RuleCount { get; set; }
}
