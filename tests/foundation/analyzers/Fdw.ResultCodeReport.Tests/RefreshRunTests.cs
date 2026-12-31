using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Fdw.CodeFixes;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using Xunit;

namespace Fdw.ResultCodeReport.Tests;

/// <summary>
/// The refresh run (FDW-6097) over projects that compile, with their files on disk as the workspace has them: the lists it rewrites, what it
/// leaves for a person, and that a refusal writes no source file but still gives the report and the patch.
/// </summary>
/// <remarks>
/// The library holds the messages as they are AFTER a renumbering: Moved carries 71000 (it was 41000), Stayed still carries 41000, Twice has two
/// overloads, and Other carries 22001.
/// </remarks>
public sealed class RefreshRunTests : IDisposable
{
    private const string Library = """
        using Fdw.MessageLogging;
        using Fdw.Messages;
        using Microsoft.Extensions.Logging;

        [assembly: Fdw.Collections.Attributes.DeclaredTypeOptionId(typeof(Orders.Codes), "RequestTimeout", Id = "111000")]
        [assembly: Fdw.Collections.Attributes.DeclaredTypeOptionId(typeof(Orders.Codes), "Untouched", Id = "90000")]

        namespace Fdw.Collections.Attributes
        {
            [System.AttributeUsage(System.AttributeTargets.Assembly, AllowMultiple = true)]
            public sealed class DeclaredTypeOptionIdAttribute : System.Attribute
            {
                public DeclaredTypeOptionIdAttribute(System.Type collection, string name)
                {
                }

                public string? Id { get; set; }
            }

            [System.AttributeUsage(System.AttributeTargets.Class)]
            public sealed class TypeOptionAttribute : System.Attribute
            {
                public TypeOptionAttribute(System.Type collection, string name)
                {
                }
            }
        }

        namespace Orders
        {
            public static class Codes
            {
            }

            [Fdw.Collections.Attributes.TypeOption(typeof(Codes), "RequestTimeout")]
            public sealed class RequestTimeoutCode
            {
            }

            [Fdw.Collections.Attributes.TypeOption(typeof(Codes), "Untouched")]
            public sealed class UntouchedCode
            {
            }

            public static class OrderLog
            {
                [MessageLogging(EventId = 71000, Level = LogLevel.Error, Message = "Moved")]
                public static IGenericMessage Moved(ILogger logger) => null!;

                [MessageLogging(EventId = 41000, Level = LogLevel.Error, Message = "Stayed")]
                public static IGenericMessage Stayed(ILogger logger) => null!;

                [MessageLogging(EventId = 22001, Level = LogLevel.Error, Message = "Other")]
                public static IGenericMessage Other(ILogger logger) => null!;

                [MessageLogging(EventId = 61000, Level = LogLevel.Error, Message = "Twice")]
                public static IGenericMessage Twice(ILogger logger) => null!;

                [MessageLogging(EventId = 61001, Level = LogLevel.Error, Message = "Twice")]
                public static IGenericMessage Twice(ILogger logger, string name) => null!;
            }
        }
        """;

    private const string Header = """
        using Fdw.Messages;
        using Fdw.Results;
        using Microsoft.Extensions.Logging;
        using Orders;

        """;

    private const string Stale = Header + """
        public class Service
        {
            [ReturnsResultCodes(41000)]
            public Result<int> Run(ILogger logger) => new Result<int>(Failure.From(OrderLog.Moved(logger)));
        }
        """;

    private const string MovedRow = """{ "kind": "message", "assembly": "Library", "type": "OrderLog", "member": "Moved", "old": 41000, "new": 71000, "reason": "a refusal" }""";

    // Why a field: a constant array handed to a call is CA1861, and these rows are the same for the one test that reads them.
    private static readonly string[] EachRowState =
    [
        MovedRow,
        """{ "kind": "message", "assembly": "Library", "type": "OrderLog", "member": "Stayed", "old": 41000, "new": 51000, "reason": "r" }""",
        """{ "kind": "message", "assembly": "Library", "type": "OrderLog", "member": "Absent", "old": 42000, "new": 52000, "reason": "r" }""",
        """{ "kind": "message", "assembly": "Library", "type": "OrderLog", "member": "Twice", "old": 61000, "new": 91000, "reason": "r" }""",
        """{ "kind": "message", "assembly": "Library", "type": "OrderLog", "member": "Other", "old": 22000, "new": 23000, "reason": "r" }""",
        """{ "kind": "namedCode", "assembly": "Library", "type": "NoSuchCode", "option": "NoSuch", "old": 43000, "new": 53000, "reason": "r" }""",
    ];

    private readonly List<AdhocWorkspace> _workspaces = [];
    private readonly string _root = Path.Combine(Path.GetTempPath(), "fdw6097-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        foreach (var workspace in _workspaces)
        {
            workspace.Dispose();
        }

        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task AStaleListIsRewrittenOnDiskAndTheByteOrderMarkAndTheLineEndingsStay()
    {
        var crlf = Stale.Replace("\n", "\r\n", StringComparison.Ordinal);
        var (solution, path) = Solution(crlf);

        var outcome = await Run(solution, MovedRow);

        Assert.Equal(0, outcome.ExitCode);
        var expected = Encoding.UTF8.GetPreamble()
            .Concat(new UTF8Encoding(false).GetBytes(crlf.Replace("[ReturnsResultCodes(41000)]", "[ReturnsResultCodes(71000)]", StringComparison.Ordinal)))
            .ToArray();
        Assert.Equal(expected, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
        var report = outcome.Report!;
        Assert.True(report.Written);
        Assert.Equal(1, report.Rewritten);
        Assert.Equal(0, report.LeftForAPerson);
        Assert.Equal(path, Assert.Single(report.ChangedFiles));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task FindingsOfFdw065AreCountedBeforeAndAfterAndTheRewriteClearsTheOneTheStaleListMade()
    {
        var (solution, _) = Solution(Stale);

        var outcome = await Run(solution, MovedRow);

        var report = outcome.Report!;
        Assert.Equal(1, report.Fdw065Before["orders"]);
        Assert.Empty(report.Fdw065After);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task ThePatchHoldsTheLinesThatChangedAndNothingElse()
    {
        var (solution, path) = Solution(Stale);

        var outcome = await Run(solution, MovedRow);

        var patch = outcome.Patch!;
        Assert.Contains("--- a/", patch, StringComparison.Ordinal);
        Assert.Contains("+++ b/", patch, StringComparison.Ordinal);
        Assert.Contains("-    [ReturnsResultCodes(41000)]", patch, StringComparison.Ordinal);
        Assert.Contains("+    [ReturnsResultCodes(71000)]", patch, StringComparison.Ordinal);
        Assert.Contains(Path.GetFileName(path), patch, StringComparison.Ordinal);
        Assert.Equal(2, patch.Split('\n').Count(line => line is ['-', ..] or ['+', ..]) - 2);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task AMemberThatOnlyReturnsTheMessageThatStayedChangesNothingAndTheRunStillSucceeds()
    {
        var (solution, path) = Solution(Header + """
            public class Service
            {
                [ReturnsResultCodes(41000)]
                public Result<int> Run(ILogger logger) => new Result<int>(Failure.From(OrderLog.Stayed(logger)));
            }
            """);
        var before = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);

        var outcome = await Run(solution, MovedRow);

        Assert.Equal(0, outcome.ExitCode);
        Assert.Equal(before, await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
        Assert.Equal(string.Empty, outcome.Patch);
        Assert.Equal(1, outcome.Report!.Unchanged);
        Assert.Empty(outcome.Report.ChangedFiles);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task AMemberLeftForAPersonIsCountedAndNamedAndTheFileIsNotTouched()
    {
        var (solution, path) = Solution(Header + """
            public class Service
            {
                [ReturnsResultCodes(41000)]
                public Result<int> Run(bool first, ILogger logger) =>
                    first ? new Result<int>(Failure.From(OrderLog.Other(logger))) : new Result<int>(Failure.From(OrderLog.Moved(logger)));
            }
            """);
        var before = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);

        var outcome = await Run(solution, MovedRow);

        Assert.Equal(0, outcome.ExitCode);
        Assert.Equal(before, await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
        var report = outcome.Report!;
        Assert.Equal(1, report.LeftForAPerson);
        Assert.Equal(0, report.Rewritten);
        var member = Assert.Single(report.Members);
        Assert.Equal("22001;71000", member.Recomputed);
        Assert.Equal(1, Assert.Single(report.Rows).LeftForAPerson);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task EachRowSaysWhetherItsMessageIsMovedInTheSourceNotMovedYetNotFoundOrAmbiguousAndHowManyMembersItTouched()
    {
        var (solution, _) = Solution(Stale);

        var report = (await Run(solution, string.Join(",", EachRowState))).Report!;

        Assert.Equal("Moved,NotMovedYet,NotFound,Ambiguous,OtherNumber,NotFound", string.Join(",", report.Rows.Select(row => row.State)));
        Assert.Equal(1, report.Rows[0].Rewritten);
        Assert.Equal(2, report.Rows[3].Candidates.Count);
        Assert.All(report.Rows.Skip(1), row => Assert.Equal(0, row.Rewritten + row.LeftForAPerson + row.Unchanged));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task ANamedCodeRowIsFoundByItsOptionAndTheNumberTheAssemblyPublishesSaysWhereItStands()
    {
        var (solution, _) = Solution(Stale);

        var report = (await Run(solution, """
            { "kind": "namedCode", "assembly": "Library", "type": "RequestTimeoutCode", "option": "RequestTimeout", "old": 80000, "new": 111000, "reason": "r" },
            { "kind": "namedCode", "assembly": "Library", "type": "UntouchedCode", "option": "Untouched", "old": 90000, "new": 91000, "reason": "r" }
            """)).Report!;

        Assert.Equal("Moved,NotMovedYet", string.Join(",", report.Rows.Select(row => row.State)));
        Assert.Equal("RequestTimeoutCode (RequestTimeout)", report.Rows[0].Describe);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task AFileThatChangedOnDiskSinceTheWorkspaceReadItRefusesAndTheReportAndThePatchAreStillThere()
    {
        var (solution, path) = Solution(Stale);
        var moved = Stale + "\n// edited after the load\n";
        await File.WriteAllTextAsync(path, moved, TestContext.Current.CancellationToken);

        var outcome = await Run(solution, MovedRow);

        Assert.Equal(4, outcome.ExitCode);
        Assert.Contains("a check before writing failed", outcome.Refusal, StringComparison.Ordinal);
        Assert.Equal(moved, await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
        Assert.NotNull(outcome.Report);
        Assert.False(outcome.Report.Written);
        Assert.Equal(outcome.Refusal, outcome.Report.Refusal);
        Assert.Equal(1, outcome.Report.Rewritten);
        Assert.Contains("+    [ReturnsResultCodes(71000)]", outcome.Patch, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task TheOutputsAreWrittenForARefusedRunToo()
    {
        var (solution, path) = Solution(Stale);
        await File.WriteAllTextAsync(path, Stale + "\n// edited after the load\n", TestContext.Current.CancellationToken);
        var outcome = await Run(solution, MovedRow);
        var json = Path.Combine(_root, "out", "report.json");
        var patch = Path.Combine(_root, "out", "refresh.patch");
        var arguments = Arguments(json, patch);

        await RefreshCommand.WriteOutputs(outcome, arguments, TestContext.Current.CancellationToken);

        Assert.Equal(outcome.Patch, await File.ReadAllTextAsync(patch, TestContext.Current.CancellationToken));
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(json, TestContext.Current.CancellationToken));
        Assert.Equal(outcome.Refusal, document.RootElement.GetProperty("Refusal").GetString());
        Assert.Equal(1, document.RootElement.GetProperty("Rewritten").GetInt32());
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task AnIncludeFolderThatHoldsNoDocumentIsAnExitWithTheReason()
    {
        var (solution, _) = Solution(Stale);
        var empty = Path.Combine(_root, "elsewhere");
        Directory.CreateDirectory(empty);

        var outcome = await Run(solution, MovedRow, empty);

        Assert.Equal(3, outcome.ExitCode);
        Assert.Contains("nothing was analysed", outcome.Refusal, StringComparison.Ordinal);
        Assert.Null(outcome.Report);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task AProjectThatDoesNotCompileRefusesTheRunAndNothingIsWritten()
    {
        var broken = Stale + "\npublic class Broken { void M() { int x = \"text\"; } }\n";
        var (solution, path) = Solution(broken);

        var outcome = await Run(solution, MovedRow);

        Assert.Equal(1, outcome.ExitCode);
        Assert.Equal(broken, await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public void TheProofRefusesAFindingTheFirstCountDidNotHaveAndAFindingInsideARewrittenMember()
    {
        var kept = new RefreshFinding("/a/Service.cs", 10, "returns 22001");
        var fresh = new RefreshFinding("/a/Service.cs", 30, "returns 71000");
        var inside = new RefreshFinding("/a/Service.cs", 12, "returns 99999");
        var span = new RefreshSpan("/a/Service.cs", 11, 14);

        Assert.Empty(RefreshProof.Refusals([kept], [kept], [span]));
        Assert.Empty(RefreshProof.Refusals([kept, inside], [kept], [span]));
        Assert.Contains("30", Assert.Single(RefreshProof.Refusals([kept], [kept, fresh], [span])), StringComparison.Ordinal);
        Assert.Contains("inside a member the run rewrote", Assert.Single(RefreshProof.Refusals([kept, inside], [kept, inside], [span])), StringComparison.Ordinal);
    }

    private async Task<RefreshOutcome> Run(Solution solution, string rows, string? include = null)
    {
        var (file, refusal) = MovesFile.Parse("""{ "schemaVersion": 1, "moves": [""" + rows + "] }");
        Assert.Null(refusal);
        var folder = include ?? Path.Combine(_root, "src");
        var arguments = Arguments(Path.Combine(_root, "report.json"), Path.Combine(_root, "refresh.patch"), folder);
        return await RefreshRun.Run(solution, arguments, file!, _ => { }, TestContext.Current.CancellationToken);
    }

    private RefreshArguments Arguments(string json, string patch, string? include = null)
    {
        var moves = Path.Combine(_root, "moves.json");
        var target = Path.Combine(_root, "set.slnx");
        File.WriteAllText(moves, "{}");
        File.WriteAllText(target, "<Solution />");
        var folder = include ?? Path.Combine(_root, "src");
        Directory.CreateDirectory(folder);
        var (arguments, refusal) = RefreshArguments.Parse(["--moves", moves, "--target", target, "--include", folder, "--parallel", "2", "--json", json, "--patch", patch]);
        Assert.Null(refusal);
        return arguments!;
    }

    // Why the platform's own assemblies: the fixture needs a framework to compile against, and the Fdw assemblies the tests reference are among
    // them. Every project holds the one file written to disk with a byte order mark, as the repository's files are.
    private (Solution Solution, string Path) Solution(string app)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(System.IO.Path.PathSeparator)
            .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
            .ToList();
        var workspace = new AdhocWorkspace();
        _workspaces.Add(workspace);
        var earlier = new List<ProjectId>();
        var appPath = string.Empty;
        foreach (var (project, domain, file, text) in new[] { ("Library", "library", "OrderLog.cs", Library), ("App", "orders", "Service.cs", app) })
        {
            var folder = System.IO.Path.Combine(_root, "src", domain);
            Directory.CreateDirectory(folder);
            var path = System.IO.Path.Combine(folder, file);
            File.WriteAllBytes(path, [.. Encoding.UTF8.GetPreamble(), .. new UTF8Encoding(false).GetBytes(text)]);
            var id = ProjectId.CreateNewId(project);
            workspace.AddProject(ProjectInfo.Create(
                id,
                VersionStamp.Create(),
                project,
                project,
                LanguageNames.CSharp,
                compilationOptions: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary),
                metadataReferences: references,
                projectReferences: earlier.Select(other => new ProjectReference(other)).ToList()));
            workspace.AddDocument(DocumentInfo.Create(
                DocumentId.CreateNewId(id),
                file,
                filePath: path,
                loader: TextLoader.From(TextAndVersion.Create(SourceText.From(text, new UTF8Encoding(true)), VersionStamp.Create(), path))));
            earlier.Add(id);
            appPath = path;
        }

        return (workspace.CurrentSolution, appPath);
    }
}
