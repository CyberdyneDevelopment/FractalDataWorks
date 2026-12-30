using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Abstractions.Results;
using Fdw.Results;
using Fdw.ServiceTypes.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Policies;

/// <summary>
/// The base of every policy (FDW-9493): a policy acts through <see cref="Act"/>, never through a command, so <see cref="Execute"/> refuses with <c>NoServiceToExecute</c>.
/// </summary>
/// <typeparam name="TConfiguration">The configuration of the policy type.</typeparam>
public abstract class PolicyBase<TConfiguration> : IPolicy<IEvaluationSubject>
    where TConfiguration : IPolicyImplementationConfiguration
{
    /// <summary>Initializes a new instance of the <see cref="PolicyBase{TConfiguration}"/> class.</summary>
    /// <param name="configuration">The policy's configuration.</param>
    /// <param name="logger">The logger a failure of the policy writes to.</param>
    protected PolicyBase(TConfiguration configuration, ILogger logger)
    {
        Configuration = configuration;
        Logger = logger;
    }

    /// <summary>Gets the policy's configuration.</summary>
    protected TConfiguration Configuration { get; }

    /// <summary>Gets the logger a failure of the policy writes to.</summary>
    protected ILogger Logger { get; }

    /// <inheritdoc/>
    public string Id => Configuration.Id.ToString("D");

    /// <inheritdoc/>
    public string ServiceType => Configuration.Implementation;

    /// <inheritdoc/>
    public bool IsAvailable => true;

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public abstract Task<Result> Act(PolicyFiring<IEvaluationSubject> firing, CancellationToken cancellationToken = default);

    /// <inheritdoc/>
    [ReturnsResultCodes(61015)]
    public Task<Result<T>> Execute<T>(IGenericCommand command, CancellationToken cancellationToken = default)
        => Task.FromResult<Result<T>>(Failure.From(ServiceTypeResultCodes.ByName("NoServiceToExecute"), Logger, Refused(command)));

    /// <inheritdoc/>
    [ReturnsResultCodes(61015)]
    public Task<Result> Execute(IGenericCommand command, CancellationToken cancellationToken = default)
        => Task.FromResult<Result>(Failure.From(ServiceTypeResultCodes.ByName("NoServiceToExecute"), Logger, Refused(command)));

    /// <summary>The failure of a policy whose host registered no service it acts through (<c>PolicyServiceMissing</c>, logged at Error).</summary>
    /// <param name="firing">The rule that fired.</param>
    /// <param name="service">The service the policy needed.</param>
    /// <returns>The failure.</returns>
    [ReturnsResultCodes(60014)]
    protected Result ServiceMissing(PolicyFiring<IEvaluationSubject> firing, string service)
        => Failure.From(
            OperationsResultCodes.ByName("PolicyServiceMissing"),
            Logger,
            ResultDetails.Create().With("Service", service).With("PolicyType", Configuration.Implementation).With("Policy", Configuration.Name).With("Evaluation", firing.EvaluationName));

    /// <summary>The failure of a policy that acts on a run, handed a subject that carries none (<c>EvaluationRunMissing</c>).</summary>
    /// <param name="firing">The rule that fired.</param>
    /// <returns>The failure.</returns>
    [ReturnsResultCodes(20003)]
    protected Result RunMissing(PolicyFiring<IEvaluationSubject> firing)
        => Failure.From(
            OperationsResultCodes.ByName("EvaluationRunMissing"),
            Logger,
            ResultDetails.Create().With("PolicyType", Configuration.Implementation).With("Policy", Configuration.Name).With("Evaluation", firing.EvaluationName));

    /// <summary>The title an alert or notification of the firing carries.</summary>
    /// <param name="firing">The rule that fired.</param>
    /// <returns>"evaluation fired on kind 'name'".</returns>
    protected static string Title(PolicyFiring<IEvaluationSubject> firing)
        => $"{firing.EvaluationName} fired on {firing.Subject.Kind.Name} '{firing.Subject.Name}'";

    private ResultDetails Refused(IGenericCommand? command)
        => ResultDetails.Create("CommandType", command is null ? nameof(IGenericCommand) : command.GetType().Name).With("ServiceTypeName", Configuration.Implementation);
}
