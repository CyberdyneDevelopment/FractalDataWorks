using System;
using System.Collections.Generic;
using Fdw.CodeFixes;
using Xunit;

namespace Fdw.ResultCodeReport.Tests;

/// <summary>
/// The text of a fix run says how many members return a failure built from a number below 20000 and lists them in one section with the number and
/// where it came from (FDW-6004).
/// </summary>
public sealed class FixReportTextTests
{
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Report")]
    public void MembersWithAFailureNumberBelow20000AreCountedAndListedInOneSectionWithTheirReasons()
    {
        var text = FixReportText.Text(Report(
            Below("Ns.DataStore.PathNotFoundResult<T>()", "returns Failure of the message made by DataStoreLoaderLog.PathNotFound, numbered 11124, which is below the failure numbers (20000 and more)"),
            Below("Ns.Parser.Parse()", "returns Failure of the code 'ParseCancelled' (10010) of CodeBuilderCSharpResultCodes, numbered below the failure numbers (20000 and more)")));

        Assert.Contains("Members that return a failure built from a number below 20000, left unwritten with no list: 2", text, StringComparison.Ordinal);
        Assert.Contains("Left unwritten, FailureNumberBelowFailureBands: 2", text, StringComparison.Ordinal);
        Assert.Contains("numbered 11124", text, StringComparison.Ordinal);
        Assert.Contains("'ParseCancelled' (10010)", text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Report")]
    public void ARunWithNoSuchMemberSaysZero()
    {
        var text = FixReportText.Text(Report());

        Assert.Contains("Members that return a failure built from a number below 20000, left unwritten with no list: 0", text, StringComparison.Ordinal);
    }

    private static FixReport Report(params ResultCodeFixMember[] members) => new()
    {
        Target = "t.slnx",
        Include = ["public/src/"],
        Rules = ["FDW066"],
        ContractMembers = "write",
        ProjectsAnalysed = 1,
        DocumentsAnalysed = 1,
        Before = new Dictionary<string, IReadOnlyDictionary<string, int>> { ["FDW066"] = new Dictionary<string, int>() },
        After = new Dictionary<string, IReadOnlyDictionary<string, int>> { ["FDW066"] = new Dictionary<string, int>() },
        ChangedFiles = [],
        Written = false,
        Residual = [],
        Members = members,
    };

    private static ResultCodeFixMember Below(string name, string reason) =>
        new(name, ResultCodeFixMemberKind.Method, "P", "/work/public/src/data/X.cs", null, false, 0, false, ResultCodeFixBlocker.FailureNumberBelowFailureBands, [reason], 0, 0, null, [], [], [], string.Empty);
}
