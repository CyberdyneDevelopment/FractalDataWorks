using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Configuration;
using Fdw.Validation.Configuration;

namespace Fdw.Operations.Evaluations;

/// <summary>States that <see cref="IEvaluationImplementationConfiguration"/> has no validator, and why (FDW-3541).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationValidators), "IEvaluationImplementationConfiguration")]
public sealed class EvaluationImplementationConfigurationNoValidation : UnvalidatedConfiguration<IEvaluationImplementationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationImplementationConfigurationNoValidation"/> class.</summary>
    public EvaluationImplementationConfigurationNoValidation()
        : base("IEvaluationImplementationConfiguration", "An evaluation's configuration is checked by its evaluation type on every create and change: EvaluationTypeBase reads each member against the type's ConfigurationFields (a required member stated, a choice one of its collection's options, a member the type does not take refused), then the type's own Check refuses members that do not fit together, each with its result code. A validator here would be a second copy of those rules.")
    {
    }
}
