using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using Xunit;

namespace Fdw.ResultCodeReport.Tests;

/// <summary>
/// The report of the interface and abstract members of a closed set (FDW-5777), over two projects that compile: the contracts, and
/// the code that implements them.
/// </summary>
public class ResultCodeReportTests
{
    private const string Contracts = """
        using Fdw.Results;

        public interface IRunner
        {
            [ReturnsResultCodes(21001, 22001)]
            Result<int> Go();

            Result<int> Bare();
        }

        public abstract class Base
        {
            [ReturnsResultCodes(21001)]
            public abstract Result<int> Step();
        }

        internal interface IHidden
        {
            [ReturnsResultCodes(21001)]
            Result<int> Ping();
        }

        public interface IPassing
        {
            [ReturnsResultCodes(21001)]
            Result<int> Forward(Result<int> received);

            [ReturnsCodesOfArgument(nameof(received))]
            [ReturnsResultCodes(21001)]
            Result<int> Marked(Result<int> received);

            [ReturnsResultCodes(21001)]
            Result<int> Plain(Result<int> received);
        }
        """;

    private const string App = """
        using Fdw.Results;

        public class One : IRunner
        {
            [ReturnsResultCodes(21001)]
            public Result<int> Go() => default;

            public Result<int> Bare() => default;
        }

        public class Child : Base
        {
            [ReturnsResultCodes(21001, 23001)]
            public override Result<int> Step() => default;
        }

        public class Passer : IPassing
        {
            [ReturnsCodesOfArgument(nameof(received))]
            [ReturnsResultCodes(21001)]
            public Result<int> Forward(Result<int> received) => default;

            [ReturnsCodesOfArgument(nameof(received))]
            [ReturnsResultCodes(21001)]
            public Result<int> Marked(Result<int> received) => default;

            [ReturnsResultCodes(21001)]
            public Result<int> Plain(Result<int> received) => default;
        }
        """;

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task AListWiderThanWhatIsVisibleIsFlaggedAndTheImplementationsAreCounted()
    {
        var row = Row(await Report(), "IRunner.Go");

        Assert.Equal("interface", row.Kind);
        Assert.Equal("21001, 22001", row.List);
        Assert.Equal(1, row.Implementations);
        Assert.True(row.WiderThanVisible);
        Assert.Empty(row.NotInsideList);
        Assert.True(row.OutsideImplementerPossible);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task AnImplementationWhoseListIsNotInsideTheMembersIsNamed()
    {
        var row = Row(await Report(), "Base.Step");

        Assert.Equal("abstract", row.Kind);
        Assert.False(row.WiderThanVisible);
        var named = Assert.Single(row.NotInsideList);
        Assert.Contains("Child.Step", named, StringComparison.Ordinal);
        Assert.Contains("23001", named, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task AMemberWithNoListIsReportedWithItsReason()
    {
        var row = Row(await Report(), "IRunner.Bare");

        Assert.Null(row.List);
        Assert.Equal(1, row.Implementations);
        Assert.Equal("declares no list", row.Reason);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Tool")]
    public async Task AnInternalMemberWithNoImplementationIsNotFlaggedAsWiderAndCannotBeImplementedOutside()
    {
        var row = Row(await Report(), "IHidden.Ping");

        Assert.Equal(0, row.Implementations);
        Assert.False(row.WiderThanVisible);
        Assert.False(row.OutsideImplementerPossible);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Tool")]
    public async Task TheTableSaysWhatToReadFirst()
    {
        var text = ReportText.Table(await Report());

        Assert.Contains("== WITHOUT A LIST (1)", text, StringComparison.Ordinal);
        Assert.Contains("== TO READ", text, StringComparison.Ordinal);
        Assert.Contains("IRunner.Go", text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task AMemberWhoseImplementationNamesAParameterAndWhichNamesNoneIsCounted()
    {
        var row = Row(await Report(), "IPassing.Forward");

        Assert.True(row.MissingArgumentDeclaration);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task AMemberThatNamesTheParameterItselfIsNotCounted()
    {
        var row = Row(await Report(), "IPassing.Marked");

        Assert.False(row.MissingArgumentDeclaration);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task AMemberWhoseImplementationsNameNoParameterOrThatHasNoListIsNotCounted()
    {
        var rows = await Report();

        Assert.False(Row(rows, "IPassing.Plain").MissingArgumentDeclaration);
        Assert.False(Row(rows, "IRunner.Go").MissingArgumentDeclaration);
        Assert.False(Row(rows, "IRunner.Bare").MissingArgumentDeclaration);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Tool")]
    public async Task TheTableAndTheJsonShowTheFieldAndTheTotal()
    {
        var rows = await Report();

        Assert.Contains("1 of them declare a list and have an implementation that names a parameter the member does not name", ReportText.Table(rows), StringComparison.Ordinal);
        Assert.Equal(1, rows.Count(row => row.MissingArgumentDeclaration));
        Assert.Contains("\"MissingArgumentDeclaration\": true", ReportText.Json(rows), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("--solution set.slnx")]
    [InlineData("--json report.json")]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public async Task AMissingArgumentStopsTheRunBeforeAnythingIsRead(string line) =>
        Assert.Equal(2, await Program.Main(line.Split(' ', StringSplitOptions.RemoveEmptyEntries)));

    // Why the name before the parameter list: a member that names a parameter has one, and its display name ends with the parameter types.
    private static ReportRow Row(IReadOnlyList<ReportRow> rows, string suffix) =>
        rows.Single(row => row.Member[..row.Member.IndexOf('(', StringComparison.Ordinal)].EndsWith(suffix, StringComparison.Ordinal));

    // Why the platform's own assemblies: the fixture needs a framework to compile against, and the Fdw assemblies the tests reference are
    // among them, in the same folder.
    private static async Task<IReadOnlyList<ReportRow>> Report()
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(System.IO.Path.PathSeparator)
            .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
            .ToList();

        using var workspace = new AdhocWorkspace();
        var contracts = Add(workspace, "Contracts", Contracts, references, []);
        Add(workspace, "App", App, references, [contracts]);

        var solution = workspace.CurrentSolution;
        foreach (var project in solution.Projects)
        {
            var compilation = await project.GetCompilationAsync(TestContext.Current.CancellationToken);
            Assert.NotNull(compilation);
            Assert.DoesNotContain(compilation.GetDiagnostics(TestContext.Current.CancellationToken), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        }

        return await ResultCodeReportBuilder.Build(solution, TestContext.Current.CancellationToken);
    }

    private static ProjectId Add(AdhocWorkspace workspace, string name, string source, List<MetadataReference> references, List<ProjectId> earlier)
    {
        var id = ProjectId.CreateNewId(name);
        workspace.AddProject(ProjectInfo.Create(
            id,
            VersionStamp.Create(),
            name,
            name,
            LanguageNames.CSharp,
            compilationOptions: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary),
            metadataReferences: references,
            projectReferences: earlier.Select(project => new ProjectReference(project)).ToList()));
        workspace.AddDocument(id, name + ".cs", SourceText.From(source));
        return id;
    }
}
