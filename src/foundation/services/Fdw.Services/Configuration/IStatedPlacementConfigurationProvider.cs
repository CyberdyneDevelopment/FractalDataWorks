using Fdw.Configuration;

namespace Fdw.Services.Configuration;

/// <summary>
/// Declares how a member of a placed provider is placed in the workspace its write states (<see cref="StatedPlacement"/>, FDW-9475), when that is not the provider's one placement kind.
/// </summary>
/// <typeparam name="TImplementationConfiguration">The domain's implementation contract.</typeparam>
/// <remarks>
/// A placed provider (<see cref="IPlacedConfigurationProvider{TImplementationConfiguration}"/>) that does not implement this places a stated member as its
/// <see cref="IPlacedConfigurationProvider{TImplementationConfiguration}.PlacementKind"/>, and only a member that <see cref="IPlacedConfigurationProvider{TImplementationConfiguration}.Needs"/>
/// placing. A domain whose implementations are workspace resources of more than one kind states both here. For example, a data set is a <c>DataSet</c>, and a variation of one,
/// which is never placed by default, is owned as a <c>DataView</c>. A statement opened for the kind this answers is taken by the member; one opened for another kind is not.
/// </remarks>
public interface IStatedPlacementConfigurationProvider<in TImplementationConfiguration>
    where TImplementationConfiguration : IImplementationConfiguration
{
    /// <summary>Gets the kind a member being made is placed as when its write states a workspace.</summary>
    /// <param name="record">The member being made.</param>
    /// <returns>The kind, as the workspace resource kinds name it.</returns>
    string StatedPlacementKind(TImplementationConfiguration record);

    /// <summary>Gets whether a member being made may be placed in a workspace its write states: false for one that already states an owner of its own.</summary>
    /// <param name="record">The member being made.</param>
    /// <returns>True when the stated workspace may own it; false refuses the write, never placing it elsewhere.</returns>
    bool TakesStatedPlace(TImplementationConfiguration record);
}
