using Fdw.Collections;

namespace Fdw.Data.Abstractions;

/// <summary>
/// Defines how a <see cref="IDataSet"/> composes its sources into a unified result.
/// </summary>
/// <remarks>
/// Inherits Id, Name, and Description from ITypeOption, and how many sources it takes and whether it is made of joins from
/// <see cref="IDataSetCompositionShape"/>.
/// </remarks>
public interface IDataSetCompositionType : ITypeOption<int, DataSetCompositionTypeBase>, IDataSetCompositionShape
{
}
