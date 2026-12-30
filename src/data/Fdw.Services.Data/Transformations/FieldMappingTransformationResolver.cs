using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.Transformations.Configuration;
using Fdw.Data.Transformations;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.Transformations;

/// <summary>
/// Resolves, for a data-set source, the transformation chain attached to each of its field mappings
/// (<c>transform.FieldMappingTransformation</c>), in chain order.
/// </summary>
/// <remarks>
/// <para>
/// This is what makes an attached transformation do something. The attachment rows were written by
/// the field-mapping endpoints but nothing read them when data was read (FDW-877).
/// </para>
/// <para>
/// It reads through the configuration gateway, not the data gateway, for two reasons: attachments are
/// configuration rows, and the data gateway is what calls this, so depending on it would be a cycle.
/// Any unresolvable link (a missing transformation, or a type that is not a per-field operation) fails
/// the whole resolution. Dropping the link would return untransformed data as if it had been
/// transformed.
/// </para>
/// </remarks>
public sealed class FieldMappingTransformationResolver
{
    private const string PathName = "transform";
    private const string ContainerName = "FieldMappingTransformation";

    private static readonly IFilterOperator EqualOperator = FilterOperators.ByName("Equal")
        ?? throw new InvalidOperationException("FilterOperators.Equal not found");

    private readonly IConfigurationGatewayProvider _gatewayProvider;
    private readonly TransformationConfigurationProvider _transformations;
    private readonly ILogger<FieldMappingTransformationResolver> _logger;

    /// <summary>Initializes a new instance of the <see cref="FieldMappingTransformationResolver"/> class.</summary>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="transformations">Resolves an attached transformation by its Id, and names its store.</param>
    /// <param name="logger">The logger.</param>
    public FieldMappingTransformationResolver(
        IConfigurationGatewayProvider gatewayProvider,
        TransformationConfigurationProvider transformations,
        ILogger<FieldMappingTransformationResolver>? logger = null)
    {
        _gatewayProvider = gatewayProvider;
        _transformations = transformations;
        _logger = logger ?? NullLogger<FieldMappingTransformationResolver>.Instance;
    }

    /// <summary>
    /// Gets the chain for every field mapping of <paramref name="source"/> that has attachments, keyed by
    /// logical field name. A field with no attachments has no entry.
    /// </summary>
    /// <param name="source">The source whose stored mappings are resolved.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyDictionary<string, IReadOnlyList<ResolvedFieldTransformation>>>> ForSource(
        DataSetSourceConfiguration source, CancellationToken cancellationToken = default)
    {
        var chains = new Dictionary<string, IReadOnlyList<ResolvedFieldTransformation>>(StringComparer.Ordinal);
        var mappings = source.Mappings.Where(m => m.IsCurrent && !m.IsDeleted).ToList();
        if (mappings.Count == 0)
            return Result<IReadOnlyDictionary<string, IReadOnlyList<ResolvedFieldTransformation>>>.Succeeded(chains);

        var gateway = _gatewayProvider.Get(_transformations.DataStoreName);
        if (!gateway.HasSucceeded(out var gatewayValue))
            return gateway.PassUp<IReadOnlyDictionary<string, IReadOnlyList<ResolvedFieldTransformation>>>();

        var target = new DataStoreTarget(_transformations.DataStoreName, PathName, ContainerName);

        foreach (var mapping in mappings)
        {
            var attachments = await gatewayValue!.Execute<IEnumerable<FieldMappingTransformationConfiguration>>(
                new QueryCommand<FieldMappingTransformationConfiguration> { Filter = ActiveFor(mapping.Id) },
                target,
                cancellationToken).ConfigureAwait(false);
            if (!attachments.HasSucceeded(out var attachmentValues))
            {
                FieldMappingTransformationResolverLog<FieldMappingTransformationResolver>.AttachmentsUnreadable(_logger, source.SourceName, mapping.LogicalFieldName);
                return attachments.PassUp<IReadOnlyDictionary<string, IReadOnlyList<ResolvedFieldTransformation>>>();
            }

            var chain = new List<ResolvedFieldTransformation>();
            foreach (var attachment in attachmentValues!.OrderBy(a => a.Ordinal))
            {
                // A failed read is passed up with its own code; only a transformation that is not there answers TransformationMissing (FDW-8952).
                var read = (await _transformations.Get(attachment.TransformationId, cancellationToken).ConfigureAwait(false)).WhenAbsent(
                    () => Failure.From(
                        FieldMappingTransformationResolverLog<FieldMappingTransformationResolver>.TransformationMissing(_logger, mapping.LogicalFieldName, attachment.TransformationId)));
                if (!read.HasSucceeded(out var transformationValue))
                {
                    return read.PassUp<IReadOnlyDictionary<string, IReadOnlyList<ResolvedFieldTransformation>>>();
                }

                var transformation = transformationValue!;
                if (transformation is not IFieldTransformationConfiguration field)
                {
                    return Failure.From(
                        FieldMappingTransformationResolverLog<FieldMappingTransformationResolver>.TransformationNotFieldLevel(
                            _logger, mapping.LogicalFieldName, transformation.Name, transformation.Implementation));
                }

                if (TransformationTypes.ByName(field.TransformationType) is not FieldTransformationBase operation)
                {
                    return Failure.From(
                        FieldMappingTransformationResolverLog<FieldMappingTransformationResolver>.OperationUnknown(
                            _logger, field.Name, field.TransformationType));
                }

                chain.Add(new ResolvedFieldTransformation(
                    field.Name,
                    operation,
                    field.Parameters.ToDictionary(p => p.Name, p => p.Value, StringComparer.Ordinal)));
            }

            if (chain.Count > 0)
                chains[mapping.LogicalFieldName] = chain;
        }

        FieldMappingTransformationResolverLog<FieldMappingTransformationResolver>.Resolved(_logger, source.SourceName, chains.Count);
        return Result<IReadOnlyDictionary<string, IReadOnlyList<ResolvedFieldTransformation>>>.Succeeded(chains);
    }

    /// <summary>
    /// Gets the stored links of every field mapping of <paramref name="source"/> that has attachments, keyed by logical field name and in chain
    /// order: what a conversion to a Graph data set carries as an input mapping's chain (FDW-6973), which states each link by its transformation.
    /// </summary>
    /// <param name="source">The source whose stored mappings are read.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The links by field; a field with none has no entry.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyDictionary<string, IReadOnlyList<AttachedFieldTransformation>>>> Attached(
        DataSetSourceConfiguration source, CancellationToken cancellationToken = default)
    {
        var links = new Dictionary<string, IReadOnlyList<AttachedFieldTransformation>>(StringComparer.Ordinal);
        var mappings = source.Mappings.Where(m => m.IsCurrent && !m.IsDeleted).ToList();
        if (mappings.Count == 0)
            return Result<IReadOnlyDictionary<string, IReadOnlyList<AttachedFieldTransformation>>>.Succeeded(links);

        var gateway = _gatewayProvider.Get(_transformations.DataStoreName);
        if (!gateway.HasSucceeded(out var gatewayValue))
            return gateway.PassUp<IReadOnlyDictionary<string, IReadOnlyList<AttachedFieldTransformation>>>();

        var target = new DataStoreTarget(_transformations.DataStoreName, PathName, ContainerName);
        foreach (var mapping in mappings)
        {
            var attachments = await gatewayValue!.Execute<IEnumerable<FieldMappingTransformationConfiguration>>(
                new QueryCommand<FieldMappingTransformationConfiguration> { Filter = ActiveFor(mapping.Id) },
                target,
                cancellationToken).ConfigureAwait(false);
            if (!attachments.HasSucceeded(out var attachmentValues))
            {
                FieldMappingTransformationResolverLog<FieldMappingTransformationResolver>.AttachmentsUnreadable(_logger, source.SourceName, mapping.LogicalFieldName);
                return attachments.PassUp<IReadOnlyDictionary<string, IReadOnlyList<AttachedFieldTransformation>>>();
            }

            var chain = new List<AttachedFieldTransformation>();
            foreach (var attachment in attachmentValues!.OrderBy(a => a.Ordinal))
            {
                // A failed read is passed up with its own code; only a transformation that is not there answers TransformationMissing (FDW-8952).
                var transformation = (await _transformations.Get(attachment.TransformationId, cancellationToken).ConfigureAwait(false)).WhenAbsent(
                    () => Failure.From(
                        FieldMappingTransformationResolverLog<FieldMappingTransformationResolver>.TransformationMissing(_logger, mapping.LogicalFieldName, attachment.TransformationId)));
                if (!transformation.HasSucceeded(out var transformationValue))
                    return transformation.PassUp<IReadOnlyDictionary<string, IReadOnlyList<AttachedFieldTransformation>>>();
                chain.Add(new AttachedFieldTransformation(attachment.TransformationId, transformationValue!.Name, attachment.Ordinal));
            }

            if (chain.Count > 0)
                links[mapping.LogicalFieldName] = chain;
        }

        return Result<IReadOnlyDictionary<string, IReadOnlyList<AttachedFieldTransformation>>>.Succeeded(links);
    }

    private static FilterExpression ActiveFor(Guid fieldMappingId) => new()
    {
        Root = new FilterGroup
        {
            Operator = LogicalOperator.And,
            Nodes =
            [
                new FilterCondition { PropertyName = nameof(FieldMappingTransformationConfiguration.IsCurrent), Operator = EqualOperator, Value = true },
                new FilterCondition { PropertyName = nameof(FieldMappingTransformationConfiguration.IsDeleted), Operator = EqualOperator, Value = false },
                new FilterCondition { PropertyName = nameof(FieldMappingTransformationConfiguration.DataSetFieldMappingId), Operator = EqualOperator, Value = fieldMappingId },
            ]
        }
    };
}
