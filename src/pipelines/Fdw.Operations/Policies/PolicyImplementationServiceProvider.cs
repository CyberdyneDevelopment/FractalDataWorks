using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Configuration;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Fdw.Services;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Policies;

/// <summary>Builds the policies of one type for the policy domain's service provider (FDW-9493), through the type's factory.</summary>
/// <typeparam name="TPolicy">The policy the type's factory builds.</typeparam>
/// <typeparam name="TFactory">The type's factory.</typeparam>
/// <typeparam name="TConfiguration">The configuration of the policy type.</typeparam>
public sealed class PolicyImplementationServiceProvider<TPolicy, TFactory, TConfiguration>
    : ImplementationServiceProviderBase<IPolicy<IEvaluationSubject>, IPolicyImplementationConfiguration>
    where TPolicy : IPolicy<IEvaluationSubject>
    where TFactory : IPolicyFactory<TPolicy, TConfiguration>
    where TConfiguration : IPolicyImplementationConfiguration
{
    private readonly TFactory _factory;

    /// <summary>Initializes a new instance of the <see cref="PolicyImplementationServiceProvider{TPolicy, TFactory, TConfiguration}"/> class.</summary>
    /// <param name="factory">The type's factory.</param>
    /// <param name="logger">The logger a configuration of another type is refused to.</param>
    public PolicyImplementationServiceProvider(TFactory factory, ILogger<PolicyImplementationServiceProvider<TPolicy, TFactory, TConfiguration>> logger)
        : base(logger)
    {
        _factory = factory;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override Task<Result<IPolicy<IEvaluationSubject>>> Create(IPolicyImplementationConfiguration configuration, CancellationToken cancellationToken = default)
    {
        // Through the erased overload: the type's own Create takes its configuration class, and the domain hands the contract; a configuration of another type is refused there.
        var created = ((IServiceFactory<TPolicy>)_factory).Create((IGenericConfiguration)configuration);
        return Task.FromResult(created.HasSucceeded(out var createdValue) && createdValue is not null
            ? Result<IPolicy<IEvaluationSubject>>.Succeeded(createdValue)
            : created.PassUp<IPolicy<IEvaluationSubject>>());
    }
}
