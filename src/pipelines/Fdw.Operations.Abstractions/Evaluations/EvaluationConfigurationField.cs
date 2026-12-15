using System;
using System.Collections.Generic;
using Fdw.Operations.Abstractions.Fields;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>One member of an evaluation type's configuration (FDW-9499), as the types route answers it and the console builds its form from it.</summary>
/// <param name="Name">The member name, as the configuration states it.</param>
/// <param name="ValueType">The type of the value.</param>
/// <param name="IsRequired">Whether every evaluation of the type states it.</param>
/// <param name="Description">What the member says.</param>
/// <param name="Choices">The values the member takes, for a member that takes the name of an option of a collection; empty for the rest.</param>
/// <param name="Kind">How the member is stated (FDW-9675).</param>
/// <param name="Fields">The members of each object, for an ObjectList; empty for every other kind.</param>
/// <param name="Reference">What the member points at, for a Reference; null for every other kind.</param>
public sealed record EvaluationConfigurationField(
    string Name,
    Type ValueType,
    bool IsRequired,
    string Description,
    IReadOnlyList<string> Choices,
    IConfigurationFieldKind Kind,
    IReadOnlyList<ConfigurationMember> Fields,
    ConfigurationFieldReference? Reference)
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationConfigurationField"/> class for one value.</summary>
    /// <param name="name">The member name.</param>
    /// <param name="valueType">The type of the value.</param>
    /// <param name="isRequired">Whether every evaluation of the type states it.</param>
    /// <param name="description">What the member says.</param>
    /// <param name="choices">The values the member takes, or none.</param>
    public EvaluationConfigurationField(string name, Type valueType, bool isRequired, string description, IReadOnlyList<string> choices)
        : this(name, valueType, isRequired, description, choices, ConfigurationFieldKinds.ByName("Value"), [], null)
    {
    }
}
