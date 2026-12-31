using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Fdw.CodeFixes;

namespace Fdw.ResultCodeReport;

/// <summary>The text of a <see cref="FixReport"/> (FDW-5794).</summary>
public static class FixReportText
{
    /// <summary>The report as text.</summary>
    /// <param name="report">The report.</param>
    /// <returns>The text.</returns>
    public static string Text(FixReport report)
    {
        var text = new StringBuilder();
        text.AppendLine("Result-code fix: " + report.Target);
        if (report.Refusal is { } stopped)
        {
            text.AppendLine("STOPPED, nothing written: " + stopped);
        }

        text.AppendLine("rules " + string.Join(", ", report.Rules) + "; contract members " + report.ContractMembers + "; " + report.DocumentsAnalysed + " documents in " + report.ProjectsAnalysed + " projects; " + report.ChangedFiles.Count + " files change, " + (report.Written ? "written" : "NOT written"));
        Counts(text, report);
        text.AppendLine();
        text.AppendLine("Diagnostics other than FDW066 after the fix (last pass): " + report.Residual.Count.ToString(CultureInfo.InvariantCulture));
        foreach (var line in report.Residual)
        {
            text.AppendLine("  " + line);
        }

        Section(text, "Lists written, methods", report.Members.Where(member => member.Written && member.Kind == ResultCodeFixMemberKind.Method));
        Section(text, "Lists written, interface members (a lower bound from the implementations seen)", report.Members.Where(member => member.Written && member.Kind == ResultCodeFixMemberKind.Interface));
        Section(text, "Lists written, abstract members (a lower bound from the overrides seen)", report.Members.Where(member => member.Written && member.Kind == ResultCodeFixMemberKind.Abstract));
        Section(text, "Lists written, roots with a body that can be overridden (the bands of their body and of every override below)", report.Members.Where(member => member.Written && member.Kind == ResultCodeFixMemberKind.Overridable));
        Section(text, "Lists written, class members that follow the interfaces they implement (the bands common to those interface members)", report.Members.Where(member => member.Written && member.Kind == ResultCodeFixMemberKind.InterfaceFollower));
        Section(text, "Lists written, open overrides (the bands of their root)", report.Members.Where(member => member.Written && member.Kind == ResultCodeFixMemberKind.OpenOverride));
        Section(text, "Lists written, closed overrides (exact)", report.Members.Where(member => member.Written && member.Kind == ResultCodeFixMemberKind.ClosedOverride));
        text.AppendLine();
        text.AppendLine("Class members that follow interfaces: " + Count(report, ResultCodeFixMemberKind.InterfaceFollower) + "; hooks an explicit implementation forwards to, left as roots: " +
                        report.Members.Count(member => member.Forwarders.Count > 0).ToString(CultureInfo.InvariantCulture) + " (each: members, written)");
        text.AppendLine("Contract roots with a body: " + Count(report, ResultCodeFixMemberKind.Overridable) + "; open overrides: " + Count(report, ResultCodeFixMemberKind.OpenOverride) +
                        "; closed overrides: " + Count(report, ResultCodeFixMemberKind.ClosedOverride) + " (each: members, written)");
        text.AppendLine("Members that return a failure built from a number below 20000, left unwritten with no list: " +
                        report.Members.Count(member => member.Blocker == ResultCodeFixBlocker.FailureNumberBelowFailureBands).ToString(CultureInfo.InvariantCulture));
        Section(text, "Evidence outside the declared bands (a message numbered in a band the member's list does not hold; reported, never repaired)", report.Members.Where(member => member.EvidenceOutside.Count > 0));
        foreach (var blocker in Enum.GetValues<ResultCodeFixBlocker>().Where(blocker => blocker != ResultCodeFixBlocker.None))
        {
            Section(text, "Left unwritten, " + blocker, report.Members.Where(member => member.Blocker == blocker));
        }

        return text.ToString();
    }

    private static void Counts(StringBuilder text, FixReport report)
    {
        text.AppendLine();
        text.AppendLine("Diagnostics, before the fix and after it (the last pass, which changed nothing), per rule and domain folder:");
        foreach (var rule in report.Rules)
        {
            var before = report.Before[rule];
            var after = report.After[rule];
            text.AppendLine("  " + rule + ": " + before.Values.Sum().ToString(CultureInfo.InvariantCulture) + " -> " + after.Values.Sum().ToString(CultureInfo.InvariantCulture));
            foreach (var domain in before.Keys.Union(after.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal))
            {
                text.AppendLine("    " + domain + ": " + Count(before, domain) + " -> " + Count(after, domain));
            }
        }
    }

    private static string Count(FixReport report, ResultCodeFixMemberKind kind) =>
        report.Members.Count(member => member.Kind == kind).ToString(CultureInfo.InvariantCulture) + ", " +
        report.Members.Count(member => member.Kind == kind && member.Written).ToString(CultureInfo.InvariantCulture);

    private static string Count(IReadOnlyDictionary<string, int> counts, string domain) =>
        counts.TryGetValue(domain, out var count) ? count.ToString(CultureInfo.InvariantCulture) : "0";

    private static void Section(StringBuilder text, string title, IEnumerable<ResultCodeFixMember> members)
    {
        var list = members.ToList();
        text.AppendLine();
        text.AppendLine(title + ": " + list.Count.ToString(CultureInfo.InvariantCulture));
        foreach (var member in list)
        {
            text.AppendLine("  " + member.Name + ListOf(member) + Contract(member) + Evidence(member) + (member.Detail.Count == 0 ? string.Empty : "  (" + string.Join("; ", member.Detail) + ")"));
            foreach (var site in member.Sites)
            {
                text.AppendLine("      at " + site);
            }

            foreach (var outside in member.EvidenceOutside)
            {
                text.AppendLine("      outside: " + outside);
            }

            foreach (var forwarder in member.Forwarders)
            {
                text.AppendLine("      forwarded to by " + forwarder);
            }
        }
    }

    private static string ListOf(ResultCodeFixMember member)
    {
        if (member.List is null)
        {
            return string.Empty;
        }

        return " = " + (member.List.Length == 0 ? "(no failure code)" : member.List);
    }

    // Why k of n: a domain that decides a contract needs to see how much of its chain has evidence, and what that evidence gives so far.
    private static string Evidence(ResultCodeFixMember member) =>
        member.BandsSoFar is null || member.Written
            ? string.Empty
            : "  [evidence for " + member.EvidenceKnown.ToString(CultureInfo.InvariantCulture) + " of " + member.EvidenceTotal.ToString(CultureInfo.InvariantCulture) +
              " FDW members; bands so far " + member.BandsSoFar + "]";

    private static string Contract(ResultCodeFixMember member) =>
        member.Kind == ResultCodeFixMemberKind.Method
            ? string.Empty
            : "  [" + member.Implementations + " implementation(s) seen; outside implementer " + (member.OutsideImplementerPossible ? "possible" : "not possible") + "]";
}
