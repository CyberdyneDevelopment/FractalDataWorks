using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Results;
using System.Threading;
using System.Threading.Tasks;

namespace Fdw.Data.DataSets.Abstractions;

/// <summary>
/// Builds a live <see cref="IDataSet"/> runtime from a <see cref="DomainConfiguration"/>.
/// </summary>
/// <remarks>
/// The mirror of <c>IDataStoreBuilder</c>: configuration goes in, the thing it describes comes out.
/// Choosing <em>which</em> configuration belongs to the service that reads it, not to the builder.
/// <para>
/// It uses the Sources already composed onto the configuration to construct
/// <see cref="IDataSetSource"/> and <see cref="IDataSetJoin"/> instances, takes the
/// <see cref="IDataSetCompositionType"/> the data set states (FDW-6946; never inferred from its joins), and assembles the graph.
/// </para>
/// </remarks>
[ReturnsResultCodeRange(20000, 29999)]
[ReturnsResultCodeRange(60000, 69999)]
[ReturnsResultCodeRange(90000, 99999)]
public interface IDataSetBuilder
{
    /// <summary>Supplies the configuration to build from.</summary>
    /// <param name="dataSetConfig">The dataset's configuration.</param>
    Result Configure(IDataSetImplementationConfiguration dataSetConfig);

    /// <summary>Builds the dataset the supplied configuration describes.</summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    Task<Result<IDataSet>> Build(CancellationToken cancellationToken = default);
}
