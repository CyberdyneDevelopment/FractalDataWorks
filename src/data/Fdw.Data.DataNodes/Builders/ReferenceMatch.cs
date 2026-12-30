namespace Fdw.Services.Data.Builders;

/// <summary>A container a foreign key may be referencing: the data store that holds it and where it sits there (FDW-9967).</summary>
/// <param name="Store">The data store that holds the container.</param>
/// <param name="Address">The container's path and name in that store.</param>
internal sealed record ReferenceMatch(StoreInBuild Store, ContainerAddress Address)
{
    /// <summary>Gets the container's configuration and fields.</summary>
    public BuiltContainer Built => Store.Built[Address];
}
