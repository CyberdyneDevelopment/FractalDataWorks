using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Configuration;
using Fdw.Conventions;
using Fdw.Data.DataSets;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.Options;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Commands;
using Fdw.Services.Data.Logging;
using Fdw.Services.Data.Transformations;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data;

/// <summary>Supplies the DataSet configuration.</summary>
public sealed class DataSetConfigurationProvider
    : DomainConfigurationProviderBase<IDataSetImplementationConfiguration, DataSetDomainConfiguration>,
      IDataSetConfigurationProvider,
      IDataSetRecordProvider,
      IPlacedConfigurationProvider<IDataSetImplementationConfiguration>,
      IWorkspaceLinkedConfigurationProvider<IDataSetImplementationConfiguration>,
      IStatedPlacementConfigurationProvider<IDataSetImplementationConfiguration>,
      IConfigurationWritePreparer<IDataSetImplementationConfiguration>,
      IConfigurationWriteObserver<IDataSetImplementationConfiguration>,
      IConfigurationReadObserver<IDataSetImplementationConfiguration>,
      IConfigurationChildReadObserver<IDataSetImplementationConfiguration>,
      IConfigurationChildRemovalObserver<IDataSetImplementationConfiguration>,
      IReferencedConfigurationProvider<IDataSetImplementationConfiguration>,
      IAppLinkedConfigurationProvider<IDataSetImplementationConfiguration>,
      IConfigurationOwnText<IDataSetImplementationConfiguration>,
      IOrganizationOwnedConfigurationProvider<IDataSetImplementationConfiguration>
{
    private const string DataSetType = "DataSet";
    private const string FieldType = "DataSetField";
    private const string AggregateType = DataSetAggregateDescriptionType.OptionName;
    private const string JoinType = DataSetJoinDescriptionType.OptionName;
    private const string SampleType = DataSetSampleDescriptionType.OptionName;
    private const string DescriptionSubType = DescriptionTextSubType.OptionName;

    private readonly IDescriptionWriter _descriptions;
    private readonly IDescriptionReader _reader;
    private readonly IDescriptionQueries _queries;
    private readonly ITransformationAttachmentProvider _attachments;
    private readonly Lazy<IDataStoreConfigurationProvider> _dataStores;
    private readonly ILogger<DataSetConfigurationProvider> _logger;

    // The records whose columns Prepare checked, each waiting for its write; a record written without passing through Prepare is refused (FDW-8596). Each holds the
    // workspace that stops owning the data set with this write, or null (FDW-11068).
    private readonly ConditionalWeakTable<IDataSetImplementationConfiguration, StrongBox<Guid?>> _checked = new();

    /// <summary>Initializes a new instance of the <see cref="DataSetConfigurationProvider"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection this domain's configuration rows are read from and written to.</param>
    /// <param name="pathName">The schema its rows live in -- passed by its registration.</param>
    /// <param name="containerName">The container its rows live in -- passed by its registration.</param>
    /// <param name="placement">Places each data set this provider makes, in the unit of work that makes it (FDW-3692).</param>
    /// <param name="descriptions">Keeps the descriptions table in step with the <c>Description</c> of each data set and field, in the unit of work of every write (FDW-6121).</param>
    /// <param name="reader">Reads the descriptions of what the data sets a read has just composed contain, once for the set, to fill their <c>Description</c> (FDW-6208).</param>
    /// <param name="queries">Lets the data set list search the descriptions and read each data set's own with its row (FDW-8143).</param>
    /// <param name="attachments">The Transformation domain, asked to close the attachments of the field mappings a write removes (FDW-8006).</param>
    /// <param name="dataStores">The data store domain, whose containers each save checks the columns its sources read against (FDW-8596). Lazy, so the two domains can be built in either order.</param>
    /// <param name="appLinks">Which apps each data set is in; a deleted one is taken out of them in the unit that deletes it (FDW-10000).</param>
    public DataSetConfigurationProvider(
        ILogger<DataSetConfigurationProvider> logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string containerName,
        IConfigurationPlacement placement,
        IDescriptionWriter descriptions,
        IDescriptionReader reader,
        IDescriptionQueries queries,
        ITransformationAttachmentProvider attachments,
        Lazy<IDataStoreConfigurationProvider> dataStores,
        IConfigurationAppLinks appLinks)
        : base(logger, gatewayProvider, dataStoreName, pathName, containerName)
    {
        _logger = logger ?? NullLogger<DataSetConfigurationProvider>.Instance;
        _dataStores = dataStores;
        Placement = placement;
        _descriptions = descriptions;
        _reader = reader;
        _queries = queries;
        _attachments = attachments;
        AppLinks = appLinks;
    }

    /// <inheritdoc />
    /// <remarks>A variation is a data set here too: its durable id is what tells it apart.</remarks>
    public string AppLinkKind => "DataSet";

    /// <inheritdoc />
    public IConfigurationAppLinks AppLinks { get; }

    /// <inheritdoc />
    public IReadOnlyList<string> SearchedFields { get; } =
        [nameof(DataSetDomainConfiguration.Name), nameof(DataSetDomainConfiguration.DisplayName), nameof(DataSetDomainConfiguration.Abbreviation)];

    /// <inheritdoc />
    public string DescriptionType => DataSetType;

    /// <inheritdoc />
    public IReadOnlyList<string> ContainedDescriptionTypes { get; } = [FieldType, AggregateType, JoinType, SampleType];

    /// <inheritdoc />
    public IDescriptionQueries Descriptions => _queries;

    /// <inheritdoc />
    public void SetOwnText(IDataSetImplementationConfiguration record, string text) => record.Description = text;

    /// <inheritdoc />
    public IConfigurationPlacement Placement { get; }

    /// <inheritdoc />
    /// <remarks>
    /// The page of <see cref="DataSetDomainConfiguration"/> is the same rows, so a caller of the plain interface gets them as the plain record.
    /// Why this exists: the map, the lookup endpoints and the variation provider read data sets as <c>IDomainRecordProvider&lt;DomainConfiguration&gt;</c>, and one
    /// of them casts to it with <c>as</c>. A provider that implemented only <see cref="IDataSetRecordProvider"/> would make that cast fail, and the caller would
    /// see a silent null where it expects a provider.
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
    public string PlacementKind => "DataSet";

    // A variation is attached to a workspace as a data view (FDW-8740): the kind its links name.
    private const string DataViewLinkKind = "DataView";

    /// <inheritdoc />
    /// <remarks>A variation is linked as a <c>DataView</c> and any other data set as a <c>DataSet</c>, so a delete of either takes away the links of the kind it has.</remarks>
    public IReadOnlyList<string> LinkKinds(string implementation)
        => string.Equals(implementation, VariationDataSetConfiguration.ImplementationName, StringComparison.Ordinal) ? [DataViewLinkKind] : [PlacementKind];

    /// <inheritdoc />
    public IReadOnlyList<string> LinkKinds() => [PlacementKind, DataViewLinkKind];

    /// <inheritdoc />
    /// <remarks>
    /// A variation is a data set whose own row names its owner (a workspace for a scoped variation, a user for a data view), and the workspace read
    /// already lists the variations a workspace owns, so a placement row would list it twice or give a data view a workspace it does not have.
    /// Every other data set is placed, except one whose owner is a workspace: it is put in that workspace by <see cref="Written"/> (FDW-8785), so it is never put in the
    /// creator's default workspace first and taken out again.
    /// </remarks>
    public bool Needs(IDataSetImplementationConfiguration record)
        => record is not IDataSetVariationImplementationConfiguration && record.WorkspaceOwnerOrNone() is null;

    /// <inheritdoc />
    /// <remarks>A variation is owned as a <c>DataView</c>, the kind its links take (FDW-8740); any other data set as a <c>DataSet</c> (FDW-9475).</remarks>
    public string StatedPlacementKind(IDataSetImplementationConfiguration record)
        => record is IDataSetVariationImplementationConfiguration ? DataViewLinkKind : PlacementKind;

    /// <inheritdoc />
    /// <remarks>
    /// A data set or a data view whose own row already states a workspace owner says two owners when its write states another workspace, and is refused. A data view a user owns
    /// is not placed by default (<see cref="Needs"/>), but its create may state the workspace that owns it: its Owns row is written in the unit that makes it, the link the
    /// resources route would otherwise write in a second call (FDW-9475).
    /// </remarks>
    public bool TakesStatedPlace(IDataSetImplementationConfiguration record) => record.WorkspaceOwnerOrNone() is null;

    /// <inheritdoc />
    /// <remarks>
    /// The description of the data set and of each field, in the language the setting states, is written in the unit of the write of the data set, so the
    /// table and the column are never apart (FDW-6121). Text that is missing writes nothing and removes what the thing had; a field the saved list no longer
    /// holds loses its description. A field is described by the Id it was saved under, and its owner is the data set. The fields are kept in step with one
    /// <see cref="IDescriptionWriter.DescribeOwned"/> (FDW-6589): one read of what the data set holds, and a write only for a field whose text or name changed.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Written(IDataSetImplementationConfiguration record, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        // The columns are checked before a unit opens (FDW-8596); a record that reached the write without that check was written into a unit the caller opened.
        if (!_checked.TryGetValue(record, out var ownedBefore))
            return Failure.From(DataSetSourceColumnsLog<DataSetConfigurationProvider>.NotChecked(_logger, record.Name));
        _checked.Remove(record);

        var placed = await KeepOwnership(record, ownedBefore.Value, unit, cancellationToken).ConfigureAwait(false);
        if (!placed.IsSuccess) return placed;

        var language = await _descriptions.Language(cancellationToken).ConfigureAwait(false);
        if (!language.HasSucceeded(out var languageValue) || languageValue is not { } tag) return language.PassUp();

        var described = await Describe(
            new DescriptionKey(DataSetType, DescriptionSubType, record.Id, tag), record.Name, null, record.Description, unit, cancellationToken).ConfigureAwait(false);
        if (!described.IsSuccess) return described;

        // Why the owner and not only the field's Id: the descriptions of a data set's fields are found, replaced and removed by the data set's Id, so a field the
        // saved list no longer holds loses its description in the same unit. Since FDW-6200 a field keeps its Id across an update, so a field whose text did not
        // change is not written again.
        var owner = new DescriptionOwner(record.Id, record.Name);
        var fields = await _descriptions.DescribeOwned(
            FieldType, DescriptionSubType, owner,
            [.. record.Fields.Select(field => new OwnedDescription(field.Id, field.Name, field.Description))], unit, cancellationToken).ConfigureAwait(false);
        if (!fields.IsSuccess) return fields;

        // The aggregates and joins of the data set are its children in the same way (FDW-6208): each is described by the Id the save gave it, owned by the data set, so a
        // save that holds fewer of them removes the descriptions of the ones it dropped. A kind that has none writes nothing and removes what an earlier kind left.
        var aggregates = await _descriptions.DescribeOwned(
            AggregateType, DescriptionSubType, owner,
            [.. record.AggregatesOrNone().Select(aggregate => new OwnedDescription(aggregate.Id, aggregate.AggregateColumnName, aggregate.Description))], unit, cancellationToken).ConfigureAwait(false);
        if (!aggregates.IsSuccess) return aggregates;

        return await _descriptions.DescribeOwned(
            JoinType, DescriptionSubType, owner,
            [.. record.JoinsOrNone().Select(join => new OwnedDescription(join.Id, JoinName(join), join.Description))], unit, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <remarks>
    /// Each source that states a data store and a container is checked against the container a read opens (FDW-8596): a column the container does not have,
    /// and a join pair whose columns are of unlike portable types, refuse the save with their own codes before any unit opens. The containers are read
    /// here, on the data store domain's connection, because a read inside the unit would wait on the rows the unit holds. The workspace that stops owning the data set
    /// with this write is read here too, while the stored record still states it (FDW-11068).
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Prepare(IDataSetImplementationConfiguration record, CancellationToken cancellationToken = default)
    {
        var checkedColumns = await DataSetSourceColumns.Check(record, _dataStores.Value, _logger, cancellationToken).ConfigureAwait(false);
        if (!checkedColumns.IsSuccess) return checkedColumns;

        var formerly = await FormerWorkspace(record, cancellationToken).ConfigureAwait(false);
        if (!formerly.HasSucceeded(out var workspaceId)) return formerly.PassUp();

        _checked.AddOrUpdate(record, new StrongBox<Guid?>(workspaceId));
        return checkedColumns;
    }

    // The workspace that owns the stored data set when the write states no workspace as its owner. A data set with no Id is new, and one that a workspace owns after the
    // write is put there by Reown, so neither is read.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<Guid?>> FormerWorkspace(IDataSetImplementationConfiguration record, CancellationToken cancellationToken)
    {
        if (record is not IOwnedDataSetConfiguration || record.Id == Guid.Empty || record.WorkspaceOwnerOrNone() is not null)
            return Result<Guid?>.NoValue();

        var stored = await Get(record.Id, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (!stored.HasSucceeded(out var held)) return stored.PassUp<Guid?>();

        return held?.WorkspaceOwnerOrNone() is { } workspaceId ? Result<Guid?>.Succeeded(workspaceId) : Result<Guid?>.NoValue();
    }

    // The owning link agrees with the owner the write states, in the unit that writes the data set. A workspace owner has the data set live in it (FDW-8785); nothing changes
    // when it already does. Any other owner ends the ownership of the workspace that had it (FDW-11068): its members read the rows through that link.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> KeepOwnership(
        IDataSetImplementationConfiguration record, Guid? formerWorkspaceId, ConfigurationWriteScope unit, CancellationToken cancellationToken)
    {
        if (record is not IOwnedDataSetConfiguration)
            return Result.Succeeded();

        var request = new PlacementRequest(PlacementKind, record.Id, record.Name);
        if (record.WorkspaceOwnerOrNone() is { } workspaceId)
            return await Placement.Reown(request, workspaceId, unit, cancellationToken).ConfigureAwait(false);

        return formerWorkspaceId is { } formerId
            ? await Placement.Disown(request, formerId, unit, cancellationToken).ConfigureAwait(false)
            : Result.Succeeded();
    }

    // A join has no name of its own, so its description is filed under what it joins and how. Its column pairs are left out: a join states any
    // number of them, and the name of a described thing holds 500 characters (FDW-6808).
    private static string JoinName(DataSetJoinConfiguration join)
        => $"{join.LeftSourceName} {join.JoinType} {join.RightSourceName}";

    /// <inheritdoc />
    /// <remarks>
    /// The <c>Description</c> of each field, aggregate and join is not stored in the data set's own tables: it is read from the descriptions table, once for the whole
    /// set read (FDW-6208), in the language the setting states. The data set's own description is given to the record before this runs: joined to its row for a
    /// list, read for it otherwise (FDW-8143). A thing with no description row keeps an empty description; nothing stands in for it. A kind that keeps
    /// its fields apart (a Graph data set) is edited through <see cref="IKeepsItsOwnFields"/>, because its shared field list is a copy.
    /// The texts of the fields are read only for the data sets whose records hold fields: a record-only read, as a list page makes, carries none, and a read of
    /// field texts for it would fetch rows that nothing receives (FDW-6124).
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Read(IReadOnlyList<IDataSetImplementationConfiguration> records, DateTimeOffset? asOf, CancellationToken cancellationToken = default)
    {
        List<(IDataSetImplementationConfiguration Record, IKeepsItsOwnFields? Keeper)> holders = [.. records.Select(record => (record, KeeperOf(record)))];
        var fieldTexts = await FieldTexts([.. holders.Where(holder => HeldFields(holder.Record, holder.Keeper).Count > 0).Select(holder => holder.Record.Id)], cancellationToken).ConfigureAwait(false);
        if (!fieldTexts.HasSucceeded(out var fieldTextsValue) || fieldTextsValue is not { } fieldsRead) return fieldTexts.PassUp();

        foreach ((IDataSetImplementationConfiguration record, IKeepsItsOwnFields? keeper) in holders)
        {
            var held = HeldFields(record, keeper);
            foreach (var field in held)
            {
                if (fieldsRead.TryGetValue(field.Id, out var text)) field.Description = text.Text;
            }

            keeper?.KeepFields(record, [.. held]);
        }

        var aggregates = await FillOwned(AggregateType, records, record => record.AggregatesOrNone(), aggregate => aggregate.Id, (aggregate, text) => aggregate.Description = text, cancellationToken).ConfigureAwait(false);
        return !aggregates.IsSuccess
            ? aggregates
            : await FillOwned(JoinType, records, record => record.JoinsOrNone(), join => join.Id, (join, text) => join.Description = text, cancellationToken).ConfigureAwait(false);
    }

    // The texts of one kind of child of the data sets read, in one read of the descriptions the data sets own; no read at all when none of them holds one (FDW-6124's rule).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> FillOwned<TChild>(
        string type, IReadOnlyList<IDataSetImplementationConfiguration> records, Func<IDataSetImplementationConfiguration, IReadOnlyList<TChild>> childrenOf,
        Func<TChild, Guid> idOf, Action<TChild, string> fill, CancellationToken cancellationToken)
    {
        var owners = records.Where(record => childrenOf(record).Count > 0).Select(record => record.Id).ToList();
        if (owners.Count == 0) return Result.Succeeded();

        var texts = await _reader.ReadOwnedBy(type, DescriptionSubType, owners, cancellationToken).ConfigureAwait(false);
        if (!texts.HasSucceeded(out var textsValue) || textsValue is not { } held) return texts.PassUp();

        foreach (var child in records.SelectMany(childrenOf))
        {
            if (held.TryGetValue(idOf(child), out var text)) fill(child, text.Text);
        }

        return Result.Succeeded();
    }

    // The kind that keeps its fields apart, when the record's kind is one.
    private static IKeepsItsOwnFields? KeeperOf(IDataSetImplementationConfiguration record) => DataSetTypes.ByName(record.Implementation) as IKeepsItsOwnFields;

    // The fields a record holds: its own list, or for a kind that keeps its fields apart, the list that kind keeps.
    private static IReadOnlyList<DataSetFieldConfiguration> HeldFields(IDataSetImplementationConfiguration record, IKeepsItsOwnFields? keeper)
        => keeper is null ? [.. record.Fields] : keeper.FieldsOf(record);

    // The texts of the fields of the data sets named, in one read; no read at all when none of them holds a field.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyDictionary<Guid, DescriptionEntry>>> FieldTexts(IReadOnlyCollection<Guid> ownerIds, CancellationToken cancellationToken)
        => ownerIds.Count == 0
            ? Result<IReadOnlyDictionary<Guid, DescriptionEntry>>.Succeeded(new Dictionary<Guid, DescriptionEntry>())
            : await _reader.ReadOwnedBy(FieldType, DescriptionSubType, ownerIds, cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    /// <remarks>
    /// The field list reads the shared field table as a child read (<c>Get&lt;DataSetFieldConfiguration&gt;</c>), which composes no data set and so reaches no
    /// <see cref="IConfigurationReadObserver{TImplementationConfiguration}"/> (FDW-6777). Its fields are filled here with the
    /// same read, the descriptions the data set owns, by each field's Id; an aggregate or join read the same way is filled the same way (FDW-6208). Children of any other type are left as read.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> ReadChildren<TChild>(Guid memberId, IReadOnlyList<TChild> children, CancellationToken cancellationToken = default)
    {
        var fields = await FillChildren(FieldType, memberId, [.. children.OfType<DataSetFieldConfiguration>()], field => field.Id, (field, text) => field.Description = text, cancellationToken).ConfigureAwait(false);
        if (!fields.IsSuccess) return fields;

        var aggregates = await FillChildren(AggregateType, memberId, [.. children.OfType<DataSetAggregateConfiguration>()], aggregate => aggregate.Id, (aggregate, text) => aggregate.Description = text, cancellationToken).ConfigureAwait(false);
        return !aggregates.IsSuccess
            ? aggregates
            : await FillChildren(JoinType, memberId, [.. children.OfType<DataSetJoinConfiguration>()], join => join.Id, (join, text) => join.Description = text, cancellationToken).ConfigureAwait(false);
    }

    // The children of one type that a child read returned, filled with one read of the descriptions the data set owns; nothing is read when it returned none.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> FillChildren<TChild>(
        string type, Guid memberId, IReadOnlyList<TChild> children, Func<TChild, Guid> idOf, Action<TChild, string> fill, CancellationToken cancellationToken)
    {
        if (children.Count == 0) return Result.Succeeded();

        var texts = await _reader.ReadOwnedBy(type, DescriptionSubType, [memberId], cancellationToken).ConfigureAwait(false);
        if (!texts.HasSucceeded(out var textsValue) || textsValue is not { } held) return texts.PassUp();

        foreach (var child in children)
        {
            if (held.TryGetValue(idOf(child), out var text)) fill(child, text.Text);
        }

        return Result.Succeeded();
    }

    /// <summary>Keeps the description of one sample of a data set in step with the sample the sample route has just written (FDW-6208).</summary>
    /// <remarks>
    /// A sample is replaced as a whole under a new Id each time it is written, so the description of the sample it replaced is removed and the new text is saved, in one unit.
    /// The sample's rows are written before this, by the sample writer, which has no unit of its own: a failure here leaves the sample without its text and is reported, so the
    /// caller writes the sample again. A sample saved with no text keeps none.
    /// </remarks>
    /// <param name="dataSetId">The logical Id of the data set that owns the sample.</param>
    /// <param name="dataSetName">The name of the data set.</param>
    /// <param name="sampleId">The Id the sample was just written under.</param>
    /// <param name="sampleName">The sample's name.</param>
    /// <param name="text">The text the request carries; empty or blank saves none.</param>
    /// <param name="replacedSampleId">The Id of the sample this one replaced, whose description goes; null when it replaced none.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success, or the reason the language was not stated, a part of the key was refused or the write failed.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> DescribeSample(
        Guid dataSetId, string dataSetName, Guid sampleId, string sampleName, string? text, Guid? replacedSampleId, CancellationToken cancellationToken = default)
    {
        var language = await _descriptions.Language(cancellationToken).ConfigureAwait(false);
        if (!language.HasSucceeded(out var languageValue) || languageValue is not { } tag) return language.PassUp();

        var begun = await BeginWriteScope(cancellationToken).ConfigureAwait(false);
        if (!begun.HasSucceeded(out var begunValue) || begunValue is not { } unit) return begun.PassUp();

        await using (unit.ConfigureAwait(false))
        {
            var described = await DescribeSampleIn(dataSetId, dataSetName, sampleId, sampleName, text, replacedSampleId, tag, unit, cancellationToken).ConfigureAwait(false);
            if (!described.IsSuccess)
            {
                await unit.Rollback(cancellationToken).ConfigureAwait(false);
                return described;
            }

            return await unit.Commit(cancellationToken).ConfigureAwait(false);
        }
    }

    // The replaced sample's description goes, then the new sample's text is saved; both in the one unit. Internal so a test passes the writer a unit it never touches.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal async Task<Result> DescribeSampleIn(
        Guid dataSetId, string dataSetName, Guid sampleId, string sampleName, string? text, Guid? replacedSampleId, string language, ConfigurationWriteScope unit, CancellationToken cancellationToken)
    {
        if (replacedSampleId is { } replaced)
        {
            var removed = await _descriptions.Delete(new DescriptionKey(SampleType, DescriptionSubType, replaced, language), unit, cancellationToken).ConfigureAwait(false);
            if (!removed.IsSuccess) return removed;
        }

        return await Describe(
            new DescriptionKey(SampleType, DescriptionSubType, sampleId, language), sampleName, new DescriptionOwner(dataSetId, dataSetName), text, unit, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads the descriptions of the samples of one data set, in the language of today, for the route that lists them (FDW-6208).</summary>
    /// <param name="dataSetId">The logical Id of the data set.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The text of each sample that has one, by the sample's Id; a sample with none has no entry. Or the reason the read failed.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyDictionary<Guid, string>>> SampleDescriptions(Guid dataSetId, CancellationToken cancellationToken = default)
    {
        var read = await _reader.ReadOwnedBy(SampleType, DescriptionSubType, [dataSetId], cancellationToken).ConfigureAwait(false);
        return !read.HasSucceeded(out var readValue) || readValue is not { } entries
            ? read.PassUp<IReadOnlyDictionary<Guid, string>>()
            : Result<IReadOnlyDictionary<Guid, string>>.Succeeded(entries.ToDictionary(entry => entry.Key, entry => entry.Value.Text));
    }

    /// <summary>Reads every stored version of the description of a data set field, oldest first, for the field's history.</summary>
    /// <param name="fieldId">The logical Id of the field.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The versions, or the reason the read failed.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IReadOnlyList<DescriptionVersion>>> FieldDescriptionVersions(Guid fieldId, CancellationToken cancellationToken = default)
        => _reader.Versions(FieldType, DescriptionSubType, fieldId, cancellationToken);

    /// <inheritdoc />
    /// <remarks>The descriptions of a data set and of its fields, aggregates, joins and samples name it, so they go with it, in every language, before it is retired (FDW-5222, FDW-6121, FDW-6208).</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> RemoveReferences(Guid memberId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        var about = await _descriptions.DeleteAbout(DataSetType, memberId, unit, cancellationToken).ConfigureAwait(false);
        if (!about.IsSuccess) return about;

        var fields = await _descriptions.DeleteOwnedBy(FieldType, memberId, unit, cancellationToken).ConfigureAwait(false);
        if (!fields.IsSuccess) return fields;

        var aggregates = await _descriptions.DeleteOwnedBy(AggregateType, memberId, unit, cancellationToken).ConfigureAwait(false);
        if (!aggregates.IsSuccess) return aggregates;

        var joins = await _descriptions.DeleteOwnedBy(JoinType, memberId, unit, cancellationToken).ConfigureAwait(false);
        return !joins.IsSuccess
            ? joins
            : await _descriptions.DeleteOwnedBy(DataSetSampleDescriptionType.OptionName, memberId, unit, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public IReadOnlyCollection<Type> ObservedChildTypes { get; } = [typeof(DataSetFieldMappingConfiguration)];

    /// <inheritdoc />
    /// <remarks>
    /// A field mapping the data set no longer holds, by a removed source, a replaced list or a delete, may carry transformations. Their
    /// attachments are the Transformation domain's rows, so that domain closes them in this write's unit, and a transformation only that mapping
    /// used can be deleted (FDW-8006).
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Removed(
        Type childType, IReadOnlyCollection<Guid> childIds, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => _attachments.Detach(childIds, unit, cancellationToken);

    // A text is saved, and no text removes the description the thing had: no description is invented and none is left behind.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Task<Result> Describe(
        DescriptionKey key, string thingName, DescriptionOwner? owner, string? text, ConfigurationWriteScope unit, CancellationToken cancellationToken)
        => string.IsNullOrWhiteSpace(text)
            ? _descriptions.Delete(key, unit, cancellationToken)
            : _descriptions.Save(key, thingName, owner, text, unit, cancellationToken);

    /// <inheritdoc/>
    /// <remarks>A variation has the owner its base gives it, so it is given to none.</remarks>
    public bool GiveTo(IDataSetImplementationConfiguration record, Guid organizationId)
    {
        if (record is not IOwnedDataSetConfiguration owned) return false;

        if (record.OwnerOrNone() is null)
            DataSetOwners.Set(owned, new DataSetOwner(DataOptionOwnerKinds.Organization.Name, organizationId));

        return record.OrganizationId == organizationId;
    }
}
