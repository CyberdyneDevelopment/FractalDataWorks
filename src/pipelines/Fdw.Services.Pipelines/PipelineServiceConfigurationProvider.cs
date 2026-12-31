using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Abstractions.Content;
using Fdw.Services.Pipelines.Commands;
using Microsoft.Extensions.Logging;
using Fdw.Services.Pipelines.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Pipelines;

/// <summary>Supplies the Pipeline configuration.</summary>
/// <remarks>
/// A pipeline's <c>Description</c> and its parameters' are not columns of the pipeline tables (FDW-7323, a group of FDW-6208): they are rows of the descriptions table under the
/// description types <c>Pipeline</c> and <c>PipelineParameter</c>, written in the unit of the save, filled once for every set of composed members, and removed with the pipeline.
/// The text is kept under the Id of the domain row, which the provider stamps onto the implementation; a parameter's under its own Id, owned by the pipeline.
/// <para>
/// A list search (FDW-8145) finds a pipeline by its name, by its description and by the descriptions of its parameters, as far as the search reach setting says.
/// The list shows no description, so none is read with it.
/// </para>
/// </remarks>
public sealed class PipelineServiceConfigurationProvider
    : DomainConfigurationProviderBase<IPipelineImplementationConfiguration, PipelineDomainConfiguration>,
      IPipelineConfigurationProvider,
      IDomainRecordProvider<DomainConfiguration>,
      IPlacedConfigurationProvider<IPipelineImplementationConfiguration>,
      IConfigurationWriteObserver<IPipelineImplementationConfiguration>,
      IConfigurationReadObserver<IPipelineImplementationConfiguration>,
      IConfigurationListSearch,
      IReferencedConfigurationProvider<IPipelineImplementationConfiguration>,
      IConfigurationChildRemovalObserver<IPipelineImplementationConfiguration>,
      IAppLinkedConfigurationProvider<IPipelineImplementationConfiguration>,
      IOrganizationOwnedConfigurationProvider<IPipelineImplementationConfiguration>,
      IConfigurationChangeAdmission<IPipelineImplementationConfiguration>
{
    private const string OwnType = PipelineDescriptionType.OptionName;
    private const string ParameterType = PipelineParameterDescriptionType.OptionName;
    private const string DescriptionSubType = DescriptionTextSubType.OptionName;

    private readonly IDescriptionWriter _writer;
    private readonly IDescriptionReader _reader;
    private readonly IDescriptionQueries _queries;
    private readonly IReadOnlyList<IPipelineChildRemovalRelease> _releases;
    private readonly IPipelineChangeRight _changeRight;
    private readonly IRunContentSaveGate _saveGate;
    private readonly ILogger<PipelineServiceConfigurationProvider> _ownLogger;

    /// <summary>Initializes a new instance of the <see cref="PipelineServiceConfigurationProvider"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection this domain's configuration rows are read from and written to.</param>
    /// <param name="pathName">The schema its rows live in -- passed by its registration.</param>
    /// <param name="containerName">The container its rows live in -- passed by its registration.</param>
    /// <param name="placement">Places each member this provider makes, in the unit of work that makes it (FDW-3692).</param>
    /// <param name="writer">Writes each pipeline's description, and its parameters', in the unit of its save (FDW-7323).</param>
    /// <param name="reader">Reads the descriptions of the pipelines a read has just composed, once for the set (FDW-7323).</param>
    /// <param name="queries">The query parts a list search over the pipelines' descriptions is made of (FDW-8145).</param>
    /// <param name="releases">Close, in the unit of a write, what refers to the children a pipeline no longer holds (FDW-8120).</param>
    /// <param name="appLinks">Which apps each pipeline is in; a deleted one is taken out of them in the unit that deletes it (FDW-10000).</param>
    /// <param name="changeRight">Judges who may make, change and delete a pipeline (FDW-11040).</param>
    /// <param name="saveGate">Judges whose rights a change would be run with (FDW-11040).</param>
    public PipelineServiceConfigurationProvider(
        ILogger<PipelineServiceConfigurationProvider> logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string containerName,
        IConfigurationPlacement placement,
        IDescriptionWriter writer,
        IDescriptionReader reader,
        IDescriptionQueries queries,
        IEnumerable<IPipelineChildRemovalRelease> releases,
        IConfigurationAppLinks appLinks,
        IPipelineChangeRight changeRight,
        IRunContentSaveGate saveGate)
        : base(logger, gatewayProvider, dataStoreName, pathName, containerName)
    {
        Placement = placement;
        _writer = writer;
        _reader = reader;
        _queries = queries;
        _releases = [.. releases];
        AppLinks = appLinks;
        _changeRight = changeRight;
        _saveGate = saveGate;
        _ownLogger = logger ?? NullLogger<PipelineServiceConfigurationProvider>.Instance;
    }

    /// <inheritdoc />
    /// <remarks>
    /// The rows of <see cref="PipelineDomainConfiguration"/> as the plain record they are, for the map, the lineage, the pipeline lists and the lookup, which need a pipeline's name,
    /// its Id and its kind.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    async Task<Result<ConfigurationPage<DomainConfiguration>>> IDomainRecordProvider<DomainConfiguration>.Get(DomainQuery query, CancellationToken ct)
        => PlainRecords.Of(await Get(query, ct).ConfigureAwait(false), ct);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    async Task<Result<IReadOnlyList<DomainConfiguration>>> IDomainRecordProvider<DomainConfiguration>.Get(IReadOnlyCollection<Guid> ids, CancellationToken ct)
        => PlainRecords.Of(await Get(ids, ct).ConfigureAwait(false));

    /// <inheritdoc />
    public string AppLinkKind => "Pipeline";

    /// <inheritdoc />
    public IConfigurationAppLinks AppLinks { get; }

    /// <inheritdoc />
    public IReadOnlyList<string> SearchedFields { get; } = [nameof(DomainConfiguration.Name)];

    /// <inheritdoc />
    public string DescriptionType => OwnType;

    /// <inheritdoc />
    public IReadOnlyList<string> ContainedDescriptionTypes { get; } = [ParameterType];

    /// <inheritdoc />
    public IDescriptionQueries Descriptions => _queries;

    /// <inheritdoc />
    public IConfigurationPlacement Placement { get; }

    /// <inheritdoc />
    public string PlacementKind => "Pipeline";

    /// <inheritdoc />
    public bool Needs(IPipelineImplementationConfiguration record) => true;

    /// <inheritdoc />
    /// <remarks>
    /// A pipeline saved with no text removes the one it had; nothing invents one. Its parameters are kept in step with one <see cref="IDescriptionWriter.DescribeOwned"/>: one
    /// read of what the pipeline holds, a write only for what the save changed, and a removal for a parameter the pipeline no longer holds or whose text is now empty.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Written(IPipelineImplementationConfiguration record, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        var own = await _writer.Describe(OwnType, DescriptionSubType, record.Id, record.Name, record.Description, unit, cancellationToken).ConfigureAwait(false);
        return !own.IsSuccess
            ? own
            : await _writer.DescribeOwned(
                ParameterType, DescriptionSubType, new DescriptionOwner(record.Id, record.Name),
                [.. record.DescribedParameters.Select(parameter => new OwnedDescription(parameter.Id, parameter.Name, parameter.Description))], unit, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <remarks>
    /// A pipeline with no description row keeps an empty description; no other language's text and no column stands in for it. The parameters a read composed are filled with
    /// one read for the whole set; a read that composed none costs none.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Read(IReadOnlyList<IPipelineImplementationConfiguration> records, DateTimeOffset? asOf, CancellationToken cancellationToken = default)
    {
        var own = await _reader.Fill(OwnType, DescriptionSubType, records, member => member.Id, (member, text) => member.Description = text, cancellationToken).ConfigureAwait(false);
        if (!own.IsSuccess) return own;

        var parameters = records.SelectMany(record => record.DescribedParameters).ToList();
        if (parameters.Count == 0) return Result.Succeeded();

        var texts = await _reader.ReadOwnedBy(ParameterType, DescriptionSubType, [.. records.Select(record => record.Id)], cancellationToken).ConfigureAwait(false);
        if (!texts.HasSucceeded(out var textsValue) || textsValue is not { } held) return texts.PassUp();

        foreach (var parameter in parameters)
        {
            if (held.TryGetValue(parameter.Id, out var text)) parameter.Description = text.Text;
        }

        return Result.Succeeded();
    }

    /// <inheritdoc />
    /// <remarks>A pipeline's descriptions, and its parameters', name it, so they go with it, in every language, before it is retired.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> RemoveReferences(Guid memberId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        var own = await _writer.DeleteAbout(OwnType, memberId, unit, cancellationToken).ConfigureAwait(false);
        return !own.IsSuccess
            ? own
            : await _writer.DeleteOwnedBy(ParameterType, memberId, unit, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public IReadOnlyCollection<Type> ObservedChildTypes => [.. _releases.Select(release => release.ChildType).Distinct()];

    /// <inheritdoc />
    /// <remarks>
    /// A child a pipeline no longer holds, by an update or by its delete, may be referred to by id: each release for its type closes that in this write's
    /// unit, and one that cannot be closed fails the write (FDW-8120).
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Removed(
        Type childType, IReadOnlyCollection<Guid> childIds, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        foreach (var release in _releases.Where(candidate => candidate.ChildType == childType))
        {
            var released = await release.Release(childIds, unit, cancellationToken).ConfigureAwait(false);
            if (!released.IsSuccess)
            {
                return released;
            }
        }

        return Result.Succeeded();
    }

    /// <inheritdoc/>
    public bool GiveTo(IPipelineImplementationConfiguration record, Guid organizationId)
    {
        if (record.OrganizationId is null)
            record.OrganizationId = organizationId;

        return record.OrganizationId == organizationId;
    }

    /// <inheritdoc />
    /// <remarks>A stated workspace is judged by the placement; the default one is judged here.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> AdmitsNew(
        IPipelineImplementationConfiguration record, bool placeStated, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        if (!placeStated)
        {
            var permitted = await _changeRight.MayCreate(Placement, new PlacementRequest(PlacementKind, record.Id, record.Name), cancellationToken).ConfigureAwait(false);
            if (!permitted.IsSuccess) return permitted;
        }

        return await _saveGate.Admits(new RunContentChange(RunContentKinds.Pipeline, record.Id, null, record), cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> AdmitsChange(
        ConfigurationStoredMember stored, IPipelineImplementationConfiguration record, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        var permitted = await _changeRight.MayChange(stored.Id, stored.Name, [stored.Implementation, record.Implementation], cancellationToken).ConfigureAwait(false);
        if (!permitted.IsSuccess) return permitted;

        var before = await ReadStoredUnfilled(stored.Id, unit, cancellationToken).ConfigureAwait(false);
        return !before.HasSucceeded(out var beforeValue) || beforeValue is null
            ? before.PassUp()
            : await _saveGate.Admits(new RunContentChange(RunContentKinds.Pipeline, stored.Id, beforeValue, record), cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> AdmitsDelete(ConfigurationStoredMember stored, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        var permitted = await _changeRight.MayChange(stored.Id, stored.Name, [stored.Implementation], cancellationToken).ConfigureAwait(false);
        if (!permitted.IsSuccess) return permitted;

        var before = await ReadStoredUnfilled(stored.Id, unit, cancellationToken).ConfigureAwait(false);
        return !before.HasSucceeded(out var beforeValue) || beforeValue is null
            ? before.PassUp()
            : await _saveGate.Admits(new RunContentChange(RunContentKinds.Pipeline, stored.Id, beforeValue, null), cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> MayDelete(IPipelineImplementationConfiguration pipeline, CancellationToken cancellationToken = default)
        => _changeRight.MayChange(pipeline.Id, pipeline.Name, [pipeline.Implementation], cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> DisableByFailureRule(IFailureRuleDisabledPipeline disabled, CancellationToken cancellationToken = default)
        => await ChangeStoredValues(
            disabled.Id,
            stored =>
            {
                if (stored is not IFailureRuleDisabledPipeline pipeline)
                    return Failure.From(PipelineAccessLog<PipelineServiceConfigurationProvider>.NotDisabledByARule(_ownLogger, stored.Name));

                pipeline.IsEnabled = false;
                pipeline.DisabledByFailureRuleAt = disabled.DisabledByFailureRuleAt;
                pipeline.DisabledByFailureRuleRunId = disabled.DisabledByFailureRuleRunId;
                return Result.Succeeded();
            },
            cancellationToken).ConfigureAwait(false);
}
