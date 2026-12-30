using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data;

/// <summary>The label of a workspace resource or a note whose subject is a data view: the data view's name (FDW-9321).</summary>
/// <remarks>
/// A data view is a variation of kind <c>DataView</c>, a data set a user owns, so this package states its label as it does for the data set. A variation a workspace owns (kind
/// <c>Scoped</c>) is not a data view and is absent from the answer, so it is not attached as one.
/// </remarks>
public sealed class DataViewSubjectLabelSource : IWorkspaceSubjectLabelSource
{
    private readonly Func<IDataSetVariationConfigurationProvider> _variations;
    private readonly ILogger<DataViewSubjectLabelSource> _logger;

    /// <summary>Initializes a new instance of the <see cref="DataViewSubjectLabelSource"/> class.</summary>
    /// <param name="variations">Gives the provider that reads the variations, asked for at the first read and not when the source is built.</param>
    /// <param name="logger">The logger.</param>
    /// <remarks>Given as a function for the reason <see cref="DataStoreSubjectLabelSource"/> is: building the source must not build the provider.</remarks>
    public DataViewSubjectLabelSource(Func<IDataSetVariationConfigurationProvider> variations, ILogger<DataViewSubjectLabelSource>? logger = null)
    {
        _variations = variations;
        _logger = logger ?? NullLogger<DataViewSubjectLabelSource>.Instance;
    }

    /// <inheritdoc />
    public string Kind => DataViewItemType.KindName;

    /// <inheritdoc />
    /// <remarks>One read for all the variations of a list; only those of kind <c>DataView</c> are labelled.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyDictionary<Guid, string>>> Labels(IReadOnlyCollection<Guid> subjectIds, CancellationToken cancellationToken = default)
    {
        var read = await _variations().Get(subjectIds, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.IsCancelled)
            return read.PassUp<IReadOnlyDictionary<Guid, string>>();

        // A read that succeeds with no list is a fault of the provider, never answered as "no data view has a label".
        if (!read.HasSucceeded(out var readValue) || readValue is null)
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceLoadReturnedNoValue"), _logger, ResultDetails.Create("name", Kind));
        }

        return Result<IReadOnlyDictionary<Guid, string>>.Succeeded(
            readValue
                .Where(variation => string.Equals(variation.VariationKind, VariationKinds.DataView, StringComparison.Ordinal) && variation.Name.Length > 0)
                .ToDictionary(variation => variation.Id, variation => variation.Name));
    }
}
