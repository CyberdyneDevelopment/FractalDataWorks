using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Calculations;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Calculations.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Web.RestEndpoints.Pagination;

namespace Fdw.Calculations.Endpoints.CalculationEntities;

/// <summary>
/// Base endpoint for executing a calculation entity.
/// Route: POST /calculation-entities/{id}/execute
/// </summary>
public abstract class ExecuteCalculationEntityEndpointBase : Endpoint<ExecuteCalculationEntityRequest, ExecuteCalculationEntityResponse>
{
    private readonly ICalculationEntityService _service;
    private readonly IDataGatewayProvider _dataGateways;

    /// <summary>
    /// Initializes a new instance of <see cref="ExecuteCalculationEntityEndpointBase"/>.
    /// </summary>
    protected ExecuteCalculationEntityEndpointBase(ICalculationEntityService service, IDataGatewayProvider dataGateways)
    {
        _service = service;
        _dataGateways = dataGateways;
    }

    /// <inheritdoc/>
    public override void Configure()
    {
        Post("calculation-entities/{Id}/execute");
#if DEVELOP
        AllowAnonymous();
#else
        Policies("calculation-entities:execute");
#endif
        Summary(s =>
        {
            s.Summary = "Execute a calculation entity";
            s.Description = "Executes the specified calculation entity and returns the result.";
        });
    }

    /// <inheritdoc/>
    public override async Task HandleAsync(ExecuteCalculationEntityRequest req, CancellationToken ct)
    {
        var stopwatch = Stopwatch.StartNew();

        var entityResult = await _service.GetCalculationById(req.Id, ct).ConfigureAwait(false);
        if (!entityResult.HasSucceeded(out var entityResultValue))
        {
            // Why Caused: the read passes up whole, so a cancel answers as a cancel, never as this not-found (FDW-6830).
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(entityResult.Caused(CalculationsAnswerLog<ExecuteCalculationEntityEndpointBase>.ExecuteCalculationEntityNotFound(Logger.ForOwner<ExecuteCalculationEntityEndpointBase>())), HttpContext)).ConfigureAwait(false);
            return;
        }

        var entity = entityResultValue!;
        var rowCap = await PaginationQuery.ResolveCalculatedRowCap(HttpContext, Logger.ForOwner<ExecuteCalculationEntityEndpointBase>(), ct).ConfigureAwait(false);
        if (!rowCap.HasSucceeded(out var rowCapValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(
                rowCap.PassUp<ExecuteCalculationEntityResponse>(), HttpContext)).ConfigureAwait(false);
            return;
        }

        var context = CreateExecutionContext(rowCapValue);

        var result = await _service.ExecuteCalculation(entity.Name, context, ct).ConfigureAwait(false);

        stopwatch.Stop();

        if (!result.HasSucceeded(out var resultValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(
                result.PassUp<ExecuteCalculationEntityResponse>(), HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(new ExecuteCalculationEntityResponse
        {
            CalculationName = entity.Name,
            ResultJson = resultValue ?? string.Empty,
            DurationMs = stopwatch.ElapsedMilliseconds
        }, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Creates the execution context for the calculation. Override to provide custom context.
    /// </summary>
    protected virtual ICalculationContext CreateExecutionContext(int dataSetRowCap) => new CalculationContext(
        _dataGateways,
        new Dictionary<string, object?>(StringComparer.Ordinal) { [CalculationDataSetRead.RowCapParameterName] = dataSetRowCap });
}
