using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Documents.Records.Abstractions.Links;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Documents.Records;

/// <summary>
/// <see cref="ILinkTargets"/> for one organization of one tenant, made of the connection's own targets and every <see cref="ILinkTargetSource"/> (FDW-8979): the kinds
/// are all of them, and a target is checked by the one that answers for its kind.
/// </summary>
/// <remarks>
/// A kind with two answerers is refused, whether two sources claim it or a source and the connection (<see cref="LinkTargetSources.Check"/>); nothing is merged and
/// no answerer is preferred. A failure of the connection or of a source is passed up with its own code.
/// </remarks>
internal sealed class ComposedLinkTargets : ILinkTargets
{
    private readonly ILinkTargets _connection;
    private readonly IReadOnlyList<ILinkTargetSource> _sources;
    private readonly Guid _tenantId;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="ComposedLinkTargets"/> class.</summary>
    /// <param name="connection">The organization's DocumentRecord connection's own targets.</param>
    /// <param name="sources">The sources the owning packages registered.</param>
    /// <param name="tenantId">The tenant of the store's organization.</param>
    /// <param name="logger">The logger.</param>
    public ComposedLinkTargets(ILinkTargets connection, IReadOnlyList<ILinkTargetSource> sources, Guid tenantId, ILogger logger)
    {
        _connection = connection;
        _sources = sources;
        _tenantId = tenantId;
        _logger = logger;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<string>>> Kinds(Guid organizationId, CancellationToken cancellationToken = default)
    {
        var own = await _connection.Kinds(organizationId, cancellationToken).ConfigureAwait(false);
        if (!own.IsSuccess && !own.IsNone)
        {
            return own;
        }

        // An answer with no list names no kind of the connection's: the sources' kinds are still the sources', and the link rule reads a missing list as none.
        var ownKinds = own.HasSucceeded(out var ownValue) && ownValue is not null ? ownValue : [];
        var checkedKinds = LinkTargetSources.Check(_sources, ownKinds, _logger);
        return checkedKinds.IsSuccess
            ? Result<IReadOnlyList<string>>.Succeeded([.. ownKinds, .. _sources.SelectMany(source => source.Kinds)])
            : checkedKinds.PassUp<IReadOnlyList<string>>();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<bool>> Exists(Guid organizationId, string targetKind, Guid targetId, CancellationToken cancellationToken = default)
    {
        var source = _sources.FirstOrDefault(candidate => candidate.Kinds.Contains(targetKind, StringComparer.OrdinalIgnoreCase));
        return source is null
            ? await _connection.Exists(organizationId, targetKind, targetId, cancellationToken).ConfigureAwait(false)
            : await source.Exists(_tenantId, organizationId, targetKind, targetId, cancellationToken).ConfigureAwait(false);
    }
}
