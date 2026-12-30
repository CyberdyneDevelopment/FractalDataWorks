using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data;

/// <summary>The label of a workspace resource or a note whose subject is a connection: the connection's name (FDW-10411).</summary>
/// <remarks>The connections package cannot reference the workspaces package, so its label is here.</remarks>
public sealed class ConnectionSubjectLabelSource : IWorkspaceSubjectLabelSource
{
    private readonly Func<IDomainRecordProvider<ConnectionDomainConfiguration>> _connections;
    private readonly ILogger<ConnectionSubjectLabelSource> _logger;

    /// <summary>Initializes a new instance of the <see cref="ConnectionSubjectLabelSource"/> class.</summary>
    /// <param name="connections">Gives the provider that reads the connections, asked for at the first read.</param>
    /// <param name="logger">The logger.</param>
    public ConnectionSubjectLabelSource(Func<IDomainRecordProvider<ConnectionDomainConfiguration>> connections, ILogger<ConnectionSubjectLabelSource>? logger = null)
    {
        _connections = connections;
        _logger = logger ?? NullLogger<ConnectionSubjectLabelSource>.Instance;
    }

    /// <inheritdoc />
    public string Kind => ConnectionItemType.KindName;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyDictionary<Guid, string>>> Labels(IReadOnlyCollection<Guid> subjectIds, CancellationToken cancellationToken = default)
    {
        var read = await _connections().Get(subjectIds, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue))
            return read.PassUp<IReadOnlyDictionary<Guid, string>>();

        if (readValue is null)
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceLoadReturnedNoValue"), _logger, ResultDetails.Create("name", Kind));
        }

        return Result<IReadOnlyDictionary<Guid, string>>.Succeeded(
            readValue.Where(connection => connection.Name.Length > 0).ToDictionary(connection => connection.Id, connection => connection.Name));
    }
}
