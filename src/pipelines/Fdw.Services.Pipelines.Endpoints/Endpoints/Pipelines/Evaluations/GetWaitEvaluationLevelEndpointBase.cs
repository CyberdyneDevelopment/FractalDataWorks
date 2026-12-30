using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Services.Etl.Abstractions.Evaluations;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>
/// <c>GET /etl/wait-evaluations/...</c>: the level of evaluations on waiting runs an owner states (FDW-3161). An owner that states none answers the mode Inherit with no evaluations;
/// a pipeline or schedule that does not exist is a 404. Needs <c>pipelines:read</c>.
/// </summary>
public abstract class GetWaitEvaluationLevelEndpointBase : WaitEvaluationLevelEndpointBase<EmptyRequest>
{
    /// <summary>Initializes a new instance of the <see cref="GetWaitEvaluationLevelEndpointBase"/> class.</summary>
    /// <param name="store">Reads the level.</param>
    protected GetWaitEvaluationLevelEndpointBase(IWaitEvaluationStore store) : base(store)
    {
    }

    /// <inheritdoc/>
    public override void Configure()
    {
        Get(RoutePath);
        Policies("pipelines:read");
        Summary(s =>
        {
            s.Summary = "Read the level of evaluations on waiting runs an owner states";
            s.Description = "Answers the mode (Inherit, Own or None) the server, a pipeline or a schedule states. The evaluations are attached to the owner through the evaluation routes. An owner that states nothing answers Inherit.";
        });
    }

    /// <inheritdoc/>
    public override async Task HandleAsync(EmptyRequest request, CancellationToken ct) =>
        await Answer(await Store.Read(OwnerKind, OwnerName(), ct).ConfigureAwait(false), ct).ConfigureAwait(false);
}
