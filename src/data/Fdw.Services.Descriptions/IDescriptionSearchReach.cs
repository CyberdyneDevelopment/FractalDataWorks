using Fdw.Collections;

namespace Fdw.Services.Descriptions;

/// <summary>How far a domain list's search reaches into descriptions: a value of the <c>DescriptionSearchReach</c> setting (FDW-8143).</summary>
public interface IDescriptionSearchReach : ITypeOption<int, DescriptionSearchReachBase>
{
    /// <summary>Gets whether the search looks in a thing's own description.</summary>
    bool OwnDescription { get; }

    /// <summary>Gets whether the search looks in the descriptions of what a thing contains.</summary>
    bool ContainedDescriptions { get; }
}
