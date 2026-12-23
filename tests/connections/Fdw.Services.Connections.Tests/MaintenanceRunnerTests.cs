using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Maintenance;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Connections.Tests;

/// <summary>
/// The runner of a maintenance command (FDW-10372): the plan is read, a problem in it stops the command before anything runs, and a
/// statement that fails does not stop the ones after it. No database is involved: the plan and the runs are given by the test.
/// </summary>
public sealed class MaintenanceRunnerTests
{
    private static readonly ScriptParameter[] Values = [new("MostRows", 5)];

    private readonly List<MaintenanceStatement> _ran = [];

    private static Dictionary<string, object?> Row(string? target, string? action, string? statement, string? problem = null) =>
        new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["Target"] = target,
            ["Action"] = action,
            ["Statement"] = statement,
            ["Problem"] = problem,
        };

    private static IMaintenanceCommand Command(string type = "PurgeRows", IGenericMessage? problem = null)
    {
        var command = new Mock<IMaintenanceCommand>();
        command.SetupGet(c => c.CommandType).Returns(type);
        command.Setup(c => c.FirstProblem()).Returns(problem);
        return command.Object;
    }

    private static IMaintenanceTranslator Translator()
    {
        var translator = new Mock<IMaintenanceTranslator>();
        translator.SetupGet(t => t.Name).Returns("PurgeRows");
        translator.Setup(t => t.Plan(It.IsAny<IMaintenanceCommand>())).Returns(new MaintenancePlan(new MaintenanceStatement("plan", []), Values));
        return translator.Object;
    }

    private Task<IGenericResult<MaintenanceOutcome>> Run(
        IMaintenanceCommand command,
        IReadOnlyList<IDictionary<string, object?>> plan,
        Func<string, IGenericResult<int>>? answer = null,
        CancellationToken? cancellationToken = null) =>
        MaintenanceRunner.Run(
            command,
            [Translator()],
            "Warehouse",
            (_, _) => Task.FromResult(GenericResult<IReadOnlyList<IDictionary<string, object?>>>.Success(plan)),
            (statement, _) =>
            {
                _ran.Add(statement);
                return Task.FromResult(answer is null ? GenericResult<int>.Success(-1) : answer(statement.Text));
            },
            NullLogger.Instance,
            cancellationToken is { } token ? token : TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task EachStatementRunsWithTheParametersAndTheRowsAreAdded()
    {
        var result = await Run(
            Command(),
            [Row("a", "Delete", "one"), Row("b", "LeaveAsIs", null), Row("c", "Analyze", "two")],
            text => GenericResult<int>.Success(string.Equals(text, "one", StringComparison.Ordinal) ? 4 : -1));

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        _ran.Select(statement => statement.Text).ShouldBe(["one", "two"]);
        _ran.ShouldAllBe(statement => ReferenceEquals(statement.Parameters, Values));
        var outcome = result.Value.ShouldNotBeNull();
        outcome.Rows.ShouldBe(4);
        outcome.Actions.ShouldBe([new MaintenanceAction("a", "Delete"), new MaintenanceAction("b", "LeaveAsIs"), new MaintenanceAction("c", "Analyze")]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AProblemInThePlanStopsTheCommandBeforeAnythingRuns()
    {
        var result = await Run(Command(), [Row("a", "Delete", "one"), Row("sales.Missing", "Delete", null, "does not exist")]);

        result.IsFailure.ShouldBeTrue();
        _ran.ShouldBeEmpty();
        result.Messages.ShouldHaveSingleItem().Code.ShouldBe("MAINTENANCE-21002");
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("sales.Missing does not exist");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AStatementThatFailsDoesNotStopTheOnesAfterItAndKeepsItsCodeInFront()
    {
        var result = await Run(
            Command(),
            [Row("a", "Rebuild", "one"), Row("b", "Rebuild", "two"), Row("c", "Rebuild", "three")],
            text => string.Equals(text, "two", StringComparison.Ordinal)
                ? GenericResult<int>.Failure(new GenericMessage("the lock was not granted"))
                : GenericResult<int>.Success(-1));

        result.IsFailure.ShouldBeTrue();
        _ran.Count.ShouldBe(3);
        result.Messages[0].Message.ShouldContain("the lock was not granted");
        result.Messages[result.Messages.Count - 1].Message.ShouldContain("failed for 1 of 3: b");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ACancelStopsTheStatementsThatAreLeft()
    {
        using var stop = new CancellationTokenSource();

        var result = await Run(
            Command(),
            [Row("a", "Rebuild", "one"), Row("b", "Rebuild", "two")],
            _ =>
            {
                stop.Cancel();
                return GenericResult<int>.Success(-1);
            },
            stop.Token);

        result.IsFailure.ShouldBeTrue();
        _ran.ShouldHaveSingleItem();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("cancelled after 1 of 2");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ACommandTheDatabaseHasNoTranslatorForIsNotSupported()
    {
        var result = await Run(Command("BackUpLog"), [Row("a", "Delete", "one")]);

        result.IsFailure.ShouldBeTrue();
        _ran.ShouldBeEmpty();
        result.Messages.ShouldHaveSingleItem().Code.ShouldBe("MAINTENANCE-21001");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AnUnsoundCommandAndAnUnreadablePlanRunNothing()
    {
        var unsound = await Run(Command(problem: new GenericMessage("it has no destination")), [Row("a", "Delete", "one")]);
        var unreadable = await Run(Command(), [Row("a", "Delete", "one"), Row(null, "Delete", "two")]);

        unsound.CurrentMessage.ShouldNotBeNull().ShouldContain("it has no destination");
        unreadable.Messages.ShouldHaveSingleItem().Code.ShouldBe("MAINTENANCE-91000");
        _ran.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task APlanWithNoRowsIsASuccessThatDidNothing()
    {
        var result = await Run(Command(), []);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        result.Value.ShouldNotBeNull().Actions.ShouldBeEmpty();
    }
}
