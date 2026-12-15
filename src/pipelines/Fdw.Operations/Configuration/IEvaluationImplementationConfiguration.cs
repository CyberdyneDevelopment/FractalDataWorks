using System.Collections.Generic;
using Fdw.Operations.Abstractions.Evaluations;

namespace Fdw.Operations.Configuration;

/// <summary>
/// The contract every Evaluation implementation carries (FDW-3936): what every evaluation states (FDW-9499), and its rules, which hang from the domain row. What a type
/// measures with is a member of its own configuration class, a column of its own table.
/// </summary>
public interface IEvaluationImplementationConfiguration : IEvaluationConfiguration
{
    /// <summary>Gets or sets the rules, judged in the order of their Ordinal.</summary>
    IList<EvaluationRuleConfiguration> Rules { get; set; }
}
