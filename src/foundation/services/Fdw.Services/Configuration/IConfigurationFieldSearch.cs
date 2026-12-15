using System.Collections.Generic;

namespace Fdw.Services.Configuration;

/// <summary>
/// What a domain provider declares so its list can be searched by the fields of its domain record (RUI-1642). A searched query on a provider that declares
/// nothing is refused. A domain whose things have descriptions declares <see cref="IConfigurationListSearch"/>, which searches those too.
/// </summary>
public interface IConfigurationFieldSearch
{
    /// <summary>Gets the domain record fields the searched text is looked for in.</summary>
    IReadOnlyList<string> SearchedFields { get; }
}
