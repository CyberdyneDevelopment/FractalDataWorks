using Fdw.Collections;

namespace Fdw.Testing.Results.Abstractions.PointGroupOptions;

/// <summary>Base for the groups test points are counted in.</summary>
public abstract class PointGroupBase : TypeOptionBase<PointGroupBase>, IPointGroup
{
    /// <summary>Initializes a new instance of the <see cref="PointGroupBase"/> class.</summary>
    /// <param name="name">The group's name, which each scenario outcome states.</param>
    /// <param name="order">Its place when the groups are listed.</param>
    /// <param name="description">Which outcomes it holds and what they say.</param>
    protected PointGroupBase(string name, int order, string description)
        : base(name, displayName: name, description: description, category: "TestPoints")
    {
        Order = order;
    }

    /// <inheritdoc />
    public int Order { get; }
}
