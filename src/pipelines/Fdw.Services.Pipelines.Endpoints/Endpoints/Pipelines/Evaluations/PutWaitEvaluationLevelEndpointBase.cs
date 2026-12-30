using System.Threading;
using System.Threading.Tasks;
using Fdw.Services.Etl.Abstractions.Evaluations;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>
/// <c>PATCH /etl/wait-evaluations/...</c>: states the level of evaluations on waiting runs an owner states (FDW-3161), its mode and its evaluations together. A level that cannot be
/// (see <c>WaitEvaluationValidator</c>), or that names a notification rule or a pipeline that does not exist, is a 400 naming the member; a pipeline or schedule that does not exist
/// is a 404. Needs <c>pipelines:write</c>.
/// </summary>
public abstract class PutWaitEvaluationLevelEndpointBase : WaitEvaluationLevelEndpointBase<WaitEvaluationLevelPayload>
{
    /// <summary>Initializes a new instance of the <see cref="PutWaitEvaluationLevelEndpointBase"/> class.</summary>
    /// <param name="store">Writes the level.</param>
    protected PutWaitEvaluationLevelEndpointBase(IWaitEvaluationStore store) : base(store)
    {
    }

    /// <inheritdoc/>
    public override void Configure()
    {
        Patch(RoutePath);
        Policies("pipelines:write");
        Summary(s =>
        {
            s.Summary = "State the level of evaluations on waiting runs an owner states";
            s.Description = "Replaces the mode (Inherit, Own or None) the server, a pipeline or a schedule states: Own applies the evaluations attached to the owner, None applies none, Inherit takes the level above; the server takes Own or None.";
        });
    }

    /// <inheritdoc/>
    public override async Task HandleAsync(WaitEvaluationLevelPayload request, CancellationToken ct) =>
        await Answer(await Store.Write(OwnerKind, OwnerName(), request, ct).ConfigureAwait(false), ct).ConfigureAwait(false);
}
