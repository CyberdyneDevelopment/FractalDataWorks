using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Services.DataTests.Clients.Models;
using Fdw.Services.DataTests.Runs;
using Fdw.Web.RestEndpoints.ErrorMapping;

namespace Fdw.Services.DataTests.Endpoints;

/// <summary>Reads a data test run: its state, and each scenario's and step's outcome.</summary>
public abstract class GetDataTestRunEndpointBase : Endpoint<GetDataTestRunRequest, DataTestRunResponse>
{
    private readonly IDataTestRuns _runs;

    /// <summary>Initializes a new instance of the <see cref="GetDataTestRunEndpointBase"/> class.</summary>
    /// <param name="runs">Runs saved suites.</param>
    protected GetDataTestRunEndpointBase(IDataTestRuns runs)
    {
        _runs = runs;
    }

    /// <summary>Gets the policy the route requires.</summary>
    protected virtual string ReadPolicy => "datatests:read";

    /// <inheritdoc/>
    public override void Configure()
    {
        Get("/data-tests/runs/{Id}");
#if DEVELOP
        AllowAnonymous();
#else
        Policies(ReadPolicy);
#endif
        Summary(s =>
        {
            s.Summary = "Read a data test run";
            s.Description = "Answers with the run from the run record, running or ended: each scenario in the suite's order and, once it has ended, each of its steps with its outcome and the reason it did not pass.";
        });
    }

    /// <inheritdoc/>
    public override async Task HandleAsync(GetDataTestRunRequest req, CancellationToken ct)
    {
        var read = await _runs.Read(req.Id, ct).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } run)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(read, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(
            new DataTestRunResponse
            {
                RunId = run.ExecutionId,
                SuiteName = run.SuiteName,
                State = run.State.Name,
                StartedAt = run.StartedAt,
                CompletedAt = run.CompletedAt,
                ResultMessage = run.ResultMessage,
                Scenarios =
                [
                    .. run.Scenarios.Select(scenario => new DataTestScenarioResponse
                    {
                        Ordinal = scenario.Ordinal,
                        Name = scenario.Name,
                        State = scenario.State.Name,
                        Outcome = scenario.Outcome,
                        Reason = scenario.Reason,
                        StartedAt = scenario.StartedAt,
                        CompletedAt = scenario.CompletedAt,
                        Steps =
                        [
                            .. scenario.Steps.Select(step => new DataTestStepResponse
                            {
                                Ordinal = step.Ordinal,
                                Text = step.Text,
                                Outcome = step.Outcome,
                                Reason = step.Reason,
                                StartedAt = step.StartedAt,
                                Duration = step.Duration,
                            }),
                        ],
                    }),
                ],
            },
            ct).ConfigureAwait(false);
    }
}
