using System.Collections.Generic;

namespace Fdw.Services.Configuration;

/// <summary>
/// Declared by an implementation provider whose own table holds fields a list search of its domain finds a thing by (FDW-8168), such as a workspace's display name
/// and purpose.
/// </summary>
/// <remarks>
/// The domain provider adds, for each provider registered on it that declares this, a condition on that table to the one query that reads the list. The table is
/// found by name in the domain's data store and joined by the key it declares that references the domain table; neither is assumed. A host whose configuration
/// declares the table other than once, or gives it no such key or more than one, is refused as it starts (<c>ImplementationSearchesDeclared</c>).
/// </remarks>
public interface IImplementationListSearch
{
    /// <summary>Gets the implementation table, as the domain's data store declares it.</summary>
    string ContainerName { get; }

    /// <summary>Gets the fields of that table the searched text is looked for in.</summary>
    IReadOnlyList<string> SearchedFields { get; }
}
