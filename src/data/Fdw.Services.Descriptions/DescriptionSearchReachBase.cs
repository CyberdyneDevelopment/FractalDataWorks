using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;

namespace Fdw.Services.Descriptions;

/// <summary>The base of every option of <see cref="DescriptionSearchReaches"/>.</summary>
[ExcludeFromCodeCoverage]
public abstract class DescriptionSearchReachBase : TypeOptionBase<DescriptionSearchReachBase>, IDescriptionSearchReach
{
    /// <summary>Initializes a new instance of the <see cref="DescriptionSearchReachBase"/> class.</summary>
    /// <param name="name">The setting value that states this reach.</param>
    /// <param name="ownDescription">Whether the search looks in a thing's own description.</param>
    /// <param name="containedDescriptions">Whether it looks in the descriptions of what a thing contains.</param>
    protected DescriptionSearchReachBase(string name, bool ownDescription, bool containedDescriptions)
        : base(name)
    {
        OwnDescription = ownDescription;
        ContainedDescriptions = containedDescriptions;
    }

    /// <inheritdoc />
    public bool OwnDescription { get; }

    /// <inheritdoc />
    public bool ContainedDescriptions { get; }
}
