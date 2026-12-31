using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Results;
using Fdw.ServiceTypes;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Abstractions.Policies;

/// <summary>A type of policy (FDW-9493): an option of the PolicyTypes collection.</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IPolicyType : IServiceType
{
    /// <summary>Gets the name the console shows for the type, as its option declares it.</summary>
    string DisplayName { get; }

    /// <summary>Gets what a policy of the type does, as its option declares it.</summary>
    string Description { get; }

    /// <summary>Gets the subjects a policy of the type can act on.</summary>
    IReadOnlyList<IEvaluationSubjectType> ActsOn { get; }

    /// <summary>Gets when a policy of the type acts.</summary>
    IPolicyMoment ActsAt { get; }

    /// <summary>Gets the members of the type's configuration beyond the domain row's, as the console builds its form from them.</summary>
    IReadOnlyList<PolicyConfigurationField> ConfigurationFields { get; }

    /// <summary>Makes an empty configuration of the type, for a request to be read into.</summary>
    /// <returns>A new configuration with nothing stated.</returns>
    IPolicyImplementationConfiguration NewConfiguration();

    /// <summary>Says whether a policy of the type can act on what an evaluation attached at the kind judges.</summary>
    /// <param name="kind">The kind of thing the evaluation is attached to.</param>
    /// <returns>True when any subject the type acts on attaches at the kind.</returns>
    bool CanActOn(IEvaluationSubjectKind kind);

    /// <summary>
    /// Checks a configuration of this type beyond its validator, against what the host knows (FDW-9493): an Alert policy's recipients against the outbound address and
    /// recipient domain policies, a Notify policy's notification rules against the rules that exist. A type with nothing to check answers success.
    /// </summary>
    /// <param name="configuration">The configuration to check.</param>
    /// <param name="services">The caller's services, in its scope.</param>
    /// <param name="logger">The logger a refusal writes its line to.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success, or the refusal.</returns>
    Task<Result> Check(IPolicyImplementationConfiguration configuration, IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default);
}
