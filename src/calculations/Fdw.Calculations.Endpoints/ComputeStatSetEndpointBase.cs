using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Services.Data.Abstractions.Visualization;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.Extensions.Logging;
using Fdw.Results;

namespace Fdw.Calculations.Endpoints;

/// <summary>
/// Base endpoint for computing statistical summaries (StatSet) for specified columns.
/// </summary>
public abstract class ComputeStatSetEndpointBase : Endpoint<StatSetRequest, StatSetResponse>
{
    private readonly IStatSetService _statSetService;

/// <summary>
    /// Gets the logger instance.
    /// </summary>
    protected ILogger<ComputeStatSetEndpointBase> EndpointLogger { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="ComputeStatSetEndpointBase"/> class.
    /// </summary>
    protected ComputeStatSetEndpointBase(ILogger<ComputeStatSetEndpointBase> logger, IStatSetService statSetService)
    {
        EndpointLogger = logger;
        _statSetService = statSetService;
    }

    /// <inheritdoc />
    public override void Configure()
    {
        Post("/data-preview/statset");
#if DEVELOP
        AllowAnonymous();
#else
        Policies("authenticated");
#endif
        ConfigureEndpoint();
    }

    /// <summary>
    /// Override to configure endpoint-specific settings (summary, tags, etc.).
    /// </summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(StatSetRequest req, CancellationToken ct)
    {
        
        CalculationEndpointLog<ComputeStatSetEndpointBase>.ExecutingCalculation(EndpointLogger, "statset", "ComputeStatSet");

        var result = await _statSetService.ComputeStatSet(req, ct).ConfigureAwait(false);

        if (!result.HasSucceeded(out var resultValue))
        {
            if (result.IsFailure)
                CalculationEndpointLog<ComputeStatSetEndpointBase>.ValidationFailed(EndpointLogger, result.FailureReason().Message);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(resultValue!, ct).ConfigureAwait(false);
    }
}
