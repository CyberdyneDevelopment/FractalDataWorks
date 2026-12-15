using Fdw.Collections;

namespace Fdw.Operations.Abstractions.Fields;

/// <summary>Base class for the options of <see cref="ConfigurationFieldKinds"/> (FDW-9675), using the CRTP pattern.</summary>
public abstract class ConfigurationFieldKindBase : TypeOptionBase<ConfigurationFieldKindBase>, IConfigurationFieldKind
{
    /// <summary>Initializes a new instance of the <see cref="ConfigurationFieldKindBase"/> class.</summary>
    /// <param name="name">The option name, as the types routes state it.</param>
    /// <param name="description">What a field of the kind holds.</param>
    /// <param name="isList">Whether the member holds several values.</param>
    /// <param name="hasFields">Whether the member's values are objects with fields of their own.</param>
    /// <param name="hasReference">Whether the member holds the Id of another item.</param>
    protected ConfigurationFieldKindBase(string name, string description, bool isList, bool hasFields, bool hasReference)
        : base(name, name, description, "ConfigurationFieldKinds")
    {
        IsList = isList;
        HasFields = hasFields;
        HasReference = hasReference;
    }

    /// <inheritdoc/>
    public bool IsList { get; }

    /// <inheritdoc/>
    public bool HasFields { get; }

    /// <inheritdoc/>
    public bool HasReference { get; }
}
