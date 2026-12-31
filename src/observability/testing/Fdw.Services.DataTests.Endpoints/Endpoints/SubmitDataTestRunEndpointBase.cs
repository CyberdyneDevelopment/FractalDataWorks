using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Services.DataTests.Clients.Models;
using Fdw.Services.DataTests.Runs;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;

namespace Fdw.Services.DataTests.Endpoints;

/// <summary>Submits a run of a saved data test suite and answers with its id before the scenarios end.</summary>
public abstract class SubmitDataTestRunEndpointBase : Endpoint<SubmitDataTestRunRequest, SubmitDataTestRunResponse>
{
    private const string ApiTrigger = "Api";

    private readonly IDataTestRuns _runs;

    /// <summary>Initializes a new instance of the <see cref="SubmitDataTestRunEndpointBase"/> class.</summary>
    /// <param name="runs">Runs saved suites.</param>
    protected SubmitDataTestRunEndpointBase(IDataTestRuns runs)
    {
        _runs = runs;
    }

    /// <summary>Gets the policy the route requires.</summary>
    protected virtual string ExecutePolicy => "datatests:execute";

    /// <inheritdoc/>
    public override void Configure()
    {
        Post("/data-tests/suites/{Name}/runs");
#if DEVELOP
        AllowAnonymous();
#else
        Policies(ExecutePolicy);
#endif
        Summary(s =>
        {
            s.Summary = "Run a data test suite";
            s.Description = "Records a run of the saved suite and answers 202 with its id; the scenarios run on the host after the answer, as the caller and in the caller's tenant. A host that already runs as many as its setting allows refuses the submit.";
        });
    }

    /// <inheritdoc/>
    public override async Task HandleAsync(SubmitDataTestRunRequest req, CancellationToken ct)
    {
        var submitted = await _runs.Submit(req.Name, ApiTrigger, ct).ConfigureAwait(false);
        if (!submitted.HasSucceeded(out var runId))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(submitted, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.ResponseAsync(new SubmitDataTestRunResponse { RunId = runId }, StatusCodes.Status202Accepted, ct).ConfigureAwait(false);
    }
}
