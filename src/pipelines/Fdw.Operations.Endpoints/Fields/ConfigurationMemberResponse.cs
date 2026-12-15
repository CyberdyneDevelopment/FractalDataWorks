using System.Collections.Generic;

namespace Fdw.Operations.Endpoints.Fields;

/// <summary>A member of an object a configuration field holds (FDW-9675): the description of a field, one level down.</summary>
public sealed class ConfigurationMemberResponse
{
    /// <summary>Gets or sets the member's name, as the object states it.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the type of the member's value.</summary>
    public string ValueType { get; set; } = string.Empty;

    /// <summary>Gets or sets whether an object must state the member.</summary>
    public bool IsRequired { get; set; }

    /// <summary>Gets or sets what the member says.</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>Gets or sets the values the member takes, for a member that is a choice; none for any other.</summary>
    public IReadOnlyList<string> Choices { get; set; } = [];

    /// <summary>Gets or sets how the member is stated: Value, ValueList, ObjectList or Reference.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>Gets or sets whether the field holds several values, stated as an array.</summary>
    public bool IsList { get; set; }

    /// <summary>Gets or sets the members of each object, for an ObjectList; none for any other kind.</summary>
    public IReadOnlyList<ConfigurationMemberResponse> Fields { get; set; } = [];

    /// <summary>Gets or sets what the member points at, for a Reference; null for any other kind.</summary>
    public ConfigurationFieldReferenceResponse? Reference { get; set; }
}
