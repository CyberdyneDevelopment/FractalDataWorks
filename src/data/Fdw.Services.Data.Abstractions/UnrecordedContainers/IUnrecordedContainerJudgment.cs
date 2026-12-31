using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Data.Abstractions;

/// <summary>
/// Judges a container that the caller's recorded read did not find (FDW-7988): the one judgment the start check of a run and the run itself use.
/// </summary>
/// <remarks>
/// It reads the setting <c>UnrecordedContainersInRuns</c> for the caller's tenant first; refused, nothing else is read. Allowed: the store and the path must be
/// recorded and visible to the caller, and the table must not be recorded where the caller cannot see it. "Recorded" is judged by the table's physical
/// place: a current container of that name, compared without regard to case, under a path with the same path value, in this store or in another store on
/// the same connection. That read is made with system elevation to answer yes or no, and nothing of it reaches the caller. It never opens the connection.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IUnrecordedContainerJudgment
{
    /// <summary>Judges a container the caller's recorded read did not find.</summary>
    /// <param name="dataStoreName">The data store.</param>
    /// <param name="pathName">The path, by name.</param>
    /// <param name="containerName">The container.</param>
    /// <param name="cancellationToken">Cancels the reads; a cancel is passed up as a cancel.</param>
    /// <returns>The standing; a failure when a read broke or the setting could not be read, which is never answered as a refusal or as "not recorded".</returns>
    Task<Result<UnrecordedContainerStanding>> Judge(
        string dataStoreName, string pathName, string containerName, CancellationToken cancellationToken = default);
}
