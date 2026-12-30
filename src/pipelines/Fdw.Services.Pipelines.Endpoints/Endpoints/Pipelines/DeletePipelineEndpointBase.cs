using System.Threading;
using Fdw.MessageLogging;
using Fdw.Services.Abstractions;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Evaluations;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;
using Fdw.Services.Pipelines.Abstractions;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>
/// Generic base endpoint for deleting a pipeline configuration.
/// </summary>
/// <typeparam name="TConfig">The pipeline implementation this endpoint serves.</typeparam>
public abstract class DeletePipelineEndpointBase<TConfig> : CrudDeleteEndpointBase<PipelineNameRequest>
    where TConfig : IPipelineImplementationConfiguration
{
    private readonly IPipelineConfigurationProvider _provider;
    private readonly WaitEvaluationOwnerRelease _release;
    private readonly IPipelineOfferService _offers;

    /// <summary>Initializes a new instance of the <see cref="DeletePipelineEndpointBase{TConfig}"/> class.</summary>
    protected DeletePipelineEndpointBase(
        ILogger<DeletePipelineEndpointBase<TConfig>> logger, IPipelineConfigurationProvider provider, IConfigurationGatewayProvider gateways, IPipelineOfferService offers) : base(logger)
    {
        _provider = provider;
        _release = new WaitEvaluationOwnerRelease(gateways, logger.ForOwner<WaitEvaluationOwnerRelease>());
        _offers = offers;
    }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "pipelines";

    /// <summary>Returns the pipeline name from the request.</summary>
    protected override string GetResourceIdentifier(PipelineNameRequest request) => request.Name;

    /// <summary>Checks whether the pipeline exists before deletion.</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<bool>> CheckExistsForDelete(PipelineNameRequest request, CancellationToken ct)
    {
        var existingResult = await _provider.Get(request.Name, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, ct).ConfigureAwait(false);
        return !existingResult.HasSucceeded(out var existing) ? existingResult.PassUp<bool>() : Result<bool>.Succeeded(existing is not null);
    }

    /// <summary>Deletes the pipeline configuration via the DataGateway.</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result> Delete(PipelineNameRequest request, CancellationToken ct)
    {
        var existingResult = await _provider.Get(request.Name, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, ct).ConfigureAwait(false);
        if (!existingResult.HasSucceeded(out var existingResultValue))
        {
            return existingResult.PassUp();
        }

        var existing = existingResultValue;
        if (existing == null)
        {
            return Result.Succeeded();
        }

        // What goes before the pipeline is removed only for somebody who may delete it (FDW-11040).
        var permitted = await _provider.MayDelete(existing, ct).ConfigureAwait(false);
        if (!permitted.IsSuccess)
        {
            return permitted;
        }

        // The pipeline's own level of evaluations on waiting runs goes with it, and a pipeline another owner's evaluation counts is not deleted (FDW-3271).
        var released = await _release.ReleasePipeline(request.Name, ct).ConfigureAwait(false);
        if (!released.IsSuccess)
        {
            return released;
        }

        // The offers of the pipeline go with it (FDW-6135): an offer is the pipeline's own configuration and is nothing without it.
        var offersRemoved = await _offers.RemoveAll(existing.Id, ct).ConfigureAwait(false);
        if (!offersRemoved.IsSuccess)
        {
            return offersRemoved;
        }

        var deleteResult = await _provider.Delete(existing.Id, ct).ConfigureAwait(false);
        if (!deleteResult.IsSuccess)
        {
            return deleteResult;
        }

        return Result.Succeeded();
    }
}
