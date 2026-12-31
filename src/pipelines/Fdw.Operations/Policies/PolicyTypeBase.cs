using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Fields;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.ServiceTypes;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Policies;

/// <summary>
/// The base of every policy type (FDW-9493; it replaces <c>ResultPolicyBase</c>), the base type of <see cref="PolicyTypes"/>. A type's rows are in the platform store, in the path
/// <c>workflow</c>, in its own table <c>&lt;Name&gt;PolicyConfiguration</c>. Its options derive from <see cref="PolicyTypeOptionBase{TPolicy, TFactory, TConfiguration}"/>, which registers them.
/// </summary>
/// <remarks>
/// Why the constructor only keeps what it is given: the collection's generated NotFound sentinel calls it with default arguments, so it reads none of them here.
/// </remarks>
/// <typeparam name="TPolicy">The policy the type builds.</typeparam>
/// <typeparam name="TFactory">The type's factory.</typeparam>
/// <typeparam name="TConfiguration">The type's configuration.</typeparam>
public abstract class PolicyTypeBase<TPolicy, TFactory, TConfiguration>
    : ServiceTypeBase<TPolicy, TFactory, TConfiguration>, IPolicyType
    where TPolicy : IPolicy<IEvaluationSubject>
    where TFactory : IPolicyFactory<TPolicy, TConfiguration>
    where TConfiguration : class, IPolicyImplementationConfiguration
{
    private readonly IReadOnlyList<string> _actsOn;
    private readonly string _actsAt;

    /// <summary>Initializes a new instance of the <see cref="PolicyTypeBase{TPolicy, TFactory, TConfiguration}"/> class.</summary>
    /// <param name="name">The type's name, the <c>Implementation</c> of its domain rows.</param>
    /// <param name="displayName">The name the console shows.</param>
    /// <param name="description">What a policy of the type does.</param>
    /// <param name="actsOn">The names of the <c>EvaluationSubjects</c> options a policy of the type can act on.</param>
    /// <param name="actsAt">The name of the <c>PolicyMoments</c> option: when a policy of the type acts.</param>
    /// <param name="configurationFields">The members of the type's configuration beyond its name and description, for the types route and the console.</param>
    protected PolicyTypeBase(
        string name,
        string displayName,
        string description,
        IReadOnlyList<string> actsOn,
        string actsAt,
        IReadOnlyList<PolicyConfigurationField> configurationFields)
        : base(
            name,
            $"Policies:{name}",
            displayName,
            description,
            "Policies",
            defaultDataStoreName: () => PlatformConnection.Name,
            defaultPathName: "workflow",
            defaultContainerName: $"{name}PolicyConfiguration")
    {
        _actsOn = actsOn;
        _actsAt = actsAt;
        foreach (var field in configurationFields)
        {
            ConfigurationFieldChecks.Require(name, field.Name, field.Kind, field.Fields, field.Reference);
        }

        ConfigurationFields = configurationFields;
    }

    /// <inheritdoc/>
    public IReadOnlyList<IEvaluationSubjectType> ActsOn => [.. _actsOn.Select(EvaluationSubjects.ByName)];

    /// <inheritdoc/>
    public IPolicyMoment ActsAt => PolicyMoments.ByName(_actsAt);

    /// <inheritdoc/>
    public IReadOnlyList<PolicyConfigurationField> ConfigurationFields { get; }

    /// <inheritdoc/>
    public abstract IPolicyImplementationConfiguration NewConfiguration();

    /// <inheritdoc/>
    public bool CanActOn(IEvaluationSubjectKind kind)
        => ActsOn.Any(subject => subject.AttachesAt.Any(attached => string.Equals(attached.Name, kind.Name, StringComparison.Ordinal)));

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Task<Result> Check(IPolicyImplementationConfiguration configuration, IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)
        => Task.FromResult(Result.Succeeded());
}
