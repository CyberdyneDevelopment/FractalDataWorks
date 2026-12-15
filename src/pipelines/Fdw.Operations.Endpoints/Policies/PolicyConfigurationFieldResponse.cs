using System.Collections.Generic;
using Fdw.Operations.Endpoints.Fields;

namespace Fdw.Operations.Endpoints.Policies;

/// <summary>A field of a policy type's configuration (FDW-9493).</summary>
public sealed class PolicyConfigurationFieldResponse
{
    /// <summary>Gets or sets the field's name, as the configuration object states it.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the type of the field's value.</summary>
    public string ValueType { get; set; } = string.Empty;

    /// <summary>Gets or sets whether a configuration must state the field.</summary>
    public bool IsRequired { get; set; }

    /// <summary>Gets or sets what the field says.</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>Gets or sets the values the field takes, for a field that is a choice; none for any other.</summary>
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
