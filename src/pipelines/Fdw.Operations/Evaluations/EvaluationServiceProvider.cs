using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Configuration;
using Fdw.Services;
using Fdw.Services.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Operations.Evaluations;

/// <summary>The evaluation domain's service provider (FDW-9499), shaped like the policy domain's.</summary>
public sealed class EvaluationServiceProvider
    : DomainServiceProviderBase<
        IEvaluatorService,
        IEvaluationImplementationConfiguration,
        IEvaluatorFactory<IEvaluatorService, IEvaluationImplementationConfiguration>,
        IEvaluationConfigurationProvider>,
      IEvaluationServiceProvider
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationServiceProvider"/> class.</summary>
    /// <param name="logger">The logger.</param>
    public EvaluationServiceProvider(ILogger<EvaluationServiceProvider> logger)
        : base(logger ?? NullLogger<EvaluationServiceProvider>.Instance)
    {
    }

    /// <inheritdoc/>
    protected override ConfigurationReadOptions ReadOptions => ConfigurationReadOptions.WithoutFilledMembers;
}
