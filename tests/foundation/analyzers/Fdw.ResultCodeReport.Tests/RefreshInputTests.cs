using System;
using System.IO;
using Fdw.CodeFixes;
using Xunit;

namespace Fdw.ResultCodeReport.Tests;

/// <summary>The arguments of <c>fix refresh</c> and the moves file it reads (FDW-6097): every choice is one the caller states, and a file that is not exactly what it should be is refused with the reason.</summary>
public sealed class RefreshInputTests : IDisposable
{
    private const string Good = """
        {
          "schemaVersion": 1,
          "source": "RESULTCODE-RENUMBERING.tsv",
          "domains": ["scheduling"],
          "moves": [
            { "kind": "message", "assembly": "Fdw.Services.Scheduling", "type": "SchedulingLog", "member": "ManualTriggerCannotComputeNextRunTime", "old": 41000, "new": 71001, "reason": "a refusal" },
            { "kind": "namedCode", "assembly": "Fdw.Services.Data", "type": "RequestTimeoutCode", "option": "RequestTimeout", "old": 80000, "new": 111000, "reason": "a timeout" },
            { "kind": "message", "assembly": "Fdw.Services.Etl", "type": "FlowLog", "member": "Started", "documentationId": "M:Fdw.Flow.FlowLog.Started(Microsoft.Extensions.Logging.ILogger)", "old": 20912, "new": 11300, "reason": "a log line" }
          ]
        }
        """;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "fdw6097-" + Guid.NewGuid().ToString("N"));

    public RefreshInputTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        Directory.Delete(_root, true);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public void AGoodMovesFileGivesItsRowsWithTheirIdentity()
    {
        var (file, refusal) = MovesFile.Parse(Good);

        Assert.Null(refusal);
        Assert.NotNull(file);
        Assert.Equal(3, file.Rows.Count);
        var message = file.Rows[0];
        Assert.Equal(MoveKind.Message, message.Kind);
        Assert.Equal("Fdw.Services.Scheduling", message.Assembly);
        Assert.Equal("SchedulingLog", message.Type);
        Assert.Equal("ManualTriggerCannotComputeNextRunTime", message.Member);
        Assert.Equal(41000, message.Old);
        Assert.Equal(71001, message.New);
        Assert.Equal("SchedulingLog.ManualTriggerCannotComputeNextRunTime", message.Describe());
        var named = file.Rows[1];
        Assert.Equal(MoveKind.NamedCode, named.Kind);
        Assert.Equal("RequestTimeout", named.Option);
        Assert.Equal("RequestTimeoutCode (RequestTimeout)", named.Describe());
        Assert.Equal("M:Fdw.Flow.FlowLog.Started(Microsoft.Extensions.Logging.ILogger)", file.Rows[2].DocumentationId);
        Assert.Null(message.DocumentationId);
    }

    [Theory]
    [InlineData("not json at all", "JSON")]
    [InlineData("""{ "schemaVersion": 2, "moves": [] }""", "schemaVersion")]
    [InlineData("""{ "moves": [] }""", "schemaVersion")]
    [InlineData("""{ "schemaVersion": 1, "moves": [] }""", "no rows")]
    [InlineData("""{ "schemaVersion": 1, "moves": [ { "kind": "message", "assembly": "A", "type": "T", "member": "M", "new": 1000, "reason": "r" } ] }""", "old")]
    [InlineData("""{ "schemaVersion": 1, "moves": [ { "kind": "message", "assembly": "A", "type": "T", "member": "M", "old": 41000, "new": 41000, "reason": "r" } ] }""", "moves a number to itself")]
    [InlineData("""{ "schemaVersion": 1, "moves": [ { "kind": "message", "assembly": "A", "type": "T", "old": 41000, "new": 71000, "reason": "r" } ] }""", "member")]
    [InlineData("""{ "schemaVersion": 1, "moves": [ { "kind": "namedCode", "assembly": "A", "type": "T", "member": "M", "old": 41000, "new": 71000, "reason": "r" } ] }""", "option")]
    [InlineData("""{ "schemaVersion": 1, "moves": [ { "kind": "enum", "assembly": "A", "type": "T", "member": "M", "old": 41000, "new": 71000, "reason": "r" } ] }""", "kind")]
    [InlineData("""{ "schemaVersion": 1, "moves": [ { "kind": "message", "assembly": "A", "type": "T", "member": "M", "old": 41000, "new": 71000 } ] }""", "reason")]
    [InlineData("""{ "schemaVersion": 1, "moves": [ { "kind": "message", "assembly": "A", "type": "T", "member": "M", "old": 41000, "new": 71000, "reason": "r" }, { "kind": "message", "assembly": "A", "type": "T", "member": "M", "old": 41000, "new": 81000, "reason": "r" } ] }""", "twice")]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public void AMovesFileThatIsNotWhatItShouldBeIsRefusedAndTheReasonNamesIt(string json, string fragment)
    {
        var (file, refusal) = MovesFile.Parse(json);

        Assert.Null(file);
        Assert.Contains(fragment, refusal, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Tool")]
    public void TwoRowsThatShareAnOldNumberAreAllowedBecauseTwoMessagesCanShareOne()
    {
        var (file, refusal) = MovesFile.Parse("""
            { "schemaVersion": 1, "moves": [
              { "kind": "message", "assembly": "A", "type": "T", "member": "One", "old": 41000, "new": 71000, "reason": "r" },
              { "kind": "message", "assembly": "A", "type": "T", "member": "Two", "old": 41000, "new": 81000, "reason": "r" } ] }
            """);

        Assert.Null(refusal);
        Assert.Equal(2, file!.Rows.Count);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public void TheArgumentsAreReadAndEveryOneIsRequired()
    {
        var moves = Path.Combine(_root, "moves.json");
        File.WriteAllText(moves, Good);
        var target = Path.Combine(_root, "set.slnx");
        File.WriteAllText(target, "<Solution />");
        var folder = Path.Combine(_root, "src");
        Directory.CreateDirectory(folder);

        var (arguments, refusal) = RefreshArguments.Parse(["--moves", moves, "--target", target, "--include", folder, "--parallel", "2", "--json", "r.json", "--patch", "r.patch"]);

        Assert.Null(refusal);
        Assert.NotNull(arguments);
        Assert.Equal(moves, arguments.Moves);
        Assert.Equal(target, arguments.Target);
        Assert.Equal(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar, Assert.Single(arguments.Include));
        Assert.Equal(2, arguments.Parallel);
        Assert.Equal("r.json", arguments.Json);
        Assert.Equal("r.patch", arguments.Patch);
    }

    [Theory]
    [InlineData("")]
    [InlineData("--moves m --target t --include i --parallel 1 --json j")]
    [InlineData("--moves m --target t --include i --parallel 1 --patch p")]
    [InlineData("--target t --include i --parallel 1 --json j --patch p")]
    [InlineData("--moves m --target t --include i --parallel 0 --json j --patch p")]
    [InlineData("--moves m --target t --include i --parallel 1 --json j --patch p --rules FDW066")]
    [InlineData("--moves m --target t --include i --parallel 1 --json j --patch p --moves n")]
    [InlineData("moves m --target t --include i --parallel 1 --json j --patch p")]
    [Trait("Priority", "P0")]
    [Trait("Category", "Tool")]
    public void AnArgumentThatIsMissingOrNotOneOfTheModeStopsTheCommandWithTheReason(string line)
    {
        var (arguments, refusal) = RefreshArguments.Parse(line.Split(' ', StringSplitOptions.RemoveEmptyEntries));

        Assert.Null(arguments);
        Assert.False(string.IsNullOrEmpty(refusal));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Tool")]
    public void AMovesFileOrATargetOrAFolderThatIsNotThereIsRefused()
    {
        var folder = Path.Combine(_root, "src");
        Directory.CreateDirectory(folder);
        var target = Path.Combine(_root, "set.slnx");
        File.WriteAllText(target, "<Solution />");

        var (arguments, refusal) = RefreshArguments.Parse(["--moves", Path.Combine(_root, "absent.json"), "--target", target, "--include", folder, "--parallel", "1", "--json", "j", "--patch", "p"]);

        Assert.Null(arguments);
        Assert.Contains("absent.json", refusal, StringComparison.Ordinal);
    }
}
