using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Documents.Records.Abstractions.Commands;
using Fdw.Documents.Records.Abstractions.Definitions;
using Fdw.Results;

namespace Fdw.Documents.Records;

/// <summary>
/// <see cref="IDocumentDefinitions{T}"/> of one kind, read with that kind's command from the organization's DocumentRecord connection (FDW-3673),
/// and saved or removed by the kind's name. A save is refused below a level that locked the code, as <see cref="ScopedDefinitions.MayDefine{T}"/> rules.
/// </summary>
/// <typeparam name="T">The kind of definition.</typeparam>
internal sealed class ConnectionDocumentDefinitions<T> : IDocumentDefinitions<T>
    where T : IScopedDefinition
{
    private readonly DocumentRecordCommandRunner _runner;
    private readonly string _kind;
    private readonly Func<Guid, Guid?, IDocumentRecordCommand<IReadOnlyList<T>>> _read;

    /// <summary>Initializes a new instance of the <see cref="ConnectionDocumentDefinitions{T}"/> class.</summary>
    /// <param name="runner">Sends the commands for the store's tenant and organization.</param>
    /// <param name="kind">The kind's name, one of <see cref="DefinitionKinds"/>.</param>
    /// <param name="read">Makes the kind's read command for a tenant and, when named, an organization.</param>
    public ConnectionDocumentDefinitions(DocumentRecordCommandRunner runner, string kind, Func<Guid, Guid?, IDocumentRecordCommand<IReadOnlyList<T>>> read)
    {
        _runner = runner;
        _kind = kind;
        _read = read;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IReadOnlyList<T>>> Rows(Guid tenantId, Guid? organizationId, CancellationToken cancellationToken = default) =>
        _runner.Run(tenantId, organizationId, _read(tenantId, organizationId), cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Save(T definition, CancellationToken cancellationToken = default)
    {
        if (definition.TenantId is not { } tenantId)
        {
            return _runner.Refused<bool>("SaveDocumentDefinition", $"the {_kind} '{definition.Code}' is the platform's, which no organization's store saves").WithoutValue();
        }

        var rows = await Rows(tenantId, definition.OrganizationId, cancellationToken).ConfigureAwait(false);
        if (!rows.IsSuccess && !rows.IsNone)
        {
            return rows.WithoutValue();
        }

        var allowed = ScopedDefinitions.MayDefine(rows.HasSucceeded(out var rowValues) && rowValues is not null ? rowValues : [], definition.TenantId, definition.OrganizationId, definition.Code, definition.Locked, _runner.Logger);
        if (!allowed.IsSuccess)
        {
            return allowed;
        }

        return (await _runner.Run(tenantId, definition.OrganizationId, new SaveDocumentDefinitionCommand(_kind, definition), cancellationToken).ConfigureAwait(false)).WithoutValue();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Remove(Guid tenantId, Guid? organizationId, Guid definitionId, CancellationToken cancellationToken = default) =>
        (await _runner.Run(tenantId, organizationId, new RemoveDocumentDefinitionCommand(_kind, tenantId, organizationId, definitionId), cancellationToken).ConfigureAwait(false)).WithoutValue();
}
