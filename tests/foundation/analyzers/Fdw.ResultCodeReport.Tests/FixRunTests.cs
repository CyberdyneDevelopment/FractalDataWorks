using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Fdw.CodeFixes;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using Xunit;

namespace Fdw.ResultCodeReport.Tests;

/// <summary>
/// The runner of the result-code fix (FDW-5794) over projects that compile, with their files on disk as the workspace has them: the
/// lists it writes, what it leaves, and that a refusal or a failed check writes nothing.
/// </summary>
public sealed class FixRunTests : IDisposable
{
    private const string Library = """
        using Fdw.MessageLogging;
        using Fdw.Messages;
        using Microsoft.Extensions.Logging;

        namespace Orders
        {
            public static class OrderLog
            {
                [MessageLogging(EventId = 21001, Level = LogLevel.Error, Message = "Refused")]
                public static IGenericMessage Refused(ILogger logger) => null!;

                [MessageLogging(EventId = 22001, Level = LogLevel.Error, Message = "Missing")]
                public static IGenericMessage Missing(ILogger logger) => null!;
            }
        }
        """;

    private const string Header = """
        using Fdw.Messages;
        using Fdw.Results;
        using Microsoft.Extensions.Logging;
        using Orders;

        """;

    private const string Plain = Header + """
        public class Service
        {
            public Result<int> Run(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
        }
        """;

    // Why a union of the fixture's own: a Roslyn that does not know C# 15 reports syntax errors on it, and the run then refuses the project.
    private const string WithUnion = Header + """
        public sealed record Ready;

        public sealed record Waiting;

        public union Answer(Ready, Waiting);

        public class Service
        {
            public Result<Answer> Ask(ILogger logger) => new Result<Answer>(Failure.From(OrderLog.Refused(logger)));
        }
        """;

    private const string Contract = Header + """
        public interface IRunner
        {
            Result<int> Go(ILogger logger);
        }
        """;

    private const string Implementation = Header + """
        public class Refusing : IRunner
        {
            public Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
        }

        public class Missing : IRunner
        {
            public Result<int> Go(ILogger logger) => new Result<int>(Failure.From(OrderLog.Missing(logger)));
        }

        public class Caller
        {
            public Result<int> Use(IRunner runner, ILogger logger) => runner.Go(logger);
        }
        """;

    private readonly List<AdhocWorkspace> _workspaces = [];
    private readonly string _root = Path.Combine(Path.GetTempPath(), "fdw5794-" + Guid.NewGuid().ToString("N"));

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
    public async Task AProjectThatDeclaresAUnionIsReadAndGetsItsList()
    {
        var (solution, path) = Solution(("App", "orders", "Service.cs", WithUnion));

        var outcome = await Run(solution, "write", "FDW066");

        Assert.Null(outcome.Refusal);
        Assert.Equal(0, outcome.ExitCode);
        Assert.Contains("[ReturnsResultCodes(21001)]", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task AMethodWithNoListGetsOneAndASecondPassFindsNothingMore()
    {
        var (solution, path) = Solution(("App", "orders", "Service.cs", Plain));
        var original = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);

        var outcome = await Run(solution, "write", "FDW066");

        Assert.Equal(0, outcome.ExitCode);
        var written = Encoding.UTF8.GetString(await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
        Assert.Contains("[ReturnsResultCodes(21001)]", written, StringComparison.Ordinal);
        Assert.Equal(1, outcome.Report!.Before["FDW066"]["orders"]);
        Assert.Empty(outcome.Report.After["FDW066"]);
        Assert.Equal(path, Assert.Single(outcome.Report.ChangedFiles));
        Assert.NotEqual(original.Length, (await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)).Length);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task AListWrittenBeforeItsCalleesHadTheirsIsWidenedInTheSameRun()
    {
        // Three deep: each written list is too narrow only once the one below it is right, so each takes a pass of its own.
        var (solution, path) = Solution(("App", "orders", "Service.cs", Header + """
            public class Service
            {
                [ReturnsResultCodes]
                public Result<int> Outer(ILogger logger) => Middle(logger);

                [ReturnsResultCodes(22001)]
                public Result<int> Middle(ILogger logger) => Inner(logger);

                public Result<int> Inner(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }
            """));

        var outcome = await Run(solution, "write", "FDW065,FDW066");

        Assert.Null(outcome.Refusal);
        Assert.Equal(0, outcome.ExitCode);
        Assert.Empty(outcome.Report!.Residual);
        Assert.Equal(path, Assert.Single(outcome.Report.ChangedFiles));
        Assert.True(Assert.Single(outcome.Report.Members).Written);
        var written = (await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)).ReplaceLineEndings("\n");
        Assert.Contains("[ReturnsResultCodes(21001)]\n    public Result<int> Inner", written, StringComparison.Ordinal);
        Assert.Contains("[ReturnsResultCodes(22001, 21001)]\n    public Result<int> Middle", written, StringComparison.Ordinal);
        Assert.Contains("[ReturnsResultCodes(22001, 21001)]\n    public Result<int> Outer", written, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task OverloadsThatCallEachOtherAreWidenedOneAfterTheOtherThoughTheirMessagesAreTheSame()
    {
        // FDW-10263: two passes in a row find the same text, of two overloads. The run read that as a pass that fixed nothing and stopped.
        var (solution, path) = Solution(("App", "orders", "Service.cs", Header + """
            public class Service
            {
                [ReturnsResultCodes(22001)]
                public Result<int> Read(ILogger logger, int first, int second) => Read(logger, first);

                [ReturnsResultCodes(22001)]
                public Result<int> Read(ILogger logger, int first) => Read(logger);

                public Result<int> Read(ILogger logger) => new Result<int>(Failure.From(OrderLog.Refused(logger)));
            }
            """));

        var outcome = await Run(solution, "write", "FDW065,FDW066");

        Assert.Null(outcome.Refusal);
        Assert.Equal(0, outcome.ExitCode);
        Assert.Empty(outcome.Report!.Residual);
        var written = (await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)).ReplaceLineEndings("\n");
        Assert.Contains("[ReturnsResultCodes(22001, 21001)]\n    public Result<int> Read(ILogger logger, int first) =>", written, StringComparison.Ordinal);
        Assert.Contains("[ReturnsResultCodes(22001, 21001)]\n    public Result<int> Read(ILogger logger, int first, int second) =>", written, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task AMethodThatCanOnlySucceedGetsTheBareListAndTheCheckAcceptsIt()
    {
        var (solution, path) = Solution(("App", "orders", "Service.cs", (Header + """
            public class Service
            {
                /// <summary>Always succeeds.</summary>
                public Result<int> Ok() => Result<int>.Succeeded(1);
            }
            """).Replace("\n", "\r\n", StringComparison.Ordinal)));

        var outcome = await Run(solution, "write", "FDW066");

        Assert.Equal(0, outcome.ExitCode);
        Assert.Contains("    [ReturnsResultCodes]\r\n    public Result<int> Ok()", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Fdw.Results")]
    [InlineData("Fdw.Results.Orders")]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task AFileInTheNamespaceOfTheResultsGetsItsListAndNoDirective(string declared)
    {
        var text = "namespace " + declared + ";\n\npublic class Service\n{\n    public Result<int> Ok() => Result<int>.Succeeded(1);\n}\n";
        var (solution, path) = Solution(("App", "orders", "Service.cs", text));

        var outcome = await Run(solution, "write", "FDW066");

        Assert.Null(outcome.Refusal);
        Assert.Equal(
            text.Replace("    public Result", "    [ReturnsResultCodes]\n    public Result", StringComparison.Ordinal),
            await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task AFileWithoutTheDirectiveGetsOneThatCompilesAsItIsWritten()
    {
        // The result is written out in full, so the file has no directive for it.
        const string text = "using System;\n\npublic class Service\n{\n    public Fdw.Results.Result<int> Ok() => Fdw.Results.Result<int>.Succeeded(1);\n}\n";
        var (solution, path) = Solution(("App", "orders", "Service.cs", text));

        var outcome = await Run(solution, "write", "FDW066");

        Assert.Null(outcome.Refusal);
        Assert.Equal(
            text.Replace("using System;\n", "using System;\nusing Fdw.Results;\n", StringComparison.Ordinal)
                .Replace("    public Fdw", "    [ReturnsResultCodes]\n    public Fdw", StringComparison.Ordinal),
            await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Tool")]
    public void ARefusalNamesTheFirstLineThatDiffers()
    {
        var refusals = WriteChecks.Refusals("f.cs", Encoding.UTF8.GetBytes("a\nb\nc\n"), "a\nbb\nc\n");

        Assert.Contains("before 'b', after 'bb'", Assert.Single(refusals), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task ACrlfFileWithAByteOrderMarkComesBackEqualApartFromTheAddedLine()
    {
        var crlf = Plain.Replace("\n", "\r\n", StringComparison.Ordinal);
        var (solution, path) = Solution(("App", "orders", "Service.cs", crlf));
        var original = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, original[..3]);

        Assert.Equal(0, (await Run(solution, "write", "FDW066")).ExitCode);

        var expected = Encoding.UTF8.GetPreamble()
            .Concat(new UTF8Encoding(false).GetBytes(crlf.Replace("    public Result<int> Run", "    [ReturnsResultCodes(21001)]\r\n    public Result<int> Run", StringComparison.Ordinal)))
            .ToArray();
        Assert.Equal(expected, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task WithWriteAContractMemberAndItsCallerAreBothWritten()
    {
        var (solution, _) = Solution(("Contracts", "orders", "IRunner.cs", Contract), ("App", "orders", "Implementation.cs", Implementation));

        var outcome = await Run(solution, "write", "FDW066");

        Assert.Equal(0, outcome.ExitCode);
        var go = outcome.Report!.Members.Single(member => member.Name.Contains("IRunner.Go", StringComparison.Ordinal));
        Assert.True(go.Written);
        Assert.Equal(ResultCodeFixMemberKind.Interface, go.Kind);
        Assert.True(go.OutsideImplementerPossible);
        Assert.Equal(2, go.Implementations);
        Assert.True(outcome.Report.Members.Single(member => member.Name.Contains("Caller.Use", StringComparison.Ordinal)).Written);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task WithPrintAContractMemberIsOnlyPrintedAndItsCallerStaysBlocked()
    {
        var (solution, paths) = SolutionWithPaths(("Contracts", "orders", "IRunner.cs", Contract), ("App", "orders", "Implementation.cs", Implementation));
        var contractBefore = await File.ReadAllTextAsync(paths[0], TestContext.Current.CancellationToken);

        var outcome = await Run(solution, "print", "FDW066");

        Assert.Equal(0, outcome.ExitCode);
        var go = outcome.Report!.Members.Single(member => member.Name.Contains("IRunner.Go", StringComparison.Ordinal));
        Assert.False(go.Written);
        Assert.Equal(ResultCodeFixBlocker.ContractMemberPrintedOnly, go.Blocker);
        Assert.Equal("20000-29999;90000-99999", go.List);
        var caller = outcome.Report.Members.Single(member => member.Name.Contains("Caller.Use", StringComparison.Ordinal));
        Assert.False(caller.Written);
        Assert.Equal(ResultCodeFixBlocker.CalleeDeclaresNothing, caller.Blocker);
        Assert.True(outcome.Report.Members.Single(member => member.Name.Contains("Refusing.Go", StringComparison.Ordinal)).Written);
        Assert.Equal(contractBefore, await File.ReadAllTextAsync(paths[0], TestContext.Current.CancellationToken));
        var implementation = await File.ReadAllTextAsync(paths[1], TestContext.Current.CancellationToken);
        Assert.Equal(2, implementation.Split("ReturnsResultCodes", StringSplitOptions.None).Length - 1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task ARuleTheEditorconfigSwitchesOffIsStillRunBecauseTheRunnerWasToldTheId()
    {
        var (solution, path) = Solution(("App", "orders", "Service.cs", Plain), suppress: true);

        Assert.Equal(0, (await Run(solution, "write", "FDW066")).ExitCode);

        Assert.Contains("[ReturnsResultCodes(21001)]", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task AFileThatChangedOnDiskSinceTheWorkspaceReadItFailsTheCheckAndNothingIsWritten()
    {
        var (solution, path) = Solution(("App", "orders", "Service.cs", Plain));
        var moved = Plain + "\n// edited after the load\n";
        await File.WriteAllTextAsync(path, moved, TestContext.Current.CancellationToken);

        var outcome = await Run(solution, "write", "FDW066");

        Assert.Equal(4, outcome.ExitCode);
        Assert.Contains("a check before writing failed", outcome.Refusal, StringComparison.Ordinal);
        Assert.NotNull(outcome.Report);
        Assert.False(outcome.Report.Written);
        Assert.Equal(outcome.Refusal, outcome.Report.Refusal);
        Assert.Contains(outcome.Report.Members, member => member.Written && member.Name.Contains("Service.Run", StringComparison.Ordinal));
        Assert.Equal(moved, await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task AProjectThatDoesNotCompileRefusesTheRunAndNothingIsWritten()
    {
        var broken = Plain + "\npublic class Broken { void M() { int x = \"text\"; } }\n";
        var (solution, path) = Solution(("App", "orders", "Service.cs", broken));

        var outcome = await Run(solution, "write", "FDW066");

        Assert.Equal(1, outcome.ExitCode);
        Assert.Equal(broken, await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task AnIncludeFolderThatHoldsNoDocumentIsAnExitWithTheReason()
    {
        var (solution, path) = Solution(("App", "orders", "Service.cs", Plain));
        var empty = Path.Combine(_root, "elsewhere");
        Directory.CreateDirectory(empty);

        var outcome = await Run(solution, "write", "FDW066", empty);

        Assert.Equal(3, outcome.ExitCode);
        Assert.Contains("nothing was analysed", outcome.Refusal, StringComparison.Ordinal);
        Assert.DoesNotContain("ReturnsResultCodes", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task AProjectWithTwoTargetFrameworksGetsEachListOnce()
    {
        var (solution, path) = Solution(("App", "orders", "Service.cs", Plain));

        var outcome = await Run(WithAnOlderTarget(solution, ("Service.cs", path, Plain)), "write", "FDW066");

        Assert.Null(outcome.Refusal);
        Assert.Equal(0, outcome.ExitCode);
        Assert.Equal(1, outcome.Report!.Before["FDW066"]["orders"]);
        Assert.Equal(1, (await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)).Split("[ReturnsResultCodes(21001)]").Length - 1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task AnOlderTargetWithAFileOfItsOwnGetsTheListOfThatFileAndNotOfTheSharedOne()
    {
        var (solution, path) = Solution(("App", "orders", "Service.cs", Plain));
        var own = Path.Combine(Path.GetDirectoryName(path)!, "Older.cs");
        var text = Plain.Replace("class Service", "class Older", StringComparison.Ordinal);
        await File.WriteAllTextAsync(own, text, new UTF8Encoding(true), TestContext.Current.CancellationToken);

        var outcome = await Run(WithAnOlderTarget(solution, ("Service.cs", path, Plain), ("Older.cs", own, text)), "write", "FDW066");

        Assert.Null(outcome.Refusal);
        Assert.Equal(0, outcome.ExitCode);
        Assert.Equal(2, outcome.Report!.Before["FDW066"]["orders"]);
        foreach (var file in new[] { path, own })
        {
            Assert.Equal(1, (await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken)).Split("[ReturnsResultCodes(21001)]").Length - 1);
        }
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Tool")]
    public void AnOlderTargetAnswersOnlyForAFileTheNewestDoesNotCompile()
    {
        var (solution, path) = Solution(("App", "orders", "Service.cs", Plain));
        List<string> include = [Path.GetDirectoryName(path)! + Path.DirectorySeparatorChar];
        var newest = solution.Projects.Last().Id;
        var own = Path.Combine(include[0], "Older.cs");

        var shared = ResultCodeAnalysis.Scope(WithAnOlderTarget(solution, ("Service.cs", path, Plain)), include);
        var both = ResultCodeAnalysis.Scope(WithAnOlderTarget(solution, ("Service.cs", path, Plain), ("Older.cs", own, Plain)), include);

        Assert.Equal(newest, Assert.Single(shared).Id);
        Assert.Equal(2, both.Count);
        Assert.Equal(newest, both[0].Id);
        Assert.Equal(path, Assert.Single(both[0].Files));
        Assert.Equal(own, Assert.Single(both[1].Files));
    }

    [Theory]
    [InlineData("")]
    [InlineData("--target t --include i --rules FDW066 --contract-members write --parallel 1")]
    [InlineData("--target t --include i --rules FDW064 --contract-members write --parallel 1 --json j")]
    [InlineData("--target t --include i --rules FDW066 --contract-members maybe --parallel 1 --json j")]
    [InlineData("--target t --include i --rules FDW066 --contract-members write --parallel 0 --json j")]
    [InlineData("--target t --include i --rules FDW066 --contract-members write --parallel 1 --json j --dry-run yes")]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public void AnArgumentThatIsMissingOrRefusedStopsTheCommandWithTheReason(string line)
    {
        var (arguments, refusal) = FixArguments.Parse(line.Split(' ', StringSplitOptions.RemoveEmptyEntries));

        Assert.Null(arguments);
        Assert.False(string.IsNullOrEmpty(refusal));
    }

    [Theory]
    [InlineData("a\nb\nc\n", "a\n[ReturnsResultCodes(1)]\nb\nc\n", true)]
    [InlineData("a\nb\nc\n", "a\n    [ReturnsResultCodes]\nb\nc\n", true)]
    [InlineData("a\r\nb\r\n", "a\r\n    [ReturnsResultCodes]\r\nb\r\n", true)]
    [InlineData("a\nb\n", "a\n[ReturnsResultCodeRange(1, 5)]\nb\n", true)]
    [InlineData("a\nb\nc\n", "a\n    [ReturnsCodesOfArgument(nameof(run))]\nb\nc\n", true)]
    [InlineData("a\nb\n", "a\n[ReturnsCodesOfArgument(nameof(first), nameof(second))]\nb\n", true)]
    [InlineData("a\r\nb\r\n", "a\r\n    [ReturnsCodesOfArgument(nameof(run))]\r\nb\r\n", true)]
    [InlineData("a\nb\n", "a\n[ReturnsCodesOfArgument(nameof(run))] int x;\nb\n", false)]
    [InlineData("a\nb\n", "a\n[Obsolete(nameof(run))]\nb\n", false)]
    [InlineData("a\nb\n", "a\n[ReturnsResultCodes] int x;\nb\n", false)]
    [InlineData("a\nb\nc\n", "a\nbb\nc\n", false)]
    [InlineData("a\r\nb\r\n", "a\r\n[ReturnsResultCodes(1)]\nb\r\n", false)]
    [InlineData("a\nb\n", "a\r\nb\r\n", false)]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public void TheCheckAcceptsAddedAttributeLinesAndRefusesAnythingElse(string before, string after, bool accepted) =>
        Assert.Equal(accepted, WriteChecks.Refusals("f.cs", Encoding.UTF8.GetBytes(before), after).Count == 0);

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Tool")]
    public void TheCheckRefusesAFileThatIsNotUtf8()
    {
        var refusals = WriteChecks.Refusals("f.cs", Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("abc")).ToArray(), "abc");

        Assert.Single(refusals);
    }

    // The last project again, as the workspace loads a project file for its second target: the same file and assembly, other symbols.
    private Solution WithAnOlderTarget(Solution solution, params (string Name, string Path, string Text)[] files)
    {
        var app = solution.Projects.Last();
        var projectFile = Path.Combine(_root, "App.csproj");
        var older = ProjectId.CreateNewId("App(netstandard2.0)");
        var loaded = solution
            .WithProjectFilePath(app.Id, projectFile)
            .WithProjectParseOptions(app.Id, new CSharpParseOptions(LanguageVersion.Preview, preprocessorSymbols: ["NETCOREAPP", "NET10_0_OR_GREATER", "NET11_0_OR_GREATER"]))
            .AddProject(ProjectInfo.Create(
                older,
                VersionStamp.Create(),
                "App(netstandard2.0)",
                app.AssemblyName,
                LanguageNames.CSharp,
                filePath: projectFile,
                compilationOptions: app.CompilationOptions,
                parseOptions: new CSharpParseOptions(LanguageVersion.Preview, preprocessorSymbols: ["NETSTANDARD2_0_OR_GREATER"]),
                metadataReferences: app.MetadataReferences,
                projectReferences: app.ProjectReferences));
        return files.Aggregate(loaded, (with, file) =>
            with.AddDocument(DocumentId.CreateNewId(older), file.Name, SourceText.From(file.Text, new UTF8Encoding(true)), filePath: file.Path));
    }

    private static async Task<FixOutcome> Run(Solution solution, string policy, string rule, string? include = null)
    {
        var json = Path.Combine(Path.GetTempPath(), "fdw5794-" + Guid.NewGuid().ToString("N") + ".json");
        var target = Path.Combine(Path.GetTempPath(), "fdw5794-target.slnx");
        await File.WriteAllTextAsync(target, "<Solution />", TestContext.Current.CancellationToken);
        var folder = include ?? Path.GetDirectoryName(Path.GetDirectoryName(solution.Projects.Last().Documents.First().FilePath))!;
        var (arguments, refusal) = FixArguments.Parse(["--target", target, "--include", folder, "--rules", .. rule.Split(','), "--contract-members", policy, "--parallel", "2", "--json", json]);
        Assert.NotNull(arguments);
        Assert.Null(refusal);
        return await FixRun.Run(solution, arguments, _ => { }, TestContext.Current.CancellationToken);
    }

    // What the repository's editorconfig does to the result-code rules: it sets them to none for every file.
    private sealed class SuppressedRule(string id) : SyntaxTreeOptionsProvider
    {
        public override GeneratedKind IsGenerated(SyntaxTree tree, CancellationToken cancellationToken) => GeneratedKind.NotGenerated;

        public override bool TryGetDiagnosticValue(SyntaxTree tree, string diagnosticId, CancellationToken cancellationToken, out ReportDiagnostic severity)
        {
            severity = ReportDiagnostic.Suppress;
            return string.Equals(diagnosticId, id, StringComparison.Ordinal);
        }

        public override bool TryGetGlobalDiagnosticValue(string diagnosticId, CancellationToken cancellationToken, out ReportDiagnostic severity)
        {
            severity = ReportDiagnostic.Suppress;
            return string.Equals(diagnosticId, id, StringComparison.Ordinal);
        }
    }

    private (Solution Solution, string Path) Solution(params (string Project, string Domain, string File, string Text)[] files)
    {
        var (solution, paths) = Build(false, files);
        return (solution, paths.Last());
    }

    private (Solution Solution, string Path) Solution((string Project, string Domain, string File, string Text) file, bool suppress)
    {
        var (solution, paths) = Build(suppress, [file]);
        return (solution, paths.Last());
    }

    private (Solution Solution, List<string> Paths) SolutionWithPaths(params (string Project, string Domain, string File, string Text)[] files) =>
        Build(false, files);

    // Why the platform's own assemblies: the fixture needs a framework to compile against, and the Fdw assemblies the tests reference are
    // among them, in the same folder. Every project holds the one file written to disk with a byte order mark, as the repository's files are.
    private (Solution Solution, List<string> Paths) Build(bool suppress, (string Project, string Domain, string File, string Text)[] files)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
            .ToList();

        var workspace = new AdhocWorkspace();
        _workspaces.Add(workspace);
        var earlier = new List<ProjectId>();
        var paths = new List<string>();
        foreach (var (project, domain, file, text) in new[] { ("Library", "library", "OrderLog.cs", Library) }.Concat(files))
        {
            var folder = Path.Combine(_root, "src", domain);
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, file);
            File.WriteAllBytes(path, [.. Encoding.UTF8.GetPreamble(), .. new UTF8Encoding(false).GetBytes(text)]);
            var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary);
            if (suppress)
            {
                options = options.WithSyntaxTreeOptionsProvider(new SuppressedRule("FDW066"));
            }

            var id = ProjectId.CreateNewId(project);
            workspace.AddProject(ProjectInfo.Create(
                id,
                VersionStamp.Create(),
                project,
                project,
                LanguageNames.CSharp,
                compilationOptions: options,
                parseOptions: new CSharpParseOptions(LanguageVersion.Preview),
                metadataReferences: references,
                projectReferences: earlier.Select(other => new ProjectReference(other)).ToList()));
            workspace.AddDocument(DocumentInfo.Create(
                DocumentId.CreateNewId(id),
                file,
                filePath: path,
                loader: TextLoader.From(TextAndVersion.Create(SourceText.From(text, new UTF8Encoding(true)), VersionStamp.Create(), path))));
            earlier.Add(id);
            if (!string.Equals(project, "Library", StringComparison.Ordinal))
            {
                paths.Add(path);
            }
        }

        return (workspace.CurrentSolution, paths);
    }
}
