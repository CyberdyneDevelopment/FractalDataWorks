using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Configuration;
using Fdw.Results;
using Fdw.ServiceTypes.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Evaluations;

/// <summary>
/// The base of every evaluator (FDW-9499): an evaluator measures through <see cref="Measure"/>, never through a command, so <see cref="Execute"/> refuses with
/// <c>NoServiceToExecute</c>.
/// </summary>
/// <typeparam name="TSubject">The subjects it judges.</typeparam>
/// <typeparam name="TConfiguration">The type's configuration.</typeparam>
public abstract class EvaluatorBase<TSubject, TConfiguration> : IEvaluator<TSubject>
    where TSubject : IEvaluationSubject
    where TConfiguration : IEvaluationImplementationConfiguration
{
    /// <summary>Initializes a new instance of the <see cref="EvaluatorBase{TSubject, TConfiguration}"/> class.</summary>
    /// <param name="configuration">The evaluation's configuration.</param>
    /// <param name="logger">The logger a measurement writes to.</param>
    protected EvaluatorBase(TConfiguration configuration, ILogger<EvaluatorBase<TSubject, TConfiguration>> logger)
    {
        Configuration = configuration;
        Logger = logger;
    }

    /// <summary>Gets the evaluation's configuration.</summary>
    protected TConfiguration Configuration { get; }

    /// <summary>Gets the logger a measurement writes to.</summary>
    protected ILogger<EvaluatorBase<TSubject, TConfiguration>> Logger { get; }

    /// <inheritdoc/>
    public string Id => Configuration.Id.ToString("D");

    /// <inheritdoc/>
    public string ServiceType => Configuration.Implementation;

    /// <inheritdoc/>
    public bool IsAvailable => true;

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public abstract Task<Result<Measurement>> Measure(TSubject subject, CancellationToken cancellationToken = default);

    /// <inheritdoc/>
    [ReturnsResultCodes(61015)]
    public Task<Result<T>> Execute<T>(IGenericCommand command, CancellationToken cancellationToken = default)
        => Task.FromResult<Result<T>>(Failure.From(ServiceTypeResultCodes.ByName("NoServiceToExecute"), Logger, Refused(command)));

    /// <inheritdoc/>
    [ReturnsResultCodes(61015)]
    public Task<Result> Execute(IGenericCommand command, CancellationToken cancellationToken = default)
        => Task.FromResult((Result)Failure.From(ServiceTypeResultCodes.ByName("NoServiceToExecute"), Logger, Refused(command)));

    private ResultDetails Refused(IGenericCommand command)
        => ResultDetails.Create("CommandType", command.GetType().Name).With("ServiceTypeName", Configuration.Implementation);
}
