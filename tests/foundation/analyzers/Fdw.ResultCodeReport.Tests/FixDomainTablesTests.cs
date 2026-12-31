using System.Collections.Generic;
using System.Linq;
using Fdw.CodeFixes;
using Xunit;

namespace Fdw.ResultCodeReport.Tests;

/// <summary>
/// The per-domain table files (FDW-5806): one text for each domain folder that holds a contract root, so a consultant can be pointed at one
/// file and say type by type whether the bands are right or the type should be sealed or internal.
/// </summary>
public sealed class FixDomainTablesTests
{
    private const string DataFile = "/work/public/src/data/Fdw.Services.Data.Abstractions/IFoo.cs";
    private const string IdentityFile = "/work/public/src/identity/Fdw.Services.Users.Clients/UserApiClient.cs";

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Report")]
    public void EachDomainFolderThatHoldsAContractRootGetsItsOwnFile()
    {
        var files = FixDomainTables.Files(Report(Root("Ns.IFoo.Get(System.Guid)", DataFile, 1, 3), Root("Ns.UserApiClient.Get(System.Guid)", IdentityFile, 0, 1)));

        string[] expected = ["data", "identity"];
        Assert.Equal(expected, files.Keys.Order(System.StringComparer.Ordinal));
        Assert.Contains("Ns.IFoo", files["data"], System.StringComparison.Ordinal);
        Assert.DoesNotContain("UserApiClient", files["data"], System.StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Report")]
    public void ATypeShowsItsEvidenceItsBandsSoFarAndTheCallersThatWaitBehindIt()
    {
        var files = FixDomainTables.Files(Report(
            Root("Ns.IFoo.Get(System.Guid)", DataFile, 1, 3),
            Caller("Ns.Service.Run()", "calls IFoo.Get, which declares no result codes (assembly Ns)"),
            Caller("Ns.Facade.Start()", "calls Service.Run, which declares no result codes (assembly Ns)"),
            Caller("Ns.Other.Stop()", "calls Elsewhere.Go, which declares no result codes (assembly Ns)")));

        var table = files["data"];
        Assert.Contains("evidence 1 of 3", table, System.StringComparison.Ordinal);
        Assert.Contains("bands so far 20000-29999;90000-99999", table, System.StringComparison.Ordinal);
        Assert.Contains("callers blocked 2", table, System.StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Report")]
    public void ATypeNamedAClientIsSaidToBeAnApiClientAndAWrittenRootShowsItsList()
    {
        var written = new ResultCodeFixMember("Ns.UserApiClient.Get(System.Guid)", ResultCodeFixMemberKind.Overridable, "P", IdentityFile, "20000-29999;90000-99999", true, 0, true, ResultCodeFixBlocker.None, [], 1, 1, "20000-29999;90000-99999", [], [], [], "a class with virtual members");

        var table = FixDomainTables.Files(Report(written))["identity"];

        Assert.Contains("an API client", table, System.StringComparison.Ordinal);
        Assert.Contains("written 20000-29999;90000-99999", table, System.StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Report")]
    public void ATypeSaysWhatItIsFromTheRecordNotFromTheKindOfItsMember()
    {
        var files = FixDomainTables.Files(Report(
            new ResultCodeFixMember("Ns.TranslatorBase.Create(System.Int32)", ResultCodeFixMemberKind.InterfaceFollower, "P", DataFile, null, false, 1, true, ResultCodeFixBlocker.InterfaceHasNoList, [], 0, 1, "90000-99999", [], [], [], "an abstract class"),
            new ResultCodeFixMember("Ns.CommandBase.Expand(System.Int32)", ResultCodeFixMemberKind.Overridable, "P", DataFile, null, false, 1, true, ResultCodeFixBlocker.NoImplementationDerived, [], 0, 1, "90000-99999", [], [], [], "a class with virtual members")));

        var table = files["data"];

        Assert.Contains("Ns.TranslatorBase  [P]  an abstract class", table, System.StringComparison.Ordinal);
        Assert.Contains("Ns.CommandBase  [P]  a class with virtual members", table, System.StringComparison.Ordinal);
        Assert.DoesNotContain("an interface", table, System.StringComparison.Ordinal);
    }

    private static FixReport Report(params ResultCodeFixMember[] members) => new()
    {
        Target = "t.slnx",
        Include = ["public/src/"],
        Rules = ["FDW066"],
        ContractMembers = "write",
        ProjectsAnalysed = 1,
        DocumentsAnalysed = 1,
        Before = new Dictionary<string, IReadOnlyDictionary<string, int>>(),
        After = new Dictionary<string, IReadOnlyDictionary<string, int>>(),
        ChangedFiles = [],
        Written = false,
        Residual = [],
        Members = members,
    };

    private static ResultCodeFixMember Root(string name, string file, int known, int total, string shape = "an interface") =>
        new(name, ResultCodeFixMemberKind.Interface, "P", file, null, false, total, true, ResultCodeFixBlocker.NoImplementationDerived, [], known, total, "20000-29999;90000-99999", [], [], [], shape);

    private static ResultCodeFixMember Caller(string name, string reason) =>
        new(name, ResultCodeFixMemberKind.Method, "P", "/work/public/src/data/Fdw.Services.Data/Caller.cs", null, false, 0, false, ResultCodeFixBlocker.CalleeDeclaresNothing, [reason], 0, 0, null, [], [], [], string.Empty);
}
