using System.Collections.Generic;
using Fdw.Services.Descriptions;

namespace Fdw.Services.Configuration;

/// <summary>
/// What a domain provider declares so its list can be searched (FDW-8143): the fields of the domain record the searched text is looked for in, and the
/// descriptions of its things and of what they contain. A searched query on a provider that declares nothing is refused.
/// </summary>
public interface IConfigurationListSearch
{
    /// <summary>Gets the domain record fields the searched text is looked for in.</summary>
    IReadOnlyList<string> SearchedFields { get; }

    /// <summary>Gets the description type of the domain's own things.</summary>
    string DescriptionType { get; }

    /// <summary>Gets the description types of what the domain's things contain, each owned by the thing.</summary>
    IReadOnlyList<string> ContainedDescriptionTypes { get; }

    /// <summary>Gets the descriptions service's query parts.</summary>
    IDescriptionQueries Descriptions { get; }
}
