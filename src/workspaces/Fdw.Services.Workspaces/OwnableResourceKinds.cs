using System;
using System.Linq;
using Fdw.Services.Workspaces.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>
/// The workspace resource kinds that state they can be owned (FDW-8980). Every write of an <c>Owns</c> link asks the kind, so the kinds that can be owned are read from the
/// collection each time a refusal says which they are, and no list of them is kept in code.
/// </summary>
public static class OwnableResourceKinds
{
    /// <summary>Gets the names of the kinds that can be owned, in name order, as a refusal lists them.</summary>
    /// <returns>The names, comma separated.</returns>
    public static string Names() =>
        string.Join(", ", WorkspaceResourceKinds.All().Where(kind => kind.CanBeOwned).Select(kind => kind.Name).OrderBy(name => name, StringComparer.Ordinal));
}
