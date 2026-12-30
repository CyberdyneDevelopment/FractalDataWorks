using Fdw.Collections;

namespace Fdw.Operations.Abstractions.Fields;

/// <summary>Base class for the options of <see cref="ConfigurationReferenceDomains"/> (FDW-9675), using the CRTP pattern.</summary>
public abstract class ConfigurationReferenceDomainBase : TypeOptionBase<ConfigurationReferenceDomainBase>, IConfigurationReferenceDomain
{
    /// <summary>Initializes a new instance of the <see cref="ConfigurationReferenceDomainBase"/> class.</summary>
    /// <param name="name">The option name, as the types routes state it.</param>
    /// <param name="description">What the items are.</param>
    /// <param name="route">The route a picker lists the items from.</param>
    protected ConfigurationReferenceDomainBase(string name, string description, string route)
        : base(name, name, description, "ConfigurationReferenceDomains")
    {
        Route = route;
    }

    /// <inheritdoc/>
    public string Route { get; }
}
