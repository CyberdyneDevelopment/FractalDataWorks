using System.Collections.Generic;
using Fdw.Configuration;

namespace Fdw.Services.Configuration;

/// <summary>What a placed provider's members are placed and linked as.</summary>
internal static class PlacedConfigurationProviders
{
    /// <summary>The kind a member is placed as in a workspace its write states.</summary>
    /// <typeparam name="TImplementationConfiguration">The domain's implementation contract.</typeparam>
    /// <param name="placing">The provider.</param>
    /// <param name="record">The member.</param>
    /// <returns>The provider's own answer for the member when it gives one, otherwise its placement kind.</returns>
    public static string StatedKind<TImplementationConfiguration>(this IPlacedConfigurationProvider<TImplementationConfiguration> placing, TImplementationConfiguration record)
        where TImplementationConfiguration : IImplementationConfiguration
        => placing is IStatedPlacementConfigurationProvider<TImplementationConfiguration> stating ? stating.StatedPlacementKind(record) : placing.PlacementKind;

    /// <summary>Whether a member may be placed in a workspace its write states.</summary>
    /// <typeparam name="TImplementationConfiguration">The domain's implementation contract.</typeparam>
    /// <param name="placing">The provider.</param>
    /// <param name="record">The member.</param>
    /// <returns>The provider's own answer when it gives one, otherwise whether the member needs placing.</returns>
    public static bool TakesStated<TImplementationConfiguration>(this IPlacedConfigurationProvider<TImplementationConfiguration> placing, TImplementationConfiguration record)
        where TImplementationConfiguration : IImplementationConfiguration
        => placing is IStatedPlacementConfigurationProvider<TImplementationConfiguration> taking ? taking.TakesStatedPlace(record) : placing.Needs(record);

    /// <summary>The kinds a provider's members are linked to workspaces as.</summary>
    /// <typeparam name="TImplementationConfiguration">The domain's implementation contract.</typeparam>
    /// <param name="placing">The provider.</param>
    /// <returns>The kinds.</returns>
    public static IReadOnlyList<string> LinkedAs<TImplementationConfiguration>(this IPlacedConfigurationProvider<TImplementationConfiguration> placing)
        where TImplementationConfiguration : IImplementationConfiguration
        => placing is IWorkspaceLinkedConfigurationProvider<TImplementationConfiguration> linked ? linked.LinkKinds() : [placing.PlacementKind];
}
