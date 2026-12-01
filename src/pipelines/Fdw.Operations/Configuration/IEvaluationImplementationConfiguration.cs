using System.Collections.Generic;
using Fdw.Configuration;

namespace Fdw.Operations.Configuration;

/// <summary>The contract every Evaluation implementation carries (FDW-3936).</summary>
public interface IEvaluationImplementationConfiguration : IImplementationConfiguration
{
    /// <summary>Gets or sets what the evaluation is for.</summary>
    string? Description { get; set; }

    /// <summary>Gets or sets whether the evaluation is judged. A disabled evaluation is kept and not judged.</summary>
    bool IsEnabled { get; set; }

    /// <summary>Gets or sets whether a rule fires its consequence only when its criteria start to hold, and again only after they stopped holding; false fires on every report that matches. Stated for every evaluation.</summary>
    bool FiresOnEntry { get; set; }

    /// <summary>Gets or sets the kind of subject the evaluation judges; it must equal the SubjectKind of the evaluation type the Implementation names.</summary>
    string SubjectKind { get; set; }

    /// <summary>Gets or sets the parameters of the evaluation: how its type's measure is taken.</summary>
    IList<EvaluationParameterConfiguration> Parameters { get; set; }

    /// <summary>Gets or sets the rules, judged in the order of their Ordinal.</summary>
    IList<EvaluationRuleConfiguration> Rules { get; set; }
}
