using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Fdw.CodeFixes;

namespace Fdw.ResultCodeReport;

/// <summary>The text of a <see cref="RefreshReport"/> (FDW-6097).</summary>
public static class RefreshReportText
{
    /// <summary>The rule a member is held against; in the help of the mode and at the head of the report.</summary>
    public const string Rule =
        "A line is rewritten only when the member's list, worked out again from the source where each message already carries its new number, passes three tests: " +
        "(1) every number it lost is the old number of a row the written list names; " +
        "(2) every number it gained is a new number of a row whose old number the written list names; " +
        "(3) every old number of a row the written list names is still accounted for, by itself (a message that did not move carries it) or by a new number of it. " +
        "Anything else is left for a person with its written list, its recomputed list and why they differ. A band range is never rewritten.";

    /// <summary>The report as text.</summary>
    /// <param name="report">The report.</param>
    /// <returns>The text.</returns>
    public static string Text(RefreshReport report)
    {
        var text = new StringBuilder();
        text.AppendLine("Result-code refresh: " + report.Target);
        text.AppendLine("moves " + report.Moves + "; " + Number(report.DocumentsAnalysed) + " documents in " + Number(report.ProjectsAnalysed) + " projects; " +
                        Number(report.ChangedFiles.Count) + " files change; written: " + (report.Written ? "yes" : "no"));
        text.AppendLine(Rule);
        text.AppendLine();
        text.AppendLine("members: " + Number(report.Rewritten) + " rewritten, " + Number(report.LeftForAPerson) + " left for a person, " + Number(report.Unchanged) + " unchanged");
        text.AppendLine("FDW065: before " + Number(report.Fdw065Before.Values.Sum()) + ", after " + Number(report.Fdw065After.Values.Sum()));
        Domains(text, report);
        foreach (var row in report.Rows)
        {
            text.AppendLine(Row(row));
        }

        foreach (var member in report.Members.Where(member => member.Outcome == ResultCodeRefreshOutcome.LeftForAPerson))
        {
            Left(text, member);
        }

        if (report.Refusal is { } stopped)
        {
            text.AppendLine();
            text.AppendLine("REFUSED: " + stopped);
        }

        return text.ToString();
    }

    private static void Domains(StringBuilder text, RefreshReport report)
    {
        foreach (var domain in report.Fdw065Before.Keys.Concat(report.Fdw065After.Keys).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            text.AppendLine("  " + domain + ": before " + Number(report.Fdw065Before.GetValueOrDefault(domain)) + ", after " + Number(report.Fdw065After.GetValueOrDefault(domain)));
        }
    }

    private static string Row(RefreshRowReport row) =>
        "row " + row.Describe + " " + Number(row.Old) + " -> " + Number(row.New) + ": " + State(row) + "; " +
        Number(row.Rewritten) + " rewritten, " + Number(row.LeftForAPerson) + " left for a person, " + Number(row.Unchanged) + " unchanged";

    // Why a lookup and not a switch: a state the table does not hold is a KeyNotFoundException, never a silent default, and the report says it in words.
    private static readonly Dictionary<RefreshRowState, string> Said = new()
    {
        [RefreshRowState.Moved] = "moved in source",
        [RefreshRowState.NotMovedYet] = "not moved in source yet (it still carries the old number)",
        [RefreshRowState.NotFound] = "not found in the source",
        [RefreshRowState.OtherNumber] = "carries another number",
    };

    private static string State(RefreshRowReport row) =>
        row.State == RefreshRowState.Ambiguous
            ? "ambiguous, " + Number(row.Candidates.Count) + " members match: " + string.Join(", ", row.Candidates)
            : Said[row.State];

    private static void Left(StringBuilder text, ResultCodeRefreshMember member)
    {
        text.AppendLine();
        text.AppendLine("LEFT FOR A PERSON " + member.Name + " " + member.FilePath + ":" + Number(member.Line));
        text.AppendLine("  written    " + member.Written);
        text.AppendLine("  recomputed " + (member.Recomputed is { } recomputed ? recomputed : "(cannot be worked out)"));
        text.AppendLine("  why        " + member.Reason);
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
}
