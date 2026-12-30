using System.Collections.Generic;
using Fdw.Operations.Endpoints.Fields;

namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>One member of an evaluation type's configuration (FDW-9546), as the console builds its form from it.</summary>
public sealed class EvaluationConfigurationFieldResponse
{
    /// <summary>Gets or sets the member's name, as the configuration object states it.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the name of the type of its value: String, Int64, Double and so on. A member stated as a list of texts says String.</summary>
    public string ValueType { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether every evaluation of the type states it.</summary>
    public bool IsRequired { get; set; }

    /// <summary>Gets or sets what the member says.</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>Gets or sets the values the member takes, when it takes one of a set; empty for the rest.</summary>
    public IReadOnlyList<string> Choices { get; set; } = [];

    /// <summary>Gets or sets how the field is stated: Value, ValueList, ObjectList or Reference (FDW-9675).</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>Gets or sets whether the field holds several values, stated as an array.</summary>
    public bool IsList { get; set; }

    /// <summary>Gets or sets the members of each object, for an ObjectList; none for any other kind.</summary>
    public IReadOnlyList<ConfigurationMemberResponse> Fields { get; set; } = [];

    /// <summary>Gets or sets what the field points at, for a Reference; null for any other kind.</summary>
    public ConfigurationFieldReferenceResponse? Reference { get; set; }
}
