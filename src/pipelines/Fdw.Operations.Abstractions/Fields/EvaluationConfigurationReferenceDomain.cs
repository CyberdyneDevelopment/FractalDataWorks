using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Fields;

/// <summary>An evaluation, by its Id.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationReferenceDomains), "Evaluation")]
public sealed class EvaluationConfigurationReferenceDomain : ConfigurationReferenceDomainBase
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationConfigurationReferenceDomain"/> class.</summary>
    public EvaluationConfigurationReferenceDomain()
        : base("Evaluation", "An evaluation, by its Id.", "/evaluations")
    {
    }
}
