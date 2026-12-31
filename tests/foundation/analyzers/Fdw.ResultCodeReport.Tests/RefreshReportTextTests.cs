using System;
using System.Collections.Generic;
using Fdw.CodeFixes;
using Xunit;

namespace Fdw.ResultCodeReport.Tests;

/// <summary>The text of a refresh run says how many lines were rewritten and how many were left for a person, and for each one left, why (FDW-6097).</summary>
public sealed class RefreshReportTextTests
{
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Report")]
    public void TheSummaryCountsRewrittenLeftAndUnchangedMembersAndBothFdw065Counts()
    {
        var text = RefreshReportText.Text(Report(
            Member("Ns.A.One()", ResultCodeRefreshOutcome.Rewritten, "41000", "71000", null),
            Member("Ns.A.Two()", ResultCodeRefreshOutcome.Rewritten, "41000", "71000", null),
            Member("Ns.A.Three()", ResultCodeRefreshOutcome.Unchanged, "22001", "22001", null),
            Member("Ns.Service.Run()", ResultCodeRefreshOutcome.LeftForAPerson, "41000", "22001;71000", "the recomputed list gains 22001, which the written list does not hold")));

        Assert.Contains("members: 2 rewritten, 1 left for a person, 1 unchanged", text, StringComparison.Ordinal);
        Assert.Contains("FDW065: before 2, after 1", text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Report")]
    public void AMemberLeftForAPersonIsListedWithItsWrittenListItsRecomputedListAndWhyTheyDiffer()
    {
        var text = RefreshReportText.Text(Report(
            Member("Ns.Service.Run()", ResultCodeRefreshOutcome.LeftForAPerson, "41000", "22001;71000", "the recomputed list gains 22001, which the written list does not hold")));

        Assert.Contains("LEFT FOR A PERSON Ns.Service.Run()", text, StringComparison.Ordinal);
        Assert.Contains("written    41000", text, StringComparison.Ordinal);
        Assert.Contains("recomputed 22001;71000", text, StringComparison.Ordinal);
        Assert.Contains("why        the recomputed list gains 22001", text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Report")]
    public void ARewrittenMemberIsNotListedAsLeftForAPerson()
    {
        var text = RefreshReportText.Text(Report(Member("Ns.A.One()", ResultCodeRefreshOutcome.Rewritten, "41000", "71000", null)));

        Assert.DoesNotContain("LEFT FOR A PERSON", text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Report")]
    public void EachRowIsOneLineWithItsStateAndItsCounts()
    {
        var rows = new[]
        {
            Row("OrderLog.Moved", 41000, 71000, RefreshRowState.Moved, 1, 0, 0),
            Row("OrderLog.Stayed", 41000, 51000, RefreshRowState.NotMovedYet, 0, 0, 0),
            Row("OrderLog.Absent", 42000, 52000, RefreshRowState.NotFound, 0, 0, 0),
            Row("OrderLog.Twice", 61000, 91000, RefreshRowState.Ambiguous, 0, 0, 0, "OrderLog.Twice(ILogger)", "OrderLog.Twice(ILogger, string)"),
            Row("OrderLog.Other", 22000, 23000, RefreshRowState.OtherNumber, 0, 0, 0),
        };

        var text = RefreshReportText.Text(Report([], rows));

        Assert.Contains("row OrderLog.Moved 41000 -> 71000: moved in source; 1 rewritten, 0 left for a person, 0 unchanged", text, StringComparison.Ordinal);
        Assert.Contains("row OrderLog.Stayed 41000 -> 51000: not moved in source yet (it still carries the old number)", text, StringComparison.Ordinal);
        Assert.Contains("row OrderLog.Absent 42000 -> 52000: not found in the source", text, StringComparison.Ordinal);
        Assert.Contains("row OrderLog.Twice 61000 -> 91000: ambiguous, 2 members match: OrderLog.Twice(ILogger), OrderLog.Twice(ILogger, string)", text, StringComparison.Ordinal);
        Assert.Contains("row OrderLog.Other 22000 -> 23000: carries another number", text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Report")]
    public void ARefusalIsOnTheLastLineAndSaysNothingWasWritten()
    {
        var text = RefreshReportText.Text(Report([], [], "the second pass over the changed solution changes 1 more file(s), so nothing is written."));

        Assert.Contains("REFUSED: the second pass over the changed solution changes 1 more file(s)", text, StringComparison.Ordinal);
        Assert.Contains("written: no", text, StringComparison.Ordinal);
    }

    private static readonly int[] MovedNumbers = [41000];

    private static RefreshReport Report(params ResultCodeRefreshMember[] members) => Report(members, []);

    private static RefreshReport Report(IReadOnlyList<ResultCodeRefreshMember> members, IReadOnlyList<RefreshRowReport> rows, string? refusal = null) => new()
    {
        Target = "t.slnx",
        Include = ["public/src/"],
        Moves = "moves.json",
        ProjectsAnalysed = 1,
        DocumentsAnalysed = 1,
        Rewritten = Count(members, ResultCodeRefreshOutcome.Rewritten),
        LeftForAPerson = Count(members, ResultCodeRefreshOutcome.LeftForAPerson),
        Unchanged = Count(members, ResultCodeRefreshOutcome.Unchanged),
        Rows = rows,
        Members = members,
        Fdw065Before = new Dictionary<string, int> { ["orders"] = 2 },
        Fdw065After = new Dictionary<string, int> { ["orders"] = 1 },
        ChangedFiles = [],
        Written = refusal is null,
        Refusal = refusal,
    };

    private static int Count(IReadOnlyList<ResultCodeRefreshMember> members, ResultCodeRefreshOutcome outcome)
    {
        var count = 0;
        foreach (var member in members)
        {
            if (member.Outcome == outcome)
            {
                count++;
            }
        }

        return count;
    }

    private static ResultCodeRefreshMember Member(string name, ResultCodeRefreshOutcome outcome, string written, string recomputed, string? reason) =>
        new(name, "App", "/work/public/src/orders/Service.cs", 12, written, recomputed, outcome, reason, outcome == ResultCodeRefreshOutcome.Rewritten ? recomputed : null, MovedNumbers);

    private static RefreshRowReport Row(string describe, int old, int @new, RefreshRowState state, int rewritten, int left, int unchanged, params string[] candidates) =>
        new(describe, old, @new, state, candidates, rewritten, left, unchanged);
}
