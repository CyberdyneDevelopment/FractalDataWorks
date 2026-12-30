using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Endpoints.Executions;
using Fdw.Services.Authentication.Abstractions.Security;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.DataTests.Endpoints;

/// <summary>
/// POST /data-tests/runs/{Id}/cancel: cancels a data test run on the host that holds it (FDW-9940). It is the execution cancel, narrowed
/// to data test runs and served beside the other data test routes.
/// </summary>
public abstract class CancelDataTestRunEndpointBase : CancelExecutionEndpointBase
{
    /// <summary>Initializes a new instance of the <see cref="CancelDataTestRunEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="tracker">The execution tracker.</param>
    /// <param name="runControl">Stops the run.</param>
    /// <param name="userNames">The caller's name, recorded with the cancel.</param>
    protected CancelDataTestRunEndpointBase(ILogger<CancelDataTestRunEndpointBase> logger, IExecutionTracker tracker, IExecutionRunControl runControl, IUserNames userNames)
        : base(logger, tracker, runControl, userNames)
    {
    }

    /// <summary>Gets the policy the route requires.</summary>
    protected virtual string ExecutePolicy => "datatests:execute";

    /// <inheritdoc/>
    public override void Configure()
    {
        Post("/data-tests/runs/{Id}/cancel");
#if DEVELOP
        AllowAnonymous();
#else
        Policies(ExecutePolicy);
#endif
        Summary(s =>
        {
            s.Summary = "Cancel a data test run";
            s.Description = "Cancels a running data test run and stops it. A run that has finished cannot be cancelled.";
        });
    }

    /// <inheritdoc/>
    protected override bool Serves(IExecutionItemType type) => type.Id == ExecutionItemTypes.Test.Id;
}
