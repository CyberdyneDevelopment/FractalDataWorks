using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Sql.Workspace;

/// <summary>Default <see cref="ISqlWorkspaceFactory"/> backed by <see cref="SqlWorkspace.Load"/>.</summary>
public sealed class SqlWorkspaceFactory : ISqlWorkspaceFactory
{
    private readonly ILogger<SqlWorkspace> _logger;

    public SqlWorkspaceFactory(ILogger<SqlWorkspace>? logger = null)
    {
        _logger = logger ?? NullLogger<SqlWorkspace>.Instance;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(30000, 39999)]
    [ReturnsResultCodeRange(70000, 79999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public Task<Result<ISqlWorkspace>> Load(string sqlprojPath, CancellationToken cancellationToken = default)
        => SqlWorkspace.Load(sqlprojPath, _logger, cancellationToken);
}
