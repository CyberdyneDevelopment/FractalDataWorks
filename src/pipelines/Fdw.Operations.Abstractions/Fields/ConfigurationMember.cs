using System;
using System.Collections.Generic;

namespace Fdw.Operations.Abstractions.Fields;

/// <summary>One member of an object a configuration field holds (FDW-9675): a field's description, one level down.</summary>
/// <param name="Name">The member name, as the configuration states it.</param>
/// <param name="ValueType">The type of the value.</param>
/// <param name="IsRequired">Whether every object states it.</param>
/// <param name="Description">What the member says.</param>
/// <param name="Choices">The values the member takes, for a member that takes the name of an option of a collection; empty for the rest.</param>
/// <param name="Kind">How the member is stated.</param>
/// <param name="Fields">The members of each object, for an ObjectList; empty for every other kind.</param>
/// <param name="Reference">What the member points at, for a Reference; null for every other kind.</param>
public sealed record ConfigurationMember(
    string Name,
    Type ValueType,
    bool IsRequired,
    string Description,
    IReadOnlyList<string> Choices,
    IConfigurationFieldKind Kind,
    IReadOnlyList<ConfigurationMember> Fields,
    ConfigurationFieldReference? Reference)
{
    /// <summary>Initializes a new instance of the <see cref="ConfigurationMember"/> class for one value.</summary>
    /// <param name="name">The member name.</param>
    /// <param name="valueType">The type of the value.</param>
    /// <param name="isRequired">Whether every object states it.</param>
    /// <param name="description">What the member says.</param>
    /// <param name="choices">The values the member takes, or none.</param>
    public ConfigurationMember(string name, Type valueType, bool isRequired, string description, IReadOnlyList<string> choices)
        : this(name, valueType, isRequired, description, choices, ConfigurationFieldKinds.ByName("Value"), [], null)
    {
    }
}
