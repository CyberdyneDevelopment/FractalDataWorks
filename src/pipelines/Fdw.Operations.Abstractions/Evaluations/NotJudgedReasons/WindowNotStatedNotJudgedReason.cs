using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>The evaluation needs a window and states none.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(NotJudgedReasons), "WindowNotStated")]
public sealed class WindowNotStatedNotJudgedReason : NotJudgedReasonBase
{
    /// <summary>Initializes a new instance of the <see cref="WindowNotStatedNotJudgedReason"/> class.</summary>
    public WindowNotStatedNotJudgedReason()
        : base("WindowNotStated", "The evaluation needs a window and states none.")
    {
    }
}
