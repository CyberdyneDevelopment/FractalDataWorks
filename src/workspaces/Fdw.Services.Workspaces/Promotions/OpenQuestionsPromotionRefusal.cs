using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.DependencyInjection;

namespace Fdw.Services.Workspaces.Promotions;

/// <summary>
/// Refuses a promotion while a question about an item in it is not answered: <c>PromotionOpenQuestions</c> (FDW-8984).
/// </summary>
/// <remarks>
/// Judged over the whole set: one refusal lists every open question about any item, so a person answers them all before trying again. A question about a thing
/// that is not in the set does not count. Whether it is judged at all is <see cref="PromotionSettings.RequiresQuestionsAnswered"/>, configuration that is declared
/// on; with it off the refusal finds nothing. What an open question is comes from <see cref="IWorkspaceOpenQuestions"/>, the one definition the readiness report counts by.
/// </remarks>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(PromotionRefusals), "OpenQuestions")]
public sealed class OpenQuestionsPromotionRefusal : PromotionRefusalBase
{
    /// <summary>Initializes a new instance of the <see cref="OpenQuestionsPromotionRefusal"/> class.</summary>
    public OpenQuestionsPromotionRefusal()
        : base("OpenQuestions", 70)
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<IReadOnlyList<Result>>> Judge(PromotionJudgement judgement, CancellationToken cancellationToken = default)
    {
        if (!judgement.Services.GetRequiredService<PromotionSettings>().RequiresQuestionsAnswered)
            return PromotionRefusalResults.Found([]);

        var raised = await judgement.Services.GetRequiredService<IWorkspaceOpenQuestions>().RaisedIn(judgement.Source.Id, cancellationToken).ConfigureAwait(false);
        if (!raised.HasSucceeded(out var raisedValue) || raisedValue is null) return raised.PassUp<IReadOnlyList<Result>>();

        var open = raisedValue

            .Where(question => judgement.Items.Any(item =>
                item.Id == question.SubjectId && string.Equals(item.Kind.Name, question.SubjectKind, StringComparison.Ordinal)))
            .ToList();

        return open.Count == 0
            ? PromotionRefusalResults.Found([])
            : PromotionRefusalResults.Found([Failure.From(
                WorkspacesResultCodes.ByName("PromotionOpenQuestions"), judgement.Logger,
                ResultDetails.Create(
                    "workspace", judgement.Source.Name,
                    "count", open.Count.ToString(CultureInfo.InvariantCulture),
                    "questions", string.Join("; ", open.Select(question => $"note {question.NoteId:D} ({question.SubjectKind} {question.SubjectId:D})"))))]);
    }
}
