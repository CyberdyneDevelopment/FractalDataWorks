using System;
using System.Collections.Generic;
using System.Text.Json;

namespace Fdw.Operations.Clients.Models;

/// <summary>An evaluation, as it is created, read and replaced.</summary>
public sealed class EvaluationDetailPayload
{
    /// <summary>Gets or sets its Id, in an answer; the server chooses it.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets its name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets its description.</summary>
    public string? Description { get; set; }

    /// <summary>Gets or sets its type.</summary>
    public string Type { get; set; } = string.Empty;

    /// <summary>Gets or sets whether it is judged; it has no default.</summary>
    public bool? IsEnabled { get; set; }

    /// <summary>Gets or sets whether it fires only when a rule begins to hold; it has no default.</summary>
    public bool? FiresOnEntry { get; set; }

    /// <summary>Gets or sets what its type takes.</summary>
    public JsonElement Configuration { get; set; }

    /// <summary>Gets or sets its rules, judged in order.</summary>
    public IReadOnlyList<EvaluationDetailRulePayload> Rules { get; set; } = [];
}
