using Fdw.Services.Etl.Content;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Data.Transformations;
using Fdw.Data.Transformations.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Etl.Abstractions;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Etl.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Transforms;

/// <summary>
/// Turns the chains of named Transformations that the mappings on the inputs of a graph's components state into what an input applies: for every step the
/// transformation type and its parameters, by the id of the mapping.
/// </summary>
/// <remarks>
/// Why the run resolves the chains once, when it starts: a step names a Transformation by id, and finding it needs the
/// Transformation domain, which a component running per record cannot reach. Resolving up front also means a Transformation that
/// no longer resolves, is not a field-level transformation, or names an operation no option implements fails the run before
/// any record moves, naming the component and the mapping. Nothing is skipped and no transformation is assumed in its place.
/// Why it reads the Transformation domain and not its own table: the chain of a DATA SET field mapping is resolved from the
/// same Transformations (FDW-846), so a Transformation edited once changes both.
/// </remarks>
public static class FieldTransformChains
{
    /// <summary>
    /// Resolves the chains stated by the mappings of <paramref name="components"/>.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="components">The components whose mappings are searched; null for a graph with none.</param>
    /// <param name="transformations">The Transformation provider; needed only when some mapping states a chain.</param>
    /// <param name="logger">The logger the refusals are written to.</param>
    /// <param name="cancellationToken">Cancels the resolution.</param>
    /// <returns>
    /// The resolved chains by mapping id (empty when no mapping states a chain), or the failure naming the component, the mapping
    /// and the step that could not be resolved.
    /// </returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Task<Result<IReadOnlyDictionary<Guid, IReadOnlyList<IFieldMappingTransformation>>>> Resolve<TOwner>(
        IEnumerable<PipelineComponentConfiguration>? components,
        ITransformationConfigurationProvider? transformations,
        ILogger<TOwner> logger,
        CancellationToken cancellationToken = default)
        => ResolveStarted(components, transformations, logger, null, cancellationToken);

    // The same, for a run that carries the content it was started with (FDW-11040): each transformation read is compared with it.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<IReadOnlyDictionary<Guid, IReadOnlyList<IFieldMappingTransformation>>>> ResolveStarted<TOwner>(
        IEnumerable<PipelineComponentConfiguration>? components,
        ITransformationConfigurationProvider? transformations,
        ILogger<TOwner> logger,
        RunContentList? started,
        CancellationToken cancellationToken)
    {
        var chains = new Dictionary<Guid, IReadOnlyList<IFieldMappingTransformation>>();
        foreach (var component in components ?? [])
        {
            foreach (var mapping in component.Fields.Where(mapping => mapping.TransformationChain.Count > 0))
            {
                var chain = await ResolveMapping(component.Name, mapping, transformations, logger, started, cancellationToken).ConfigureAwait(false);
                if (!chain.HasSucceeded(out var chainValue))
                {
                    return chain.PassUp<IReadOnlyDictionary<Guid, IReadOnlyList<IFieldMappingTransformation>>>();
                }

                chains[mapping.Id] = chainValue!;
            }
        }

        FieldChainLog<TOwner>.ChainsResolved(logger, chains.Count, chains.Values.Sum(chain => chain.Count));
        return Result<IReadOnlyDictionary<Guid, IReadOnlyList<IFieldMappingTransformation>>>.Succeeded(chains);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<IReadOnlyList<IFieldMappingTransformation>>> ResolveMapping<TOwner>(
        string component,
        PipelineComponentFieldConfiguration mapping,
        ITransformationConfigurationProvider? transformations,
        ILogger<TOwner> logger,
        RunContentList? started,
        CancellationToken cancellationToken)
    {
        if (transformations is null)
        {
            return Failure.From(
                FieldChainLog<TOwner>.TransformationProviderMissing(logger, component, mapping.TargetField));
        }

        var chain = new List<IFieldMappingTransformation>();
        foreach (var step in mapping.TransformationChain.OrderBy(step => step.Ordinal))
        {
            var resolved = await ResolveStep(component, mapping, step, transformations, logger, started, cancellationToken).ConfigureAwait(false);
            if (!resolved.HasSucceeded(out var resolvedValue))
            {
                return resolved.PassUp<IReadOnlyList<IFieldMappingTransformation>>();
            }

            chain.Add(resolvedValue!);
        }

        return Result<IReadOnlyList<IFieldMappingTransformation>>.Succeeded(chain);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<IFieldMappingTransformation>> ResolveStep<TOwner>(
        string component,
        PipelineComponentFieldConfiguration mapping,
        PipelineComponentFieldTransformationConfiguration step,
        ITransformationConfigurationProvider transformations,
        ILogger<TOwner> logger,
        RunContentList? started,
        CancellationToken cancellationToken)
    {
        // Record-only: a chain uses the transformation's operations, not its description; it needs no DescriptionLanguage (FDW-10803). The level and caller are unchanged.
        // A failed read is passed up with its own code; only a transformation that is not there answers TransformationMissing (FDW-8952).
        var read = (await transformations.Get(step.TransformationId, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false)).WhenAbsent(
            () => Failure.From(
                FieldChainLog<TOwner>.TransformationMissing(logger, component, mapping.TargetField, step.TransformationId)));
        if (!read.HasSucceeded(out var readValue))
        {
            return read.PassUp<IFieldMappingTransformation>();
        }

        var found = readValue!;
        if (started?.Holds(found, component, logger) is { IsSuccess: false } changed)
        {
            return changed.PassUp<IFieldMappingTransformation>();
        }

        if (found is not IFieldTransformationConfiguration field)
        {
            return Failure.From(
                FieldChainLog<TOwner>.TransformationNotFieldLevel(logger, component, mapping.TargetField, found.Name, found.Implementation));
        }

        if (TransformationTypes.ByName(field.TransformationType) is not FieldTransformationBase)
        {
            return Failure.From(
                FieldChainLog<TOwner>.TransformationOperationUnknown(logger, component, mapping.TargetField, field.Name, field.TransformationType));
        }

        var parameters = field.Parameters.ToDictionary(parameter => parameter.Name, parameter => parameter.Value, StringComparer.Ordinal);
        return Result<IFieldMappingTransformation>.Succeeded(new FieldMappingTransformation(field.TransformationType, step.Ordinal, parameters));
    }
}
