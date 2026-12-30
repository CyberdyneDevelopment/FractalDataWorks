using System.Collections.Generic;
using Fdw.Configuration;

namespace Fdw.Services.Configuration;

/// <summary>
/// Declares which kinds of workspace link a member of a placed provider can be named by, when that is not the one kind the provider places (FDW-8740).
/// </summary>
/// <typeparam name="TImplementationConfiguration">The domain's implementation contract.</typeparam>
/// <remarks>
/// A provider that is placed (<see cref="IPlacedConfigurationProvider{TImplementationConfiguration}"/>) is unplaced, on delete, from the one kind it places. A domain whose
/// implementations are attached to workspaces as more than one kind (a data set is a <c>DataSet</c>; a variation of one is attached as a <c>DataView</c>) states them here, so a
/// delete takes away every link the member can have, not only the placed kind's. A provider that does not implement this is unplaced from its placement kind alone.
/// </remarks>
public interface IWorkspaceLinkedConfigurationProvider<in TImplementationConfiguration>
    where TImplementationConfiguration : IImplementationConfiguration
{
    /// <summary>Gets the kinds of workspace link a member of an implementation can be named by.</summary>
    /// <param name="implementation">The implementation of the member being deleted.</param>
    /// <returns>The kind names, as the workspace resource kinds name them; never empty.</returns>
    IReadOnlyList<string> LinkKinds(string implementation);

    /// <summary>Gets the kinds of workspace link the members of every implementation can have.</summary>
    /// <returns>The kinds; never empty.</returns>
    IReadOnlyList<string> LinkKinds();
}
