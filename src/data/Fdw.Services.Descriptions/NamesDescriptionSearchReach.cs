using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Descriptions;

/// <summary>A search reaches names only.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DescriptionSearchReaches), "Names")]
public sealed class NamesDescriptionSearchReach : DescriptionSearchReachBase
{
    /// <summary>Initializes a new instance of the <see cref="NamesDescriptionSearchReach"/> class.</summary>
    public NamesDescriptionSearchReach()
        : base("Names", false, false)
    {
    }
}
