using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;

namespace Fdw.Services.Data.DataOwners;

/// <summary>Judges the owner a create or an update of a data set states, before anything is written (FDW-8785).</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IDataSetOwnerChecks
{
    /// <summary>Checks a stated owner.</summary>
    /// <param name="dataSetName">The data set the owner is stated for.</param>
    /// <param name="stated">The owner the write states.</param>
    /// <param name="stored">The owner the data set has now, or null for one that is being made or has none; a stated owner that is the stored one is not judged again.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success when the owner may be written; otherwise why not, with the code of the check that refused it.</returns>
    Task<Result> Check(string dataSetName, DataSetOwner stated, DataSetOwner? stored, CancellationToken cancellationToken = default);
}
