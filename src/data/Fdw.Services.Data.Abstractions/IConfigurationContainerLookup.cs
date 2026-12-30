using System.Collections.Generic;
using Fdw.Data.Abstractions;
using Fdw.Results;

namespace Fdw.Services.Data.Abstractions;

/// <summary>
/// Resolves <see cref="IDataContainer"/> nodes from the IDataStore tree by configuration type name
/// or by section path (category). Used by configuration endpoints as the authoritative source
/// of schema and table metadata — replacing the deleted <c>IConfigurationType</c> path.
/// </summary>
/// <remarks>
/// Why: After Wave C5 removes IConfigurationType, configuration endpoint base classes need another
/// way to find the right schema/table for a given configuration type name. This lookup walks the
/// Lazy&lt;IReadOnlyList&lt;IDataStore&gt;&gt; tree and matches by container Name (table) and,
/// for ByCategory, by container SectionPath discriminator metadata.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IConfigurationContainerLookup
{
    /// <summary>
    /// Returns the <see cref="IDataContainer"/> whose name matches <paramref name="configTypeName"/>.
    /// </summary>
    /// <param name="configTypeName">
    /// The configuration type name (e.g., "MsSqlConnection", "JwtAuthentication").
    /// Matched case-insensitively against <see cref="IDataNode.Name"/>.
    /// </param>
    /// <returns>
    /// Success with the matching container; or a failure when none matches or a declared connection's gateway cannot be had.
    /// </returns>
    Result<IDataContainer> Get(string configTypeName);

    /// <summary>
    /// Returns all <see cref="IDataContainer"/> nodes across all stores and paths.
    /// </summary>
    /// <returns>All containers in the ctrl-tier data store tree, or the failure of a declared connection's gateway that cannot be had.</returns>
    Result<IReadOnlyList<IDataContainer>> All();

    /// <summary>
    /// Returns all <see cref="IDataContainer"/> nodes whose <c>SectionPath</c> metadata matches
    /// the given <paramref name="sectionPath"/>.
    /// </summary>
    /// <param name="sectionPath">
    /// The IConfiguration section path (e.g., "Connections", "DataSets") to filter by.
    /// </param>
    /// <returns>All matching containers, an empty list if none match, or the failure of a declared connection's gateway that cannot be had.</returns>
    Result<IReadOnlyList<IDataContainer>> ByCategory(string sectionPath);
}
