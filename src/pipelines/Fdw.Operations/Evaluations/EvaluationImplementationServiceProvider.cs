using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Configuration;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Configuration;
using Fdw.Results;
using Fdw.Services;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Evaluations;

/// <summary>Builds the evaluators of one type for the evaluation domain's service provider (FDW-9499), through the type's factory.</summary>
/// <typeparam name="TEvaluator">The evaluator the type builds.</typeparam>
/// <typeparam name="TFactory">The type's factory.</typeparam>
/// <typeparam name="TConfiguration">The type's configuration.</typeparam>
public sealed class EvaluationImplementationServiceProvider<TEvaluator, TFactory, TConfiguration>
    : ImplementationServiceProviderBase<IEvaluatorService, IEvaluationImplementationConfiguration>
    where TEvaluator : IEvaluatorService
    where TFactory : IEvaluatorFactory<TEvaluator, TConfiguration>
    where TConfiguration : IEvaluationImplementationConfiguration
{
    private readonly TFactory _factory;

    /// <summary>Initializes a new instance of the <see cref="EvaluationImplementationServiceProvider{TEvaluator, TFactory, TConfiguration}"/> class.</summary>
    /// <param name="factory">The type's factory.</param>
    /// <param name="logger">The logger.</param>
    public EvaluationImplementationServiceProvider(TFactory factory, ILogger<EvaluationImplementationServiceProvider<TEvaluator, TFactory, TConfiguration>> logger)
        : base(logger)
    {
        _factory = factory;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override Task<Result<IEvaluatorService>> Create(IEvaluationImplementationConfiguration configuration, CancellationToken cancellationToken = default)
    {
        // Through the erased overload: the type's own Create takes its configuration class, and the domain hands the contract; a configuration of another type is refused there.
        var created = ((IServiceFactory<TEvaluator>)_factory).Create((IGenericConfiguration)configuration);
        if (created.IsNone)
            return Task.FromResult(Result<IEvaluatorService>.NoValue());

        return Task.FromResult(created.HasSucceeded(out var createdValue) && createdValue is not null
            ? Result<IEvaluatorService>.Succeeded(createdValue)
            : created.PassUp<IEvaluatorService>());
    }
}
