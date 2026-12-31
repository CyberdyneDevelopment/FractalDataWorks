using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Services.Data.Abstractions.Visualization;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.Extensions.Logging;
using Fdw.Results;

namespace Fdw.Calculations.Endpoints;

/// <summary>
/// Base endpoint for computing grouped statistical summaries (StatSet) with dimensions.
/// </summary>
public abstract class ComputeGroupedStatSetEndpointBase : Endpoint<GroupedStatSetRequest, GroupedStatSetResponse>
{
    private readonly IStatSetService _statSetService;

/// <summary>
    /// Gets the logger instance.
    /// </summary>
    protected ILogger<ComputeGroupedStatSetEndpointBase> EndpointLogger { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="ComputeGroupedStatSetEndpointBase"/> class.
    /// </summary>
    protected ComputeGroupedStatSetEndpointBase(ILogger<ComputeGroupedStatSetEndpointBase> logger, IStatSetService statSetService)
    {
        EndpointLogger = logger;
        _statSetService = statSetService;
    }

    /// <inheritdoc />
    public override void Configure()
    {
        Post("/data-preview/statset/grouped");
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
    public override async Task HandleAsync(GroupedStatSetRequest req, CancellationToken ct)
    {
        
        CalculationEndpointLog<ComputeGroupedStatSetEndpointBase>.ExecutingCalculation(EndpointLogger, "statset-grouped", "ComputeGroupedStatSet");

        var result = await _statSetService.ComputeGroupedStatSet(req, ct).ConfigureAwait(false);

        if (!result.HasSucceeded(out var resultValue))
        {
            if (result.IsFailure)
                CalculationEndpointLog<ComputeGroupedStatSetEndpointBase>.ValidationFailed(EndpointLogger, result.FailureReason().Message);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(resultValue!, ct).ConfigureAwait(false);
    }
}
