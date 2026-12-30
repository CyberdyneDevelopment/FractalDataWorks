using System;
using System.Collections.Generic;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>What one templates list scenario made on the ETL host (FDW-8857), and the last answer of the list.</summary>
internal sealed class TemplateListState
{
    /// <summary>Gets or sets the name of the tag the scenario made.</summary>
    internal string? Tag { get; set; }

    /// <summary>Gets the templates the scenario made, by the role they play in it: <c>tagged</c> or <c>untagged</c>.</summary>
    internal Dictionary<string, string> Templates { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets or sets the last answer of the list.</summary>
    internal Answer? Last { get; set; }

    /// <summary>Gets the last answer, which a step that checks it needs.</summary>
    internal Answer Answered => Last ?? throw new InvalidOperationException("The scenario checks the templates answer before it asks for the list.");

    /// <summary>Gets the name of the tag, which a step after its creation needs.</summary>
    internal string MadeTag => Tag ?? throw new InvalidOperationException("The scenario uses its tag before it made one.");

    /// <summary>Gets the name of the template that plays the role, which a step after its creation needs.</summary>
    internal string Template(string role) =>
        Templates.TryGetValue(role, out var name) ? name : throw new InvalidOperationException($"The scenario made no '{role}' template.");
}
