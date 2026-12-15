using Fdw.Collections;

namespace Fdw.Operations.Abstractions.Fields;

/// <summary>What a Reference field of an evaluation or policy type points at (FDW-9675).</summary>
public interface IConfigurationReferenceDomain : ITypeOption<int, IConfigurationReferenceDomain>
{
    /// <summary>Gets the route a picker lists the items from, as the API states it.</summary>
    string Route { get; }
}
