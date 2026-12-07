using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Services.Workspaces.Results;

/// <summary>A promotion was refused because an item in it has a question about it that nobody has answered (FDW-8984).</summary>
/// <remarks>
/// Whether a promotion is refused for this is the workspace service type's setting <c>PromotionRequiresQuestionsAnswered</c>, declared on, which a host
/// changes with <c>ServiceTypeDefaults.Override</c> or states under <c>Workspaces:Default</c>. The refusal covers the whole set, and each open question is
/// listed in the result's details, so a person answers them all before trying again. HTTP 409: the request is well formed, and the state of the items (a question about one is unanswered) is what stands in its way, like the other promotion refusals (41000 to 41004).
/// </remarks>
[TypeOption(typeof(WorkspacesResultCodes), "PromotionOpenQuestions", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class PromotionOpenQuestionsCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="PromotionOpenQuestionsCode"/> class.</summary>
    public PromotionOpenQuestionsCode()
        : base(41003, "PromotionOpenQuestions",
            ResultSeverities.ByName("Error"),
            "Promotion from workspace '{workspace}' refused: {count} question(s) about the items are not answered: {questions}",
            isRetryable: false)
    {
    }
}
