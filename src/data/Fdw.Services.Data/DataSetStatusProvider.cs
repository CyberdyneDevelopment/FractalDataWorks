using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.DataSets.Results;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data;

/// <summary>
/// The status of the data sets the caller may see (FDW-4488): the data set domain's answer, behind <see cref="IDataSetStatuses"/>.
/// </summary>
/// <remarks>
/// <para>
/// It is scoped: the tenant whose status window applies, the pipelines that write the data sets and their latest runs are all the caller's. The pipelines are reached through
/// <see cref="IDataSetWriterRuns"/>, which they implement, so this domain does not depend on them.
/// </para>
/// <para>
/// The window is the setting <c>DataSetStatusWindowHours</c> as it resolves for the caller's tenant. A window nobody stated is a coded failure; nothing assumes one.
/// </para>
/// </remarks>
public sealed class DataSetStatusProvider : IDataSetStatuses
{
    private readonly IDataSetConfigurationProvider _dataSets;
    private readonly IDataSetWriterRuns _writerRuns;
    private readonly IEffectiveSettingsProvider _settings;
    private readonly ITenantContext _tenant;
    private readonly TimeProvider _time;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="DataSetStatusProvider"/> class.</summary>
    /// <param name="dataSets">Reads the data sets as records, for the counts.</param>
    /// <param name="writerRuns">The pipelines that write each data set and their latest runs.</param>
    /// <param name="settings">Where the status window is read.</param>
    /// <param name="tenant">The caller's tenant, whose own status window applies when it has one.</param>
    /// <param name="time">The clock a status is judged by.</param>
    /// <param name="logger">The logger a failure is written to.</param>
    public DataSetStatusProvider(
        IDataSetConfigurationProvider dataSets,
        IDataSetWriterRuns writerRuns,
        IEffectiveSettingsProvider settings,
        ITenantContext tenant,
        TimeProvider time,
        ILogger<DataSetStatusProvider>? logger = null)
    {
        _dataSets = dataSets;
        _writerRuns = writerRuns;
        _settings = settings;
        _tenant = tenant;
        _time = time;
        _logger = logger ?? NullLogger<DataSetStatusProvider>.Instance;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IDataSetStatusView>> Read(CancellationToken cancellationToken = default)
    {
        var window = await _settings.Read<int>(SettingDefinitions.DataSetStatusWindowHours, _tenant.TenantId, null, cancellationToken).ConfigureAwait(false);
        if (!window.HasSucceeded(out var windowValue) || windowValue is not { } windowRead)
        {
            return window.PassUp<IDataSetStatusView>();
        }

        if (!windowRead.TryGetValue(out var hours) || hours <= 0)
        {
            return Failure.From(DataSetsResultCodes.ByName("DataSetStatusWindowNotStated"), _logger, ResultDetails.Create("setting", SettingDefinitions.DataSetStatusWindowHours));
        }

        var runs = await _writerRuns.ByDataSet(cancellationToken).ConfigureAwait(false);
        return !runs.HasSucceeded(out var runsValue) || runsValue is null
            ? runs.PassUp<IDataSetStatusView>()
            : Result<IDataSetStatusView>.Succeeded(new DataSetStatusView(runsValue, TimeSpan.FromHours(hours), _time.GetUtcNow(), _dataSets, _logger));
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<DataSetStatusCount>>> Counts(CancellationToken cancellationToken = default)
    {
        var view = await Read(cancellationToken).ConfigureAwait(false);
        if (!view.HasSucceeded(out var viewValue) || viewValue is null)
            return view.PassUp<IReadOnlyList<DataSetStatusCount>>();

        var dataSets = await _dataSets.Get(ConfigurationLevels.RecordOnly, cancellationToken).ConfigureAwait(false);
        if (!dataSets.HasSucceeded(out var dataSetsValue) || dataSetsValue is null)
            return dataSets.PassUp<IReadOnlyList<DataSetStatusCount>>();

        var statuses = DataSetStatuses.All()
            .OrderByDescending(status => status.Rank)
            .ThenBy(status => status.Name, StringComparer.Ordinal)
            .ToList();
        var counts = statuses.ToDictionary(status => status.Name, _ => 0, StringComparer.Ordinal);
        foreach (var dataSet in dataSetsValue)
        {
            var status = await viewValue.StatusOfNested(dataSet, cancellationToken).ConfigureAwait(false);
            if (!status.HasSucceeded(out var statusValue))
                return status.PassUp<IReadOnlyList<DataSetStatusCount>>();

            if (statusValue is { } counted)
                counts[counted.Name]++;
        }

        // A status the kind states (FDW-5296) is listed only when a data set has it: a host with no such data set returns the rows it always did.
        return Result<IReadOnlyList<DataSetStatusCount>>.Succeeded([.. statuses.Where(status => !status.IsStatedByKind || counts[status.Name] > 0).Select(status => new DataSetStatusCount(status, counts[status.Name]))]);
    }
}
