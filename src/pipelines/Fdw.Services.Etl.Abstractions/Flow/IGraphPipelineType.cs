namespace Fdw.Services.Etl.Abstractions.Flow;

/// <summary>
/// A pipeline type whose pipelines are graphs of components, and the rule for which components it takes (FDW-10371).
/// </summary>
/// <remarks>
/// The rule is asked when a pipeline is saved or checked as a draft, and again when a run starts, so a row changed outside a save does not run a component its
/// type does not take.
/// </remarks>
public interface IGraphPipelineType
{
    /// <summary>Gets whether a pipeline of this type may hold a component of the given type.</summary>
    /// <param name="componentType">The component type, a <see cref="ComponentTypes"/> option.</param>
    /// <returns><see langword="true"/> when it may.</returns>
    bool Admits(IComponentType componentType);
}
