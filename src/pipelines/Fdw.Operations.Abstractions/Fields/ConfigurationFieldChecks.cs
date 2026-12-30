using System;
using System.Collections.Generic;
using System.Linq;

namespace Fdw.Operations.Abstractions.Fields;

/// <summary>Whether a configuration field says what its kind needs it to say (FDW-9675): children for an ObjectList and for no other kind, a reference for a Reference and for no other kind.</summary>
public static class ConfigurationFieldChecks
{
    /// <summary>What is wrong with a field, or nothing when it agrees with its kind.</summary>
    /// <param name="path">The field's place, for the text: the type's name and the field's name.</param>
    /// <param name="kind">The field's kind.</param>
    /// <param name="fields">The members of each object it holds.</param>
    /// <param name="reference">What it points at.</param>
    /// <returns>The disagreements, each naming its place; empty when there are none.</returns>
    public static IReadOnlyList<string> Disagreements(string path, IConfigurationFieldKind kind, IReadOnlyList<ConfigurationMember> fields, ConfigurationFieldReference? reference)
    {
        List<string> found = [];
        if (kind.HasFields != (fields.Count > 0))
        {
            found.Add($"{path} is of the kind {kind.Name} and {(kind.HasFields ? "lists no fields" : "lists fields")}");
        }

        if (kind.HasReference != (reference is not null))
        {
            found.Add($"{path} is of the kind {kind.Name} and {(kind.HasReference ? "states no reference" : "states a reference")}");
        }

        found.AddRange(fields.SelectMany(member => Disagreements($"{path}.{member.Name}", member.Kind, member.Fields, member.Reference)));
        return found;
    }

    /// <summary>Throws when a field of a type disagrees with its kind: a type with such a field is a mistake in its declaration, found when the type is made.</summary>
    /// <param name="type">The type's name.</param>
    /// <param name="name">The field's name.</param>
    /// <param name="kind">The field's kind.</param>
    /// <param name="fields">The members of each object it holds.</param>
    /// <param name="reference">What it points at.</param>
    /// <exception cref="InvalidOperationException">The field disagrees with its kind.</exception>
    public static void Require(string type, string name, IConfigurationFieldKind kind, IReadOnlyList<ConfigurationMember> fields, ConfigurationFieldReference? reference)
    {
        var found = Disagreements($"{type}.{name}", kind, fields, reference);
        if (found.Count > 0)
        {
            throw new InvalidOperationException(string.Join("; ", found));
        }
    }
}
