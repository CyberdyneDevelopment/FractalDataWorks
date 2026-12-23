namespace Fdw.Services.Etl.Abstractions.Flow;

/// <summary>
/// A component type that looks after a data store and moves no rows (FDW-10371): it rebuilds an index, refreshes statistics or purges old rows. Only a pipeline
/// type that takes maintenance steps runs one (<see cref="IGraphPipelineType.Admits"/>).
/// </summary>
/// <remarks>
/// Why a marker on the type and not a list of names: a package adds its own maintenance step by declaring it, and every pipeline type's rule covers it with no change.
/// </remarks>
public interface IMaintenanceComponentType : IComponentType
{
}
