using Fdw.Collections;

namespace Fdw.Operations.Abstractions.Fields;

/// <summary>The kind of a configuration field of an evaluation or policy type (FDW-9675): how its value is stated, and what else the field says about it.</summary>
public interface IConfigurationFieldKind : ITypeOption<int, IConfigurationFieldKind>
{
    /// <summary>Gets whether the member holds several values, stated as an array.</summary>
    bool IsList { get; }

    /// <summary>Gets whether the member's values are objects, each with the fields the field lists.</summary>
    bool HasFields { get; }

    /// <summary>Gets whether the member holds the Id of another item, which the field's reference says.</summary>
    bool HasReference { get; }
}
