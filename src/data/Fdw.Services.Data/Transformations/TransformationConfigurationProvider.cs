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
      IConfigurationTableCarriesTenant
{
    private const string DescriptionSubType = DescriptionTextSubType.OptionName;

    private const string AttachmentContainer = "FieldMappingTransformation";

    private readonly IDescriptionWriter _writer;
    private readonly IDescriptionQueries _queries;
    private readonly ILogger<TransformationConfigurationProvider> _logger;

    /// <summary>Initializes a new instance of the <see cref="TransformationConfigurationProvider"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection this domain's configuration rows are read from and written to.</param>
    /// <param name="pathName">The schema its rows live in -- passed by its registration.</param>
    /// <param name="containerName">The container its rows live in -- passed by its registration.</param>
    /// <param name="writer">Writes each transformation's description in the unit of the transformation's save (FDW-6208).</param>
    /// <param name="queries">Lets a list search the descriptions of the transformations and read each one's own with its row (FDW-8146).</param>
    public TransformationConfigurationProvider(
        ILogger<TransformationConfigurationProvider> logger,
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
    public async Task<IGenericResult> Detach(
        IReadOnlyCollection<Guid> fieldMappingIds, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        var declared = unit.Container(PathName, AttachmentContainer);
        if (declared.IsFailure) return declared;

        FieldMappingAttachmentLog.Closing(_logger, fieldMappingIds.Count);
        var attachments = new DataStoreTarget(DataStoreName, PathName, AttachmentContainer);
        foreach (var fieldMappingId in fieldMappingIds)
        {
            var closed = await unit.Write(
                new ConfigurationRetireCommand(
                    new Dictionary<string, object?>(StringComparer.Ordinal) { [nameof(FieldMappingTransformationConfiguration.DataSetFieldMappingId)] = fieldMappingId },
                    markDeleted: true),
                attachments,
                cancellationToken).ConfigureAwait(false);
            if (closed.IsFailure) return closed;
        }

        return GenericResult.Success();
    }

    /// <inheritdoc />
    /// <remarks>A transformation saved with no text removes the one it had; nothing invents one.</remarks>
    public Task<IGenericResult> Written(ITransformationImplementationConfiguration record, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => _writer.Describe(DescriptionType, DescriptionSubType, record.Id, record.Name, record.Description, unit, cancellationToken);

    /// <inheritdoc />
    /// <remarks>A transformation's descriptions name it, so they go with it, in every language, before it is retired.</remarks>
    public Task<IGenericResult> RemoveReferences(Guid memberId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => _writer.DeleteAbout(DescriptionType, memberId, unit, cancellationToken);
}
