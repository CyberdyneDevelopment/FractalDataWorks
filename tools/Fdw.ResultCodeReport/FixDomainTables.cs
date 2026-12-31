using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Fdw.CodeFixes;

namespace Fdw.ResultCodeReport;

/// <summary>
/// One text file per domain folder for the people who decide a domain's contracts (FDW-5806): each contract type with its members, how much
/// of each member's chain has evidence (k of n) and the bands that evidence gives so far, how many callers wait behind it, and what shape
/// the type has, so a consultant can say type by type whether the bands are right or the type should be sealed or internal.
/// </summary>
public static class FixDomainTables
{
    private const string NoSourceFolder = "no-src-folder";

    private static readonly Regex Callee = new(@"^(?:calls|dispatches through) (?<callee>[^,\s]+)", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(5));
    private static readonly Regex Generic = new("<[^<>]*>", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5));

    /// <summary>Builds the files: the domain folder name and the text of its table.</summary>
    /// <param name="report">The report of a run.</param>
    /// <returns>One entry per domain folder that holds a contract root.</returns>
    public static IReadOnlyDictionary<string, string> Files(FixReport report)
    {
        var behind = CallersBehind(report.Members);
        return report.Members
            .Where(IsContractRoot)
            .GroupBy(member => DomainOf(member.FilePath), StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => Table(group.Key, [.. group], behind), StringComparer.Ordinal);
    }

    private static bool IsContractRoot(ResultCodeFixMember member) =>
        member.Kind is ResultCodeFixMemberKind.Interface or ResultCodeFixMemberKind.Abstract or ResultCodeFixMemberKind.Overridable or ResultCodeFixMemberKind.InterfaceFollower;

    private static string DomainOf(string filePath)
    {
        var parts = filePath.Replace('\\', '/').Split('/');
        var source = Array.IndexOf(parts, "src");
        return source >= 0 && source + 1 < parts.Length - 1 ? parts[source + 1] : NoSourceFolder;
    }

    private static string StripGenerics(string name)
    {
        var head = name.Split('(')[0];
        string stripped;
        while (!string.Equals(stripped = Generic.Replace(head, string.Empty), head, StringComparison.Ordinal))
        {
            head = stripped;
        }

        return head;
    }

    // The type of a member: its display name without the parameters and the generic arguments, and without the member's own name.
    private static string TypeOf(string name) => StripGenerics(name)[..StripGenerics(name).AsSpan().LastIndexOf('.')];

    // The key a callee is named by in the reasons: Type.Method, no namespace, no overload.
    private static string KeyOf(string name)
    {
        var pieces = StripGenerics(name).Split('.');
        return string.Join(".", pieces.Skip(Math.Max(0, pieces.Length - 2)));
    }

    // Callers behind each contract type: a method is behind it when a chain of "calls X" reasons reaches it from one of the type's members.
    private static Dictionary<string, int> CallersBehind(IReadOnlyList<ResultCodeFixMember> members)
    {
        var callersOf = new Dictionary<string, List<ResultCodeFixMember>>(StringComparer.Ordinal);
        foreach (var caller in members.Where(member => !member.Written && member.Blocker == ResultCodeFixBlocker.CalleeDeclaresNothing))
        {
            foreach (var key in caller.Detail.Select(reason => Callee.Match(reason)).Where(match => match.Success).Select(match => match.Groups["callee"].Value).Distinct(StringComparer.Ordinal))
            {
                if (!callersOf.TryGetValue(key, out var list))
                {
                    callersOf[key] = list = [];
                }

                list.Add(caller);
            }
        }

        return members
            .Where(member => IsContractRoot(member) && !member.Written)
            .GroupBy(member => TypeOf(member.Name), StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => Reached(group.Select(member => KeyOf(member.Name)), callersOf), StringComparer.Ordinal);
    }

    private static int Reached(IEnumerable<string> rootKeys, Dictionary<string, List<ResultCodeFixMember>> callersOf)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var queue = new Queue<string>(rootKeys);
        while (queue.Count > 0)
        {
            if (!callersOf.TryGetValue(queue.Dequeue(), out var callers))
            {
                continue;
            }

            foreach (var caller in callers.Where(caller => seen.Add(caller.Name)))
            {
                queue.Enqueue(KeyOf(caller.Name));
            }
        }

        return seen.Count;
    }

    // What the type is comes from the record (the solver reads it from the symbol); a type named Client gets the hint after it.
    private static string Shape(List<ResultCodeFixMember> members, string type) =>
        type.Contains("Client", StringComparison.Ordinal) ? members[0].TypeShape + " (an API client)" : members[0].TypeShape;

    private static string Table(string domain, IReadOnlyList<ResultCodeFixMember> roots, Dictionary<string, int> behind)
    {
        var types = roots.GroupBy(member => TypeOf(member.Name), StringComparer.Ordinal)
            .OrderByDescending(group => behind.TryGetValue(group.Key, out var count) ? count : 0)
            .ThenBy(group => group.Key, StringComparer.Ordinal)
            .ToList();
        var text = new StringBuilder();
        text.AppendLine("Contract types of the " + domain + " domain: " + types.Count.ToString(CultureInfo.InvariantCulture) + " types, " + roots.Count.ToString(CultureInfo.InvariantCulture) + " contract roots, " +
                        roots.Count(member => member.Written).ToString(CultureInfo.InvariantCulture) + " written.");
        text.AppendLine("evidence k of n: of the n FDW members in a root's chain (its own body and every implementation or override the run holds), k have known return codes.");
        text.AppendLine("bands so far: the bands that known evidence gives, with band 9; a floor for a decision, never the decision. callers blocked: methods that wait on this type's members, through any chain of calls.");
        foreach (var type in types)
        {
            var members = type.ToList();
            text.AppendLine();
            text.AppendLine(type.Key + "  [" + members[0].Project + "]  " + Shape(members, type.Key) + "; outside implementer " + (members.Any(member => member.OutsideImplementerPossible) ? "possible" : "not possible") +
                            "; callers blocked " + (behind.TryGetValue(type.Key, out var count) ? count : 0).ToString(CultureInfo.InvariantCulture));
            foreach (var member in members)
            {
                text.AppendLine("  " + member.Name + "  evidence " + member.EvidenceKnown.ToString(CultureInfo.InvariantCulture) + " of " + member.EvidenceTotal.ToString(CultureInfo.InvariantCulture) +
                                "; bands so far " + member.BandsSoFar + "; " + (member.Written ? "written " + member.List : "not written: " + member.Blocker));
            }
        }

        return text.ToString();
    }
}
