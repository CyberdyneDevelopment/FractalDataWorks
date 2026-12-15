using Fdw.Configuration;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>
/// The configuration of an evaluation of one type (FDW-9499): the domain row's Id, Name and type, what every evaluation states, and what its type carries in its own table.
/// Its rules hang from the domain row and are carried by the operations package's implementation contract.
/// </summary>
public interface IEvaluationConfiguration : IImplementationConfiguration
{
    /// <summary>Gets or sets what the evaluation is for; kept in the descriptions table.</summary>
    string? Description { get; set; }

    /// <summary>Gets or sets whether the evaluation is judged. A disabled evaluation is kept and not judged.</summary>
    bool IsEnabled { get; set; }

    /// <summary>
    /// Gets or sets whether a rule fires only when its criteria start to hold, and again only after they stopped holding; false fires on every judgment that matches. Stated
    /// for every evaluation.
    /// </summary>
    bool FiresOnEntry { get; set; }
}
