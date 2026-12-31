using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Sql.Workspace;

/// <summary>Loads a .sqlproj into an <see cref="ISqlWorkspace"/>.</summary>
public interface ISqlWorkspaceFactory
{
    /// <summary>Loads the .sqlproj at the given path into a workspace.</summary>
    /// <param name="sqlprojPath">The path of the .sqlproj file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A result containing the loaded workspace, or a failure.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<ISqlWorkspace>> Load(string sqlprojPath, CancellationToken cancellationToken = default);
}
