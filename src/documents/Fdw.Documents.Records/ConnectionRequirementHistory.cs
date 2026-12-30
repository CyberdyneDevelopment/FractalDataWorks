using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Documents.Records.Abstractions;
using Fdw.Documents.Records.Abstractions.Commands;
using Fdw.Results;

namespace Fdw.Documents.Records;

/// <summary><see cref="IRequirementHistory"/> carried out as document record commands on the organization's DocumentRecord connection.</summary>
internal sealed class ConnectionRequirementHistory : IRequirementHistory
{
    private readonly DocumentRecordCommandRunner _runner;

    /// <summary>Initializes a new instance of the <see cref="ConnectionRequirementHistory"/> class.</summary>
    /// <param name="runner">Sends the commands for the store's organization.</param>
    public ConnectionRequirementHistory(DocumentRecordCommandRunner runner)
    {
        _runner = runner;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IReadOnlyList<IRequirementEvent>>> List(Guid organizationId, Guid requirementId, CancellationToken cancellationToken = default) =>
        _runner.Run(organizationId, new ListRequirementEventsCommand(organizationId, requirementId), cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Record(Guid organizationId, IRequirementEvent step, CancellationToken cancellationToken = default) =>
        (await _runner.Run(organizationId, new RecordRequirementEventCommand(organizationId, step), cancellationToken).ConfigureAwait(false)).WithoutValue();
}
