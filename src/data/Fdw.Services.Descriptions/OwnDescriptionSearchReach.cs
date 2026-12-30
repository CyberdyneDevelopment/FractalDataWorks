using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Descriptions;

/// <summary>A search reaches names and the thing's own description.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DescriptionSearchReaches), "Own")]
public sealed class OwnDescriptionSearchReach : DescriptionSearchReachBase
{
    /// <summary>Initializes a new instance of the <see cref="OwnDescriptionSearchReach"/> class.</summary>
    public OwnDescriptionSearchReach()
        : base("Own", true, false)
    {
    }
}
