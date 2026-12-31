using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data;

/// <summary>The label of a workspace resource or a note whose subject is a data store: the data store's name (FDW-9321).</summary>
/// <remarks>
/// The data store is this package's own resource kind (<c>DataStoreItemType</c>), so this package states its label and registers the source, as it does for the data set. A workspace
/// attaches a data store through the label this states, and a note about one is labelled by it.
/// </remarks>
public sealed class DataStoreSubjectLabelSource : IWorkspaceSubjectLabelSource
{
    private readonly Func<IDataStoreConfigurationProvider> _stores;
    private readonly ILogger<DataStoreSubjectLabelSource> _logger;

    /// <summary>Initializes a new instance of the <see cref="DataStoreSubjectLabelSource"/> class.</summary>
    /// <param name="stores">Gives the provider that reads the data stores, asked for at the first read and not when the source is built.</param>
    /// <param name="logger">The logger.</param>
    /// <remarks>
    /// The workspace service type builds every source at Initialize to check that a kind has one (<c>WorkspaceSubjectLabelSources.Check</c>), which may be before the
    /// data store service type attaches the provider. Building this source must not build that provider, so the provider is given as a function.
    /// </remarks>
    public DataStoreSubjectLabelSource(Func<IDataStoreConfigurationProvider> stores, ILogger<DataStoreSubjectLabelSource>? logger = null)
    {
        _stores = stores;
        _logger = logger ?? NullLogger<DataStoreSubjectLabelSource>.Instance;
    }

    /// <inheritdoc />
    public string Kind => DataStoreItemType.KindName;

    /// <inheritdoc />
    /// <remarks>One read for all the data stores of a list. A data store that was retired has no domain row, so it is absent from the answer, as a retired data set is.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyDictionary<Guid, string>>> Labels(IReadOnlyCollection<Guid> subjectIds, CancellationToken cancellationToken = default)
    {
        var read = await _stores().Get(subjectIds, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.IsCancelled)
            return read.PassUp<IReadOnlyDictionary<Guid, string>>();

        // A read that succeeds with no list is a fault of the provider, never answered as "no data store has a label".
        if (!read.HasSucceeded(out var readValue) || readValue is null)
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceLoadReturnedNoValue"), _logger, ResultDetails.Create("name", Kind));
        }

        return Result<IReadOnlyDictionary<Guid, string>>.Succeeded(
            readValue.Where(store => store.Name.Length > 0).ToDictionary(store => store.Id, store => store.Name));
    }
}
