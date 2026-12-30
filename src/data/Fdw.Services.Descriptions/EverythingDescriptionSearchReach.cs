using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Descriptions;

/// <summary>A search reaches names, the thing's own description and the descriptions of what it contains.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DescriptionSearchReaches), "Everything")]
public sealed class EverythingDescriptionSearchReach : DescriptionSearchReachBase
{
    /// <summary>Initializes a new instance of the <see cref="EverythingDescriptionSearchReach"/> class.</summary>
    public EverythingDescriptionSearchReach()
        : base("Everything", true, true)
    {
    }
}
