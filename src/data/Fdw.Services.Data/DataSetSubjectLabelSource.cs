using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data;

/// <summary>The label of a workspace note whose subject is a data set: the data set's name (FDW-8978).</summary>
/// <remarks>
/// The data set is this package's own resource kind (<c>DataSetItemType</c>), so this package states its label and registers the source, as the owner of
/// a kind does for its place parent.
/// </remarks>
public sealed class DataSetSubjectLabelSource : IWorkspaceSubjectLabelSource
{
    private readonly Func<IDataSetConfigurationProvider> _dataSets;
    private readonly ILogger<DataSetSubjectLabelSource> _logger;

    /// <summary>Initializes a new instance of the <see cref="DataSetSubjectLabelSource"/> class.</summary>
    /// <param name="dataSets">Gives the provider that reads the data sets, asked for at the first read and not when the source is built.</param>
    /// <param name="logger">The logger.</param>
    /// <remarks>
    /// The workspace service type builds every source at Initialize to check that a kind has one (<c>WorkspaceSubjectLabelSources.Check</c>), which may be before the
    /// data service type attaches the data set provider's implementations. Building this source must not build that provider, so the provider is given as a function.
    /// </remarks>
    public DataSetSubjectLabelSource(Func<IDataSetConfigurationProvider> dataSets, ILogger<DataSetSubjectLabelSource>? logger = null)
    {
        _dataSets = dataSets;
        _logger = logger ?? NullLogger<DataSetSubjectLabelSource>.Instance;
    }

    /// <inheritdoc />
    public string Kind => DataSetItemType.KindName;

    /// <inheritdoc />
    /// <remarks>
    /// One read for all the data sets of a list (the provider reads them a key chunk at a time). A data set that was retired has no domain row, so it is
    /// absent from the answer, as a retired workspace is.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyDictionary<Guid, string>>> Labels(IReadOnlyCollection<Guid> subjectIds, CancellationToken cancellationToken = default)
    {
        var read = await _dataSets().Get(subjectIds, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.IsCancelled)
            return read.PassUp<IReadOnlyDictionary<Guid, string>>();

        // A read that succeeds with no list is a fault of the provider, never answered as "no data set has a label".
        if (!read.HasSucceeded(out var readValue) || readValue is null)
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceLoadReturnedNoValue"), _logger, ResultDetails.Create("name", Kind));
        }

        return Result<IReadOnlyDictionary<Guid, string>>.Succeeded(
            readValue.Where(dataSet => dataSet.Name.Length > 0).ToDictionary(dataSet => dataSet.Id, dataSet => dataSet.Name));
    }
}
