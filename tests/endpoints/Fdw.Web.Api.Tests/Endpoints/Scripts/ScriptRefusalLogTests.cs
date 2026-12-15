using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Fdw.Services.Etl.Scripts;
using Fdw.Services.EtlGateway;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Fdw.Services.Pipelines.Endpoints;
using Microsoft.Extensions.Logging;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Web.Api.Tests.Endpoints.Scripts;

/// <summary>
/// A refused script writes its line where it is refused (FDW-8851): the line carries the code InvalidScript, so a refusal that reaches the
/// caller as a 400 is also in the journal. Before, the refusal was made with no logger and left nothing.
/// </summary>
public sealed class ScriptRefusalLogTests
{
    private const string InvalidScript = "ETL-20004";

    private static ScriptPayload Sample() => new()
    {
        Name = "SeasonGames",
        Connection = "Warehouse",
        Kind = "Query",
        Text = "SELECT * FROM dbo.Game WHERE Season = @Season",
        Parameters = [new ScriptParameterPayload { Name = "Season", Type = "Int32", Required = true }],
    };

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Logging")]
    public async Task AKindNobodyKnowsIsRefusedAndTheRefusalIsLogged()
    {
        var logger = new CapturingLogger();
        var script = Sample();
        script.Kind = "Merge";

        var ran = await new ScriptService(Mock.Of<IEtlGateway>(), logger).Run(script, new ScriptRunPayload { MaxRows = 5 }, TestContext.Current.CancellationToken);

        ran.IsFailure.ShouldBeTrue();
        logger.Entries.ShouldContain(entry => string.Equals(entry.Event.Name, InvalidScript, StringComparison.Ordinal) && entry.Message.Contains("Merge", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Logging")]
    public async Task AQueryRunWithoutItsMostRowsIsRefusedAndTheRefusalIsLogged()
    {
        var logger = new CapturingLogger();

        var ran = await new ScriptService(Mock.Of<IEtlGateway>(), logger).Run(
            Sample(), new ScriptRunPayload { Values = { ["Season"] = "2024" } }, TestContext.Current.CancellationToken);

        ran.IsFailure.ShouldBeTrue();
        logger.Entries.ShouldContain(entry => string.Equals(entry.Event.Name, InvalidScript, StringComparison.Ordinal) && entry.Message.Contains("maxRows", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Logging")]
    public async Task AMissingRequiredValueIsRefusedAndTheRefusalIsLogged()
    {
        var logger = new CapturingLogger();

        var ran = await new ScriptService(Mock.Of<IEtlGateway>(), logger).Run(Sample(), new ScriptRunPayload { MaxRows = 1 }, TestContext.Current.CancellationToken);

        ran.IsFailure.ShouldBeTrue();
        logger.Entries.ShouldContain(entry => string.Equals(entry.Event.Name, InvalidScript, StringComparison.Ordinal) && entry.Message.Contains("Season", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Logging")]
    public void ADraftThatIsNotSoundIsRefusedWholeAndTheRefusalIsLogged()
    {
        var logger = new CapturingLogger();

        var read = ScriptPayloadReader.Read(new ScriptPayload { Name = "X" }, Guid.CreateVersion7(), logger);

        read.IsFailure.ShouldBeTrue();
        logger.Entries.ShouldContain(entry => string.Equals(entry.Event.Name, InvalidScript, StringComparison.Ordinal) && entry.Message.Contains("data store", StringComparison.Ordinal));
    }

    private sealed class CapturingLogger : ILogger<ScriptService>
    {
        public List<(LogLevel Level, EventId Event, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, eventId, formatter(state, exception)));
    }
}
