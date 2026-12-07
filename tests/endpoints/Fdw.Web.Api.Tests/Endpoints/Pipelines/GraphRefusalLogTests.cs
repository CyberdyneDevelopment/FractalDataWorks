using System;
using System.Collections.Generic;
using System.Text.Json;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Etl.Results;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Fdw.Services.Pipelines.Endpoints;
using Microsoft.Extensions.Logging;
using Shouldly;
using Xunit;

namespace Fdw.Web.Api.Tests.Endpoints.Pipelines;

/// <summary>
/// A refused graph writes its line where it is refused (FDW-8851): the line carries the code InvalidPipelineGraph, so a save that reaches the caller as a 400
/// is also in the journal. A draft that lists a half-filled setting is not a refused request, so it writes no line for each setting it lists.
/// </summary>
public sealed class GraphRefusalLogTests
{
    private static readonly string InvalidPipelineGraph = EtlResultCodes.ByName("InvalidPipelineGraph").Code;

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    private static GraphPayload Graph(string kind, params (string Name, string Value)[] settings)
    {
        var component = new GraphComponentPayload { Name = "keep", Kind = kind };
        foreach (var (name, value) in settings)
        {
            component.Settings[name] = Json(value);
        }

        return new GraphPayload
        {
            Implementation = "Graph",
            Name = "OrdersFlow",
            IsEnabled = true,
            LinkCapacity = 4,
            MaxParallelRuns = 1,
            OverflowBehavior = "Queue",
            Components = [component],
        };
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Logging")]
    public void ASaveThatLeavesOutAValueItRequiresIsRefusedAndTheRefusalIsLogged()
    {
        var logger = new CapturingLogger();

        var read = GraphPayloadReader.Read(new GraphPayload { Name = "OrdersFlow" }, Guid.CreateVersion7(), logger);

        read.IsFailure.ShouldBeTrue();
        logger.Entries.ShouldContain(entry => string.Equals(entry.Event.Name, InvalidPipelineGraph, StringComparison.Ordinal) && entry.Message.Contains("isEnabled", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Logging")]
    public void ASaveWithAComponentKindNobodyKnowsIsRefusedAndTheRefusalIsLogged()
    {
        var logger = new CapturingLogger();

        var read = GraphPayloadReader.Read(Graph("Teleporter"), Guid.CreateVersion7(), logger);

        read.IsFailure.ShouldBeTrue();
        logger.Entries.ShouldContain(entry => string.Equals(entry.Event.Name, InvalidPipelineGraph, StringComparison.Ordinal) && entry.Message.Contains("Teleporter", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Logging")]
    public void ASaveWithASettingTheKindDoesNotTakeIsRefusedAndTheRefusalIsLogged()
    {
        var logger = new CapturingLogger();

        var read = GraphPayloadReader.Read(Graph("Filter", ("filterExpression", "\"Amount > 1\""), ("loadKind", "\"Insert\"")), Guid.CreateVersion7(), logger);

        read.IsFailure.ShouldBeTrue();
        logger.Entries.ShouldContain(entry => string.Equals(entry.Event.Name, InvalidPipelineGraph, StringComparison.Ordinal) && entry.Message.Contains("loadKind", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Logging")]
    public void ADraftThatListsAHalfFilledSettingAsAProblemWritesNoLine()
    {
        var logger = new CapturingLogger();
        var problems = new List<GraphProblem>();

        var draft = GraphPayloadReader.ReadDraft(Graph("Filter", ("filterExpression", "\"Amount > 1\""), ("loadKind", "\"Insert\"")), Guid.CreateVersion7(), problems, logger);

        draft.IsSuccess.ShouldBeTrue(draft.CurrentMessage);
        problems.ShouldHaveSingleItem();
        logger.Entries.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Logging")]
    public void ADraftThatCannotPlaceAComponentIsRefusedWholeAndTheRefusalIsLogged()
    {
        var logger = new CapturingLogger();

        var draft = GraphPayloadReader.ReadDraft(Graph("Teleporter"), Guid.CreateVersion7(), [], logger);

        draft.IsFailure.ShouldBeTrue();
        logger.Entries.ShouldContain(entry => string.Equals(entry.Event.Name, InvalidPipelineGraph, StringComparison.Ordinal) && entry.Message.Contains("Teleporter", StringComparison.Ordinal));
    }

    private sealed class CapturingLogger : ILogger
    {
        public List<(LogLevel Level, EventId Event, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, eventId, formatter(state, exception)));
    }
}
