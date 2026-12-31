using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Configuration;
using Fdw.Data.DataSets;
using Fdw.Data.Transformations.Configuration;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Pipelines.Abstractions.Content;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Logging;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.Transformations;

/// <summary>Supplies the Transformation domain configuration (<c>transform.Transformation</c>).</summary>
/// <remarks>
/// A transformation's <c>Description</c>, whatever its kind, is not a column of any of the seven kinds' tables (FDW-6208): it is a row of the descriptions table under the
/// description type <c>Transformation</c>, written in the unit of the transformation's save, read with every transformation this provider composes with its filled members,
/// and removed with the transformation. A list search finds a transformation by its name and its description (FDW-8146).
/// </remarks>
public sealed class TransformationConfigurationProvider
    : DomainConfigurationProviderBase<ITransformationImplementationConfiguration>,
      ITransformationConfigurationProvider,
      ITransformationAttachmentProvider,
      IConfigurationWriteObserver<ITransformationImplementationConfiguration>,
      IConfigurationOwnText<ITransformationImplementationConfiguration>,
      IReferencedConfigurationProvider<ITransformationImplementationConfiguration>,
      IConfigurationTableCarriesTenant,
      IConfigurationChangeAdmission<ITransformationImplementationConfiguration>
{
    private const string DescriptionSubType = DescriptionTextSubType.OptionName;

    private const string AttachmentContainer = "FieldMappingTransformation";

    private readonly IDescriptionWriter _writer;
    private readonly IDescriptionQueries _queries;
    private readonly IRunContentSaveGate _saveGate;
    private readonly ILogger<TransformationConfigurationProvider> _logger;

    /// <summary>Initializes a new instance of the <see cref="TransformationConfigurationProvider"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection this domain's configuration rows are read from and written to.</param>
    /// <param name="pathName">The schema its rows live in -- passed by its registration.</param>
    /// <param name="containerName">The container its rows live in -- passed by its registration.</param>
    /// <param name="writer">Writes each transformation's description in the unit of the transformation's save (FDW-6208).</param>
    /// <param name="queries">Lets a list search the descriptions of the transformations and read each one's own with its row (FDW-8146).</param>
    /// <param name="saveGate">Judges whose rights a change would be run with.</param>
    public TransformationConfigurationProvider(
        ILogger<TransformationConfigurationProvider> logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string containerName,
        IDescriptionWriter writer,
        IDescriptionQueries queries,
        IRunContentSaveGate saveGate)
        : base(logger, gatewayProvider, dataStoreName, pathName, containerName)
    {
        _writer = writer;
        _queries = queries;
        _saveGate = saveGate;
        _logger = logger ?? NullLogger<TransformationConfigurationProvider>.Instance;
    }

    /// <inheritdoc />
    public IReadOnlyList<string> SearchedFields { get; } = [nameof(DomainConfiguration.Name)];

    /// <inheritdoc />
    public string DescriptionType => TransformationDescriptionType.OptionName;

    /// <inheritdoc />
    public IReadOnlyList<string> ContainedDescriptionTypes { get; } = [];

    /// <inheritdoc />
    public IDescriptionQueries Descriptions => _queries;

    /// <inheritdoc />
    public void SetOwnText(ITransformationImplementationConfiguration record, string text) => record.Description = text;

    /// <inheritdoc />
    /// <remarks>
    /// An attachment (<c>transform.FieldMappingTransformation</c>) is a row of this domain that refers to a field mapping by its Id, so the domain
    /// whose field mappings go asks here, and writes no table of this domain itself.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Detach(
        IReadOnlyCollection<Guid> fieldMappingIds, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        var declared = unit.Container(PathName, AttachmentContainer);
        if (!declared.HasSucceeded(out _)) return declared.PassUp();

        FieldMappingAttachmentLog<TransformationConfigurationProvider>.Closing(_logger, fieldMappingIds.Count);
        var attachments = new DataStoreTarget(DataStoreName, PathName, AttachmentContainer);
        foreach (var fieldMappingId in fieldMappingIds)
        {
            var closed = await unit.Write(
                new ConfigurationRetireCommand(
                    new Dictionary<string, object?>(StringComparer.Ordinal) { [nameof(FieldMappingTransformationConfiguration.DataSetFieldMappingId)] = fieldMappingId },
                    markDeleted: true),
                attachments,
                cancellationToken).ConfigureAwait(false);
            if (!closed.HasSucceeded(out _)) return closed.PassUp();
        }

        return Result.Succeeded();
    }

    /// <inheritdoc />
    /// <remarks>A transformation saved with no text removes the one it had; nothing invents one.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Written(ITransformationImplementationConfiguration record, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => _writer.Describe(DescriptionType, DescriptionSubType, record.Id, record.Name, record.Description, unit, cancellationToken);

    /// <inheritdoc />
    /// <remarks>A transformation's descriptions name it, so they go with it, in every language, before it is retired.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> RemoveReferences(Guid memberId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => _writer.DeleteAbout(DescriptionType, memberId, unit, cancellationToken);

    /// <inheritdoc />
    /// <remarks>A transformation is found by Id, so a new one changes nothing a run does.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> AdmitsNew(
        ITransformationImplementationConfiguration record, bool placeStated, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => Task.FromResult(Result.Succeeded());

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> AdmitsChange(
        ConfigurationStoredMember stored, ITransformationImplementationConfiguration record, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        var before = await ReadStoredUnfilled(stored.Id, unit, cancellationToken).ConfigureAwait(false);
        return !before.HasSucceeded(out var beforeValue) || beforeValue is null
            ? before.PassUp()
            : await _saveGate.Admits(new RunContentChange(RunContentKinds.Transformation, stored.Id, beforeValue, record), cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> AdmitsDelete(ConfigurationStoredMember stored, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        var before = await ReadStoredUnfilled(stored.Id, unit, cancellationToken).ConfigureAwait(false);
        return !before.HasSucceeded(out var beforeValue) || beforeValue is null
            ? before.PassUp()
            : await _saveGate.Admits(new RunContentChange(RunContentKinds.Transformation, stored.Id, beforeValue, null), cancellationToken).ConfigureAwait(false);
    }
}
