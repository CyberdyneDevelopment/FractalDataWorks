using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Fdw.ServiceTypes;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>A type of evaluation (FDW-9499): an option of the EvaluationTypes collection, a service type with its own configuration, table and factory.</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IEvaluationType : IServiceType
{
    /// <summary>Gets the name the console shows for the type, as its option declares it.</summary>
    string DisplayName { get; }

    /// <summary>Gets what an evaluation of the type watches, as its option declares it.</summary>
    string Description { get; }

    /// <summary>Gets the subjects an evaluation of the type can judge.</summary>
    IReadOnlyList<IEvaluationSubjectType> Judges { get; }

    /// <summary>Gets the values its evaluator measures: the fields a rule's criteria may name.</summary>
    IReadOnlyList<EvaluationField> Fields { get; }

    /// <summary>Gets the members of the type's configuration beyond the domain row's and what every evaluation states, as the console builds its form from them.</summary>
    IReadOnlyList<EvaluationConfigurationField> ConfigurationFields { get; }

    /// <summary>Makes an empty configuration of the type, for a request to be read into.</summary>
    /// <returns>The configuration, with nothing set.</returns>
    IEvaluationConfiguration NewConfiguration();

    /// <summary>
    /// Reads the type's own members of a configuration from the object a request states (FDW-9546): each one <see cref="ConfigurationFields"/> declares, by its name without
    /// regard to case. A member the type does not take, a required one left out, or a value that is not of the member's kind is refused with
    /// <c>EvaluationConfigurationInvalid</c>; one left out that is not required keeps the new configuration's own value.
    /// </summary>
    /// <param name="evaluation">The evaluation's name, for the refusal.</param>
    /// <param name="configuration">The configuration object of the request; none when the request states none.</param>
    /// <param name="logger">The logger a refusal is logged through.</param>
    /// <returns>A new configuration of the type with its own members read, the domain row's members not set; or the refusal of the first member that cannot be read.</returns>
    Result<IEvaluationConfiguration> ReadConfiguration(string evaluation, JsonElement configuration, ILogger logger);

    /// <summary>Writes the type's own members of a configuration as a request states them (FDW-9546), so a read answers what a create takes.</summary>
    /// <param name="configuration">The configuration, of this type.</param>
    /// <param name="logger">The logger a refusal is logged through.</param>
    /// <returns>The members by their camel-case names; or a refusal when the configuration is not of this type.</returns>
    Result<JsonObject> WriteConfiguration(IEvaluationConfiguration configuration, ILogger logger);

    /// <summary>Says whether an evaluation of the type judges the subject.</summary>
    /// <param name="subject">The subject, an option of <see cref="EvaluationSubjects"/>.</param>
    /// <returns>Whether the type judges it.</returns>
    bool JudgesSubject(IEvaluationSubjectType subject);

    /// <summary>Says whether an evaluation of the type can be attached at the kind: whether it judges a subject reported there.</summary>
    /// <param name="kind">The kind it would be attached at.</param>
    /// <returns>Whether it can be attached there.</returns>
    bool CanAttachAt(IEvaluationSubjectKind kind);

    /// <summary>
    /// Checks a configuration of this type beyond its validator, against what the host knows: a window an ExecutionMonitor refers to exists and is a DateWindow, a measured
    /// fact is one a judged subject reports. A type with nothing to check answers success.
    /// </summary>
    /// <param name="configuration">The configuration, of this type.</param>
    /// <param name="services">The services of the request.</param>
    /// <param name="logger">The logger a refusal is logged through.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Success, or the refusal of the first member that does not hold.</returns>
    Task<Result> Check(IEvaluationConfiguration configuration, IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks that an evaluation of this type can be attached at a kind of subject (FDW-9501), past <see cref="CanAttachAt"/>: what the type's own configuration needs of the
    /// subjects judged there, such as a fact they report.
    /// </summary>
    /// <param name="configuration">The configuration, of this type.</param>
    /// <param name="kind">The kind of subject it is attached at, one <see cref="CanAttachAt"/> accepts.</param>
    /// <param name="logger">The logger a refusal is logged through.</param>
    /// <returns>Success, or the refusal.</returns>
    Result CheckAttach(IEvaluationConfiguration configuration, IEvaluationSubjectKind kind, ILogger logger);
}
