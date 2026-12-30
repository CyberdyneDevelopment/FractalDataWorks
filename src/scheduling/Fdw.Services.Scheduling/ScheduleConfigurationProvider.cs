using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Scheduling.Abstractions.Configuration;
using Fdw.Services.Scheduling.Commands;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Scheduling;

/// <summary>Supplies the Schedule configuration.</summary>
/// <remarks>
/// One schedule of a kind nothing is attached under (a kind a host no longer runs) is left out of a list and reported in the answer, so it does not stop the other schedules
/// being read, and with them the scheduler's reconciliation pass (<see cref="IConfigurationListLeavesOutUnattached"/>, FDW-8360). Reading, updating or deleting that schedule is
/// still refused with its code.
/// <para>
/// A schedule's <c>Description</c> is not a column of <c>sched.ScheduleConfiguration</c> (FDW-6208): it is a row of the descriptions table under the description type
/// <c>Schedule</c>, written in the unit of the schedule's save, filled once for every set of composed schedules this provider reads, and removed with the schedule.
/// </para>
/// </remarks>
public sealed class ScheduleConfigurationProvider
    : DomainConfigurationProviderBase<IScheduleImplementationConfiguration>,
      IScheduleConfigurationProvider,
      IConfigurationWriteObserver<IScheduleImplementationConfiguration>,
      IConfigurationOwnText<IScheduleImplementationConfiguration>,
      IReferencedConfigurationProvider<IScheduleImplementationConfiguration>,
      IConfigurationListLeavesOutUnattached,
      IConfigurationTableCarriesTenant
{
    private const string OwnType = ScheduleDescriptionType.OptionName;
    private const string DescriptionSubType = DescriptionTextSubType.OptionName;

    private readonly IDescriptionWriter _writer;
    private readonly IDescriptionQueries _queries;

    /// <summary>Initializes a new instance of the <see cref="ScheduleConfigurationProvider"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection this domain's configuration rows are read from and written to.</param>
    /// <param name="pathName">The schema its rows live in -- passed by its registration.</param>
    /// <param name="containerName">The container its rows live in -- passed by its registration.</param>
    /// <param name="writer">Writes each schedule's description in the unit of the schedule's save (FDW-6208).</param>
    /// <param name="queries">Supplies the parts of the one query that searches the list of schedules and reads each one's own description with its row (FDW-8147).</param>
    public ScheduleConfigurationProvider(
        ILogger<ScheduleConfigurationProvider> logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string containerName,
        IDescriptionWriter writer,
        IDescriptionQueries queries)
        : base(logger, gatewayProvider, dataStoreName, pathName, containerName)
    {
        _writer = writer;
        _queries = queries;
    }

    /// <inheritdoc />
    /// <remarks>A schedule saved with no text removes the one it had; nothing invents one.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Written(IScheduleImplementationConfiguration record, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => _writer.Describe(OwnType, DescriptionSubType, record.Id, record.Name, record.Description, unit, cancellationToken);

    /// <inheritdoc />
    public IReadOnlyList<string> SearchedFields { get; } = [nameof(DomainConfiguration.Name)];

    /// <inheritdoc />
    public string DescriptionType => OwnType;

    /// <inheritdoc />
    public IReadOnlyList<string> ContainedDescriptionTypes { get; } = [];

    /// <inheritdoc />
    public IDescriptionQueries Descriptions => _queries;

    /// <inheritdoc />
    /// <remarks>A schedule with no description row keeps an empty description; no other language's text and no column stands in for it.</remarks>
    public void SetOwnText(IScheduleImplementationConfiguration record, string text) => record.Description = text;

    /// <inheritdoc />
    /// <remarks>A schedule's descriptions name it, so they go with it, in every language, before it is retired.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> RemoveReferences(Guid memberId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => _writer.DeleteAbout(OwnType, memberId, unit, cancellationToken);
}
