using Fdw.Collections;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>Base class for the options of <see cref="NotJudgedReasons"/> (FDW-9499), using the CRTP pattern.</summary>
public abstract class NotJudgedReasonBase : TypeOptionBase<NotJudgedReasonBase>, INotJudgedReason
{
    /// <summary>Initializes a new instance of the <see cref="NotJudgedReasonBase"/> class.</summary>
    /// <param name="name">The option name.</param>
    /// <param name="description">Why the subject was not judged, as the console shows it.</param>
    protected NotJudgedReasonBase(string name, string description)
        : base(name, name, description, "NotJudgedReasons")
    {
    }
}
